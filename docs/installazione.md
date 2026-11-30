# Guida di installazione

Questa guida porta da una macchina Linux vuota a Vedetta funzionante, con i primi agent Windows che inviano dati. Tempo indicativo: 30 minuti per il server, 15 per la GPO degli agent.

I dettagli e le scelte tecniche sono in [09-deploy-server](09-deploy-server.md) e [10-deploy-agent-gpo](10-deploy-agent-gpo.md).

## Cosa serve

**Server** (una VM va benissimo):

| Risorsa | Minimo | Note |
|---|---|---|
| Sistema | Linux x86-64 con Docker Engine e Compose v2 | provato su Ubuntu Server 26.04 LTS; altre distribuzioni con Docker recente dovrebbero funzionare |
| CPU | 2 vCPU | |
| RAM | 4 GB (oppure 2 GB con 4 GB di swap) | in esercizio i container usano circa 200 MB; serve memoria soprattutto per compilare l'immagine |
| Disco | 20 GB liberi | immagini Docker e cache di compilazione circa 3 GB, più il database (circa 1 GB l'anno ogni 20 endpoint) |
| Rete | **indirizzo IP statico**, porte 443 (e 80) raggiungibili dagli endpoint e dai PC degli amministratori | non serve un nome DNS né un certificato: Vedetta usa una CA interna (D-13) |

**Endpoint Windows:** Windows 10 1803+/11 o Windows Server 2019+ x64, che includono già .NET Framework 4.7.2 (su Windows Server 2016 va installato prima), raggiungibili da una GPO di Active Directory. Senza dominio si può installare l'agent a mano (passo 9).

**Per compilare il pacchetto dell'agent:** la stessa macchina del server (la compilazione avviene in un container, non serve Windows).

## Parte 1: server

### 1. Preparare la macchina
Su Ubuntu/Debian, da un utente con `sudo`:
```bash
sudo apt update && sudo apt full-upgrade -y
sudo apt install -y git curl openssl ca-certificates

# Docker Engine e Compose dal repository ufficiale di Docker (https://docs.docker.com/engine/install/)
curl -fsSL https://get.docker.com | sudo sh
sudo usermod -aG docker $USER
```
**Uscire e rientrare** (o riavviare) perché il gruppo `docker` abbia effetto, poi controllare con `docker run --rm hello-world`.

Su Ubuntu installato con LVM, il disco spesso è usato solo in parte: `df -h /` mostra uno spazio molto più piccolo del disco della VM. In quel caso:
```bash
sudo lvextend -r -l +100%FREE /dev/ubuntu-vg/ubuntu-lv
```
Con meno di 4 GB di RAM aggiungere swap se `swapon --show` non mostra nulla:
```bash
sudo fallocate -l 4G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
```

### 2. Scaricare Vedetta
```bash
cd ~
git clone https://github.com/MattiaC46/vedetta-public.git vedetta
cd vedetta
```

### 3. Installare
```bash
scripts/installa-server.sh
```
Lo script:
1. controlla Docker, memoria e spazio su disco;
2. alla prima esecuzione crea `deploy/.env` con l'IP della macchina e una password casuale per il database (se la macchina ha più schede di rete e l'IP rilevato non è quello giusto: `rm deploy/.env` e `scripts/installa-server.sh --ip 192.0.2.10`);
3. compila l'immagine del server e avvia PostgreSQL, server e Caddy (la prima volta servono 5-10 minuti);
4. alla fine stampa l'indirizzo, l'**impronta della CA** (`CertThumbprint`, serve per gli agent) e il **codice di configurazione** per il primo accesso.

Esempio di output finale:
```
Vedetta è in esecuzione: https://192.0.2.10
CertThumbprint per gli agent: 3A9F0C5E7B21D4486E1F9A0B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F
Primo accesso: aprire https://192.0.2.10/setup con il codice ABCD-EFGH-JKLM
```

> **Conservare una copia di `deploy/.env`** in un posto sicuro (gestore di password): senza quella password il database esistente non è più accessibile.

Chi preferisce fare a mano: `cp deploy/.env.example deploy/.env`, `chmod 600 deploy/.env`, modificare IP e password, poi `cd deploy && docker compose up -d --build` (procedura in [09-deploy-server](09-deploy-server.md)).

