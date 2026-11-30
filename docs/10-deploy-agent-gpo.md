# 10. Distribuzione dell'agent via GPO

L'agent non ha un MSI: si installa e si aggiorna con lo script PowerShell `deploy/agent/Install-VedettaAgent.ps1`, eseguito come script di avvio del computer (D-14). Il pacchetto si produce sulla VM con `scripts/pacchetto-agent.sh`.

## 1. Prerequisiti di rete e certificati
- Gli endpoint devono raggiungere `https://<IP della VM>` (443 in uscita).
- Non c'è nessuna CA da distribuire: gli agent riconoscono il server tramite l'impronta della CA interna di Caddy (`CertThumbprint`, D-13). Come leggerla: [09-deploy-server](09-deploy-server.md), punto 5. Al primo avvio l'agent scarica la radice da `https://<IP>/vedetta-root.crt` e la accetta solo se l'impronta coincide (D-16).
- .NET Framework 4.7.2 o successivo: già presente su Windows Server 2019 e successivi e su Windows 10 1803+/11 (su Windows Server 2016 va installato); lo script lo controlla e, se manca, scrive l'errore in `setup.log` senza installare nulla.

## 2. Configurazione dell'agent
Due modi, equivalenti:
- **Preferenze registro** (subito disponibile): GPO → Configurazione computer → Preferenze → Impostazioni di Windows → Registro di sistema, chiave `HKLM\SOFTWARE\Policies\Vedetta\Agent`, valori REG_SZ:
  | Valore | Esempio |
  |---|---|
  | `ServerUrl` | `https://192.168.1.50` |
  | `EnrollmentToken` | token generato in dashboard (**Amministrazione → Registrazione agent**) |
  | `CertThumbprint` | impronta SHA-256 della CA radice di Caddy (64 caratteri esadecimali) |
  | `Group` | facoltativo, es. `Server` |
- **Modello ADMX** (cartella `policy/`, fase 5): copiare `Vedetta.admx` e `it-IT\Vedetta.adml` nel Central Store, poi impostare gli stessi valori.

Il token serve solo alla prima registrazione e dopo un "Azzera identità": se scade o viene revocato, gli agent già registrati continuano a funzionare. Le Preferenze registro finiscono in SYSVOL, leggibile da ogni utente del dominio: il token non è un vero segreto. Lasciare attiva l'approvazione manuale (predefinita, D-20), dare al token una scadenza breve e revocarlo a distribuzione finita. Con l'approvazione manuale il gruppo indicato in `Group` deve esistere già (**Amministrazione → Gruppi**), altrimenti l'agent resta senza gruppo.

