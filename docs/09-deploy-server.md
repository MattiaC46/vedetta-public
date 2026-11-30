# 9. Installazione del server (VM Linux)

## Requisiti consigliati
- Linux x86-64 con Docker Engine e Compose v2 (provato su Ubuntu Server 26.04 LTS), anche in una VM.
- 2 vCPU, 4 GB di RAM (oppure 2 GB con 4 GB di swap), almeno 20 GB liberi su disco.
- IP statico. Non serve un nome DNS: agent e browser usano `https://<IP>` (D-13).

Queste risorse bastano per alcune decine di endpoint (non c'è syslog, D-18). La memoria serve soprattutto per compilare l'immagine del server: se `docker compose build` si interrompe per mancanza di memoria, aggiungere swap (es. 4 GB). Requisiti in dettaglio nella [guida di installazione](installazione.md#cosa-serve).

## File in `deploy/`
| File | Contenuto |
|---|---|
| `docker-compose.yml` | `db` (PostgreSQL 17, nessuna porta pubblicata), `server` (immagine costruita da `src/Vedetta.Server/Dockerfile`, porta interna 8080), `caddy` (porte 80 e 443) |
| `Caddyfile` | `https://<IP>` con `tls internal`, `default_sni` sull'IP, intestazioni di sicurezza (CSP), certificato radice pubblicato su `/vedetta-root.crt` (D-16), proxy verso `server:8080` |
| `.env.example` | `VEDETTA_SERVER_IP`, `VEDETTA_TIMEZONE`, `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` |
| `agent/Install-VedettaAgent.ps1` | script di installazione dell'agent (D-14, [10-deploy-agent-gpo](10-deploy-agent-gpo.md)) |

Volumi Docker: `db_data` (database), `server_data` (`/data`, chiavi di Data Protection), `caddy_data` (CA interna di Caddy), `caddy_config`. Stanno nello spazio di Docker della macchina: un backup o uno snapshot della VM li comprende tutti (D-15).

## Procedura
Il modo più semplice è `scripts/installa-server.sh`, che esegue i passi 2-6 da solo: vedi la [guida di installazione](installazione.md). Qui sotto la procedura manuale.

1. Preparazione della VM e del repository: vedi [11-ambiente-sviluppo](11-ambiente-sviluppo.md) (il repository è in `~/vedetta`).
2. Configurazione:
   ```bash
   cd ~/vedetta/deploy
   cp .env.example .env && chmod 600 .env
   nano .env      # IP della VM e password del database (senza ";" né spazi)
   ```
3. Avvio (l'immagine del server viene costruita dal codice del repository):
   ```bash
   docker compose up -d --build
   docker compose ps
   ```
   Caddy crea da solo la propria CA interna e il certificato per l'IP: non c'è nessun certificato da preparare (D-13).
4. Controllo: `curl -k https://<IP>/health` deve rispondere `{"status":"ok"}`. In caso di problemi: `docker compose logs caddy` e `docker compose logs server`.
5. Leggere l'impronta SHA-256 della CA radice di Caddy, che serve come `CertThumbprint` nella GPO degli agent:
   ```bash
   docker compose exec caddy cat /data/caddy/pki/authorities/local/root.crt > ~/vedetta-root.crt
   openssl x509 -in ~/vedetta-root.crt -noout -fingerprint -sha256 | cut -d= -f2 | tr -d ':'
   ```
   Controllo che Caddy pubblichi la stessa radice per gli agent (D-16): `curl -k https://<IP>/vedetta-root.crt | openssl x509 -noout -fingerprint -sha256` deve dare la stessa impronta.
   Facoltativo ma consigliato: copiare `vedetta-root.crt` sul PC dell'amministratore e importarlo in "Autorità di certificazione radice attendibili", così il browser non mostra l'avviso.
6. Creare il primo amministratore:
   ```bash
   docker compose logs server | grep -i "codice di configurazione"
   ```
   Aprire `https://<IP>/setup`, inserire il codice (es. `ABCD-EFGH-JKLM`), nome utente e password (almeno 12 caratteri). Il codice cambia a ogni riavvio del server finché il setup non è fatto: usare sempre l'ultimo del log. Subito dopo, Vedetta propone la configurazione della verifica in due passaggi: farla.
7. In **Amministrazione → Sicurezza** decidere se rendere obbligatoria la verifica in due passaggi; in **Utenti** creare gli altri accessi (`Amministratore` o `Sola lettura`).
8. In **Amministrazione → Registrazione agent** creare un token; l'approvazione manuale dei nuovi agent è attiva in modo predefinito ed è meglio lasciarla (D-20). In **Soglie e raccolta** controllare soglie e intervalli; in **Gruppi** creare i gruppi indicati nel valore `Group` della GPO (con l'approvazione manuale gli agent non li creano da soli). SMTP arriva più avanti (punto aperto 4).
9. Firewall dell'host:
   - Ubuntu (ufw): 443/tcp (e 80/tcp per il redirect) da LAN, 22/tcp dalla rete di amministrazione.
   - Attenzione: Docker scrive regole iptables proprie che possono scavalcare ufw per le porte pubblicate dai container (catena `DOCKER-USER`).
10. Backup: backup o snapshot dell'intera VM dall'hypervisor, più eventualmente un `pg_dump` (vedi [guida di installazione](installazione.md#backup), D-15).

## Collaudo della fase 0
Criteri di accettazione della [roadmap](roadmap.md), da verificare sulla VM:
1. `scripts/verifica.sh` termina con "Verifica completata" e la CI su GitHub è verde (`gh run list --limit 3`).
2. `docker compose up -d --build` e poi `https://<IP>` porta alla pagina di login (o a `/setup` se non ci sono utenti).
3. Setup con il codice del log, attivazione della 2FA con l'app di autenticazione, uscita e nuovo accesso con password + codice.
4. Accesso con un codice di recupero (pagina "Non hai il telefono?"): il contatore dei codici rimasti scende di uno.
5. Creazione di un utente `Sola lettura`: entra, vede la Panoramica ma non le pagine `/admin` (accesso negato).
6. Cinque password sbagliate per quell'utente: il sesto tentativo, anche con la password giusta, risulta bloccato; da **Utenti** si sblocca.
7. **Sicurezza** → 2FA obbligatoria: l'utente `Sola lettura` al login successivo viene portato alla configurazione della 2FA.
8. **Registro attività** mostra login riusciti e falliti, blocchi, creazione utente e modifica dell'impostazione, con l'IP del PC da cui si è operato.
9. Dopo `docker compose restart server` gli utenti restano connessi (chiavi in `/data/keys`).

## Collaudo della fase 1
1. Token creato in **Registrazione agent**; pacchetto prodotto con `scripts/pacchetto-agent.sh` e copiato nella condivisione con lo script ([10-deploy-agent-gpo](10-deploy-agent-gpo.md)).
2. Installazione via GPO su due macchine (un server e un client): dopo il riavvio compaiono in **Endpoint** come online, con l'inventario nel Riepilogo e i volumi nella scheda Volumi. Con l'approvazione manuale attiva compaiono prima "in attesa" e partono dopo "Approva".
3. Riempire un volume di test oltre il 90% (es. `fsutil file createnew D:\riempi.bin <byte>`): entro l'intervallo dei volumi (15 min, abbassabile in **Soglie e raccolta**) compare l'avviso critico; cancellando il file si chiude da solo.
4. Spegnere uno dei due agent (`Stop-Service VedettaAgent`): dopo 15 minuti compare `agent.offline`; riavviandolo si chiude entro un minuto.
5. Spegnere il server Vedetta per qualche minuto: al ritorno gli snapshot accumulati nella coda dell'agent arrivano e il grafico non ha buchi.
6. Con SMTP (quando sarà configurato): mail di apertura e risoluzione nei casi 3 e 4.

## Collaudo della fase 3
1. Sulla VM: `docker compose up -d --build` (nessuna migrazione), poi pacchetto nuovo con `scripts/pacchetto-agent.sh` copiato nella condivisione della GPO.
2. Prima di aggiornare gli agent: il Riepilogo e la scheda Condivisioni dicono "aggiornare l'agent" e tutto il resto funziona come prima.
3. Dopo il riavvio delle due macchine di test (o lo script lanciato a mano): nel Riepilogo il pannello Rete coincide con `ipconfig /all`; nell'elenco Endpoint compare la colonna degli IP e la ricerca per IP trova la macchina.
4. Sul server di test la scheda Condivisioni coincide con `net share`, escluse `C$`, `ADMIN$`, `IPC$`, `print$`; i percorsi `\\<IP>\<nome>` si aprono da Esplora risorse.
5. Creare una condivisione (anche nascosta, es. `Prova$`) e riavviare il servizio `VedettaAgent`: compare nella scheda; rimuoverla e riavviare: sparisce.

## Aggiornamento
`git pull` nella cartella del repository, poi `scripts/installa-server.sh` (oppure `docker compose up -d --build` nella cartella `deploy`: in quel caso la versione dello zip dell'agent scaricabile dalla dashboard usa la data di build invece del commit). Le migrazioni del database si applicano all'avvio del server. Se è cambiato il `Caddyfile` serve anche `docker compose restart caddy`. Prima di un aggiornamento importante conviene un backup o uno snapshot della VM (D-15).