### 4. Primo accesso
1. Aprire `https://<IP>/setup` dal browser. L'avviso sul certificato è normale: la CA è quella interna di Caddy. Per toglierlo, scaricare `https://<IP>/vedetta-root.crt` e importarlo sul PC in "Autorità di certificazione radice attendibili".
2. Inserire il codice di configurazione, un nome utente e una password di almeno 12 caratteri. Il codice cambia a ogni riavvio del server finché il primo utente non è creato; per rileggerlo: `cd ~/vedetta/deploy && docker compose logs server | grep -i "codice di configurazione" | tail -1`.
3. Configurare subito la verifica in due passaggi che Vedetta propone (app di autenticazione) e salvare i codici di recupero.
4. In **Amministrazione → Sicurezza** decidere se rendere la verifica in due passaggi obbligatoria per tutti; in **Utenti** creare gli altri accessi (`Amministratore` o `Sola lettura`).

### 5. Firewall
Consentire 443/tcp (e 80/tcp, che reindirizza a HTTPS) dalla rete degli endpoint e degli amministratori, 22/tcp solo dalla rete di amministrazione. Con ufw:
```bash
sudo ufw allow from 192.0.2.0/24 to any port 443 proto tcp
sudo ufw allow from 192.0.2.0/24 to any port 80 proto tcp
sudo ufw allow from <rete-amministrazione> to any port 22 proto tcp
sudo ufw enable
```
Attenzione: Docker scrive regole iptables proprie che **scavalcano ufw** per le porte pubblicate dai container (80 e 443). Per limitarle davvero servono regole nella catena `DOCKER-USER` oppure il firewall perimetrale o dell'hypervisor.

## Parte 2: agent Windows

### 6. Preparare la registrazione
Nella dashboard, **Amministrazione → Registrazione agent**: creare un token di registrazione. L'approvazione manuale dei nuovi agent è attiva in modo predefinito: **lasciarla attiva**, perché i valori delle Preferenze registro di una GPO sono in SYSVOL, leggibile da qualsiasi utente del dominio, quindi il token non è un segreto vero. Dare al token una scadenza breve e revocarlo a distribuzione finita: gli agent già registrati continuano a funzionare. In **Soglie e raccolta** controllare soglie e intervalli.