## 3. Installazione con script di avvio
1. Sulla VM produrre il pacchetto:
   ```bash
   cd ~/vedetta
   scripts/pacchetto-agent.sh            # risultato in ~/vedetta-agent e ~/vedetta-agent-<versione>-<commit>.zip
   ```
   La cartella contiene `Install-VedettaAgent.ps1` e `Agent\` (exe, DLL, `Vedetta.Agent.exe.config`, `version.txt` con versione e commit).
2. Creare una condivisione leggibile da `Domain Computers` e scrivibile **solo** dagli amministratori di dominio (es. `\\dominio.local\NETLOGON\Vedetta\` o una share dedicata). Lo script gira come SYSTEM: chi può scrivere lì può eseguire codice su tutti gli endpoint.
3. Copiarci `Install-VedettaAgent.ps1` e la cartella `Agent\` con il pacchetto (es. `scp utente@IP:vedetta-agent-*.zip .` e scompattare).
   In alternativa lo stesso zip si scarica dalla dashboard: Amministrazione → Registrazione agent → "Scarica il pacchetto (zip)" (solo Admin). Il server lo compila nella propria immagine Docker, quindi ha la versione del server; con `scripts/installa-server.sh` la versione coincide con quella di `pacchetto-agent.sh` per lo stesso commit.
4. GPO → Configurazione computer → Criteri → Impostazioni di Windows → Script (avvio/arresto) → Avvio → scheda **Script** → Aggiungi:
   - Nome script: `powershell.exe`
   - Parametri: `-NoProfile -ExecutionPolicy Bypass -File "\\dominio.local\NETLOGON\Vedetta\Install-VedettaAgent.ps1"`
5. Consigliato: Modelli amministrativi → Sistema → Accesso → "Attendi sempre la rete all'avvio del computer e all'accesso" = Abilitato, così la condivisione è raggiungibile quando parte lo script.
6. Collegare la GPO all'OU dei computer. L'installazione avviene al riavvio successivo.

Cosa fa lo script: controlla Windows x64 e .NET 4.7.2; se la versione in `Agent\version.txt` coincide con quella installata non fa nulla (avvia solo il servizio se è fermo); altrimenti ferma il servizio, copia i file in `C:\Program Files\Vedetta\Agent\`, crea o aggiorna il servizio `VedettaAgent` (avvio automatico ritardato, LocalSystem, riavvio dopo 1 minuto ai primi tre errori), e avvia il servizio. Prima di tutto, a ogni esecuzione, protegge `C:\ProgramData\Vedetta` (proprietario Administrators, accesso solo a SYSTEM e Administrators, nessuna junction); se la trova preparata da altri, o con permessi che nemmeno un amministratore riesce a correggere ("Accesso negato"), ferma il servizio e la sposta in `C:\ProgramData\Vedetta.non-attendibile-<data>` e ne crea una nuova (l'agent si registra di nuovo e torna in attesa di approvazione), vedi [08-sicurezza](08-sicurezza.md). Esce con codice 0 se tutto va bene, 1 in caso di errore.

Installazione manuale (PowerShell come amministratore, dalla cartella con lo script e `Agent\`):
```
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-VedettaAgent.ps1 -ServerUrl https://192.168.1.50 -EnrollmentToken xxxx -Group Server -CertThumbprint <impronta>
```
`-ExecutionPolicy Bypass` serve perché lo script non è firmato: se arriva da uno zip scaricato con il browser, con il criterio `RemoteSigned` Windows lo blocca ("non è firmato digitalmente"). Vale solo per quell'esecuzione. Lo script toglie poi il segno "scaricato da internet" ai file che installa.
I parametri finiscono in `HKLM\SOFTWARE\Vedetta\Agent` (i valori di policy della GPO, se presenti, hanno la precedenza). `-Force` reinstalla anche se la versione è la stessa; `-PackagePath` indica una cartella del pacchetto diversa da `.\Agent`.
Disinstallazione: `powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-VedettaAgent.ps1 -Uninstall` (aggiungere `-RemoveData` per cancellare anche `C:\ProgramData\Vedetta`).

## 4. Aggiornamento
Produrre il nuovo pacchetto con `scripts/pacchetto-agent.sh`, oppure aggiornare il server e scaricare lo zip dalla dashboard, e sostituire `Install-VedettaAgent.ps1` e la cartella `Agent\` nella condivisione: ogni endpoint si aggiorna al riavvio successivo (la versione in `version.txt` cambia a ogni commit). Sui server che si riavviano di rado eseguire lo script a mano. La dashboard mostra la versione di ogni agent ed evidenzia quelli più vecchi della versione più recente in uso.

## 5. Verifica
- Servizio "Vedetta Agent" in esecuzione.
- Endpoint visibile in dashboard (o in "In attesa di approvazione").
- Log dell'installazione in `C:\ProgramData\Vedetta\Logs\setup.log`, log dell'agent in `C:\ProgramData\Vedetta\Logs\agent-AAAAMMGG.log`.
- Problemi tipici nel log dell'agent: "Configurazione nel registro non valida" (manca `ServerUrl` o è http), "Registrazione rifiutata" (token scaduto o revocato), "ha impronta …, diversa da CertThumbprint" (impronta sbagliata o CA di Caddy cambiata), "Certificato del server rifiutato".
- Servizio fermo e nel registro eventi (Applicazione, origine `VedettaAgent`) "si è fermato per un errore … non attendibile" o "contiene un collegamento": la cartella dati è stata manomessa; rieseguire lo script di installazione, che la mette da parte.
- Prova interattiva: fermare il servizio e lanciare `& 'C:\Program Files\Vedetta\Agent\Vedetta.Agent.exe' --console` da PowerShell come amministratore: il log compare anche a video.