### 7. Compilare il pacchetto
Sul server:
```bash
cd ~/vedetta
scripts/pacchetto-agent.sh
```
Risultato: la cartella `~/vedetta-agent/` (con `Install-VedettaAgent.ps1` e `Agent\`) e lo zip `~/vedetta-agent-<versione>-<commit>.zip`. Copiare lo zip su un PC Windows, ad esempio con `scp utente@<IP>:vedetta-agent-*.zip .`.

Più semplice: lo stesso zip si scarica dalla dashboard, **Amministrazione → Registrazione agent → Scarica il pacchetto (zip)**, direttamente dal PC Windows. Il server lo compila insieme a sé stesso.

### 8. Distribuire con GPO
1. Creare una condivisione **leggibile da `Domain Computers` e scrivibile solo dagli amministratori di dominio** (es. `\\dominio.local\NETLOGON\Vedetta\`) e scompattarci lo zip. Lo script gira come SYSTEM: chi può scrivere nella condivisione può eseguire codice su tutti gli endpoint.
2. In una GPO collegata all'OU dei computer, **Configurazione computer → Preferenze → Impostazioni di Windows → Registro di sistema**, chiave `HKLM\SOFTWARE\Policies\Vedetta\Agent`, valori REG_SZ:

   | Valore | Contenuto |
   |---|---|
   | `ServerUrl` | `https://<IP del server>` |
   | `EnrollmentToken` | il token del passo 6 |
   | `CertThumbprint` | l'impronta stampata da `installa-server.sh` (64 caratteri esadecimali) |
   | `Group` | facoltativo, es. `Server` o `Client`: il gruppo va creato prima in **Amministrazione → Gruppi** (con l'approvazione manuale gli agent non lo creano) |

3. Nella stessa GPO, **Criteri → Impostazioni di Windows → Script → Avvio**, aggiungere:
   - Nome script: `powershell.exe`
   - Parametri: `-NoProfile -ExecutionPolicy Bypass -File "\\dominio.local\NETLOGON\Vedetta\Install-VedettaAgent.ps1"`
4. Consigliato: **Modelli amministrativi → Sistema → Accesso → "Attendi sempre la rete all'avvio del computer e all'accesso"** = Abilitato.
5. Al riavvio successivo gli endpoint installano il servizio `VedettaAgent` e compaiono in **Endpoint** (o tra quelli in attesa di approvazione).

### 9. Installazione a mano (senza GPO o per una prova)
PowerShell come amministratore, nella cartella scompattata:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-VedettaAgent.ps1 -ServerUrl https://<IP> -EnrollmentToken <token> -CertThumbprint <impronta> -Group Server
```
`-ExecutionPolicy Bypass` serve perché lo script non è firmato e, se lo zip è stato scaricato con il browser, Windows lo bloccherebbe; vale solo per questa esecuzione. Lo stesso comando, con l'indirizzo del server già compilato, è nella pagina **Registrazione agent**.
Disinstallazione: `powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-VedettaAgent.ps1 -Uninstall` (con `-RemoveData` cancella anche `C:\ProgramData\Vedetta`).

## Aggiornamenti
- **Server:**
  ```bash
  cd ~/vedetta && git pull && scripts/installa-server.sh
  ```
  Le migrazioni del database si applicano da sole all'avvio. Prima di aggiornare fare un backup (vedi sotto).
- **Agent:** dopo l'aggiornamento del server scaricare lo zip dalla dashboard (oppure `scripts/pacchetto-agent.sh`) e sostituire `Install-VedettaAgent.ps1` e la cartella `Agent\` nella condivisione: ogni endpoint si aggiorna al riavvio successivo.

## Backup
Tutto lo stato è nei volumi Docker del progetto `vedetta`:

| Volume | Contenuto |
|---|---|
| `vedetta_db_data` | database |
| `vedetta_caddy_data` | CA interna |
| `vedetta_server_data` | chiavi che tengono validi gli accessi |

Più `deploy/.env`.

**Se si perde `vedetta_caddy_data`, la CA cambia e tutti gli agent smettono di comunicare finché non si aggiorna `CertThumbprint` nella GPO.**

Il modo più semplice è lo snapshot/backup dell'intera VM. In aggiunta, una copia del database:
```bash
cd ~/vedetta/deploy
docker compose exec -T db sh -c 'pg_dump -U "$POSTGRES_USER" -Fc "$POSTGRES_DB"' > ~/vedetta-$(date +%F).dump
```

## Problemi frequenti

| Sintomo | Causa e soluzione |
|---|---|
| `open .../deploy/.env: permission denied` | Il file è stato creato con `sudo` ed è di root: `sudo chown $USER: deploy/.env`. Docker Compose lo legge con l'utente che lancia il comando. |
| Il server si riavvia in continuazione e il log dice `password authentication failed for user "vedetta"` | La password in `deploy/.env` non è quella con cui è nato il database: PostgreSQL la imposta solo alla prima creazione del volume. Rimettere la password originale; se il database è appena nato ed è vuoto, ricrearlo con `docker compose down -v` (**cancella tutti i dati e la CA**) e rilanciare `installa-server.sh`. |
| La compilazione si interrompe (`killed`, `exit code 137`) | Memoria insufficiente: aggiungere swap (passo 1). |
| `no space left on device` | Allargare il disco (passo 1) o liberare la cache: `docker builder prune`. |
| Il browser non apre la pagina | `docker compose ps` nella cartella `deploy`; `docker compose logs caddy server`; controllare il firewall. |
| Nel log dell'agent: "diversa da CertThumbprint" | Impronta sbagliata nella GPO, oppure la CA di Caddy è cambiata (volume perso): rileggerla con `scripts/installa-server.sh` e aggiornare la GPO. |
| Nel log dell'agent: "Registrazione rifiutata" | Token scaduto o revocato: crearne uno nuovo e aggiornare la GPO. |
| Endpoint non compare | Sull'endpoint: `C:\ProgramData\Vedetta\Logs\setup.log` (installazione) e `agent-AAAAMMGG.log` (servizio). Prova interattiva: fermare il servizio e lanciare `& 'C:\Program Files\Vedetta\Agent\Vedetta.Agent.exe' --console`. |

## Disinstallare il server
```bash
cd ~/vedetta/deploy
docker compose down        # ferma i container, conserva i dati
docker compose down -v     # ferma e CANCELLA database, CA e chiavi
```
