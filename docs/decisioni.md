# Decisioni di progetto

Ogni decisione ha un codice. Per cambiarne una, aggiungere una nuova voce che la sostituisce, con motivazione.

## D-01 Server su VM Linux con Docker Compose
Ubuntu 26.04 LTS. Tre container: PostgreSQL, Vedetta.Server, Caddy. Aggiornamenti e backup semplici, nessuna licenza Windows Server.

## D-02 Server in .NET 10 (ASP.NET Core + Blazor)
Stesso linguaggio dell'agent: i contratti dati sono una libreria condivisa (`Vedetta.Contracts`) e non si duplicano. ASP.NET Core Identity offre già utenti, lockout e 2FA con app di autenticazione (TOTP). Blazor con render lato server evita un progetto frontend separato (niente npm, niente build JavaScript).

## D-03 Agent in .NET Framework 4.7.2
È già presente su Windows 10 1803+, Windows 11, Server 2019, Server 2022/2025, quindi il pacchetto resta piccolo (pochi MB) e non installa runtime. Su Server 2016 il framework 4.7.2 va installato prima (spesso già presente via Windows Update).
Alternativa scartata: .NET 10 self-contained (pacchetto da 30-70 MB, aggiornamenti del runtime a carico nostro).
> Modificata da D-14: la verifica della presenza di .NET 4.7.2 la fa lo script di installazione, non più un MSI.

## D-04 Collettore Hyper-V tramite PowerShell incorporato
La logica di `Report-HyperV.ps1` è complessa e si appoggia al modulo Hyper-V. L'agent la esegue in un runspace PowerShell 5.1 interno al processo (riferimento `System.Management.Automation`), con lo script incluso come risorsa dell'assembly (non un file modificabile su disco), e riceve il risultato come JSON. Gli altri collettori sono scritti in C# con WMI/CIM e API Windows.
Lo script incorporato è parte del codice dell'agent: non viene mai scaricato dal server (vedi regola di sicurezza in CONTRIBUTING.md).

## D-05 Comunicazione solo dall'agent verso il server (HTTPS)
Nessuna porta aperta sugli endpoint. Autenticazione con chiave API per agent, inviata come `Authorization: Bearer`. Il server salva solo l'hash SHA-256 della chiave.

## D-06 PostgreSQL con JSONB + tabelle partizionate
Gli snapshot sono salvati come JSONB (flessibili, versionati con `schemaVersion`). Le serie da interrogare o graficare (volumi, eventi, syslog) hanno tabelle con colonne vere. Eventi e syslog sono partizionati per data: la cancellazione per scadenza è un `DROP` di partizione, istantaneo.
> Modificata da D-17 per `volume_metrics`, che non è partizionata, e da D-18: eventi e syslog non si raccolgono più; resta partizionata solo `snapshot_history`.

## D-07 Ricevitore syslog nello stesso processo del server
> Sostituita da D-18: il syslog non si raccoglie più.

Testo originale: per un ambiente piccolo/medio è sufficiente. È scritto come `BackgroundService` con coda interna e scrittura a blocchi (COPY binario di Npgsql), così non rallenta la dashboard. Se in futuro servisse, lo stesso container può partire in sola modalità syslog (variabile `VEDETTA_ROLE=syslog`).

## D-08 Avvisi calcolati dal server
Le soglie sono configurate in dashboard; l'agent non conosce le soglie e invia dati grezzi.

## D-09 Mail con MailKit
Supporta sia 587 (STARTTLS) sia 465 (SSL implicito) e i relay senza autenticazione, superando il limite degli script attuali.

## D-10 Autenticazione dashboard: utente e password + 2FA TOTP facoltativa
ASP.NET Core Identity. Ruoli `Admin` e `Viewer`. 2FA attivabile dal singolo utente, rendibile obbligatoria da un Admin. Nessuna integrazione AD/LDAP nella prima versione.

## D-11 Aggiornamento agent via GPO
> Sostituita da D-14 (niente MSI). Resta valido che il server mostra la versione di ogni agent ed evidenzia quelli non aggiornati.

Testo originale: MSI con `MajorUpgrade` e stesso `UpgradeCode`: la nuova versione si pubblica nella GPO e sostituisce la precedente.

## D-12 Sviluppo tramite chat del progetto Claude, repository sul server
La VM Ubuntu 26.04 è **sia il server di produzione sia il posto dove vive il repository** (`~/vedetta`). Il codice viene scritto nelle chat del progetto su claude.ai e consegnato come zip di modifiche. Conseguenze:
- Claude nelle chat non può compilare né eseguire i test sul server: ogni consegna va verificata con `scripts/verifica.sh` sulla VM e gli errori vanno riportati nella chat. Per questo le attività devono essere piccole (pochi file per consegna).
- Formato di consegna: uno zip con i file **completi** nei loro percorsi relativi alla radice del repo, più `ELIMINA.txt` se servono cancellazioni; si applica con `scripts/applica-modifiche.sh`. Nella chat Claude indica anche il messaggio di commit.
- Sul server non si installa l'SDK .NET: build e test girano nel container `mcr.microsoft.com/dotnet/sdk:10.0` (`scripts/verifica.sh`), l'immagine del server si costruisce con `docker compose build` (Dockerfile multi-stage).
- Tutto deve compilare su Linux: la logica dell'agent indipendente da Windows sta in `Vedetta.Agent.Core` (netstandard2.0) con test net10.0; `Vedetta.Agent` (net472, con i reference assemblies) compila su Linux ma non si esegue. Niente `COMReference` nei .csproj (l'API Windows Update si usa con late binding).
- Anche il pacchetto dell'agent si produce sulla VM (D-14); GitHub Actions esegue solo build e test su ubuntu-latest. L'agent completo si prova su una VM/PC Windows di test.
- Dopo ogni push la conoscenza del progetto Claude va risincronizzata con GitHub.

## D-13 HTTPS su indirizzo IP con la CA interna di Caddy (nessun certificato da gestire)
Il sistema è solo interno, senza nome DNS né CA aziendale: agent e browser raggiungono il server con `https://<IP della VM>`.
- Caddy genera da solo una CA locale (`tls internal`) e il certificato per l'IP, e lo rinnova automaticamente. Non c'è nessun file di certificato da creare, acquistare o distribuire.
- Gli agent non si fidano della CA tramite l'archivio certificati di Windows ma tramite **pinning**: il valore di registro `CertThumbprint` contiene l'impronta SHA-256 della CA radice di Caddy. L'agent accetta la connessione solo se la catena presentata termina con quella radice e il certificato è valido per l'indirizzo. Senza `CertThumbprint` l'agent usa la normale validazione di Windows.
- La radice di Caddy dura circa 10 anni e sta nel volume dati di Caddy. Se il volume va perso la radice cambia e `CertThumbprint` va aggiornato nella GPO: il volume va conservato (backup della VM, D-15).
- Il browser dell'amministratore mostra un avviso finché la radice di Caddy non viene importata tra le autorità radice attendibili del suo PC (facoltativo, consigliato).
- L'IP della VM deve restare statico: cambiarlo significa aggiornare `ServerUrl` nella GPO.
- Perché non HTTP in chiaro: chiavi API degli agent, token di registrazione, password e cookie della dashboard viaggerebbero leggibili sulla rete, e il cookie `Secure` della dashboard non funzionerebbe.
Se in futuro arrivano un nome DNS o una CA aziendale basta cambiare il Caddyfile e aggiornare (o togliere) `CertThumbprint`.
> Completata da D-16: come l'agent ottiene la radice da confrontare.

## D-14 Niente WiX/MSI: installazione dell'agent con script di avvio GPO
Decisione del 26/10/2026: non si usa WiX Toolset (condizioni della Open Source Maintenance Fee) né altri strumenti per creare MSI.
- **Pacchetto agent**: cartella con `Vedetta.Agent.exe`, le DLL e un file con la versione, compilata su Linux nel container SDK. Non serve GitHub Actions su Windows.
- **Distribuzione**: uno script PowerShell `Install-VedettaAgent.ps1` (nel repository, scritto in fase 1) viene eseguito come **script di avvio del computer** da GPO, quindi come SYSTEM. Legge il pacchetto da una condivisione di dominio e:
  1. verifica Windows x64 e .NET Framework 4.7.2 (`Release` ≥ 461808); se mancano scrive l'errore nel proprio log ed esce;
  2. confronta la versione nella condivisione con quella installata e, se coincidono, non fa nulla;
  3. altrimenti ferma il servizio, copia i file in `C:\Program Files\Vedetta\Agent\`, crea o aggiorna il servizio `VedettaAgent` (avvio automatico ritardato, LocalSystem, riavvio dopo 1 min ai primi tre errori), imposta le ACL di `C:\ProgramData\Vedetta\` e riavvia il servizio;
  4. scrive il proprio log in `C:\ProgramData\Vedetta\Logs\setup.log`.
  Con `-Uninstall` rimuove servizio e programma (i dati in ProgramData restano, salvo `-RemoveData`).
- **Configurazione**: valori di registro in `HKLM\SOFTWARE\Policies\Vedetta\Agent` impostati via GPO (preferenze registro, in fase 5 modello ADMX). Per le installazioni manuali lo script accetta `-ServerUrl`, `-EnrollmentToken`, `-Group`, `-CertThumbprint` e li scrive in `HKLM\SOFTWARE\Vedetta\Agent`, con la precedenza descritta in [02-agent](02-agent.md). Le proprietà MSI non esistono più.
- **Aggiornamento**: si copia la nuova versione nella condivisione; gli endpoint si aggiornano al riavvio successivo. Sui server che si riavviano di rado si esegue lo script a mano.
- **Sicurezza**: la condivisione è leggibile da `Domain Computers` e scrivibile solo dagli amministratori di dominio, perché lo script gira come SYSTEM. Lo script arriva dalla GPO di dominio, non dal server Vedetta: la regola "l'agent non esegue script ricevuti dal server" resta rispettata. In fase 5 exe, DLL e script vengono firmati (punto aperto 9).
Sostituisce D-11 e le parti di D-03 e D-12 che riguardavano l'MSI. Il progetto `src/Vedetta.Agent.Installer` viene eliminato e `Vedetta.Linux.slnf` non serve più (`scripts/verifica.sh` usa la soluzione completa).

## D-15 Backup: per ora affidato a Proxmox
La VM gira su Proxmox: per ora la protezione dei dati è il backup/snapshot della VM intera, che comprende database, volume di Caddy con la CA (D-13) e chiavi di Data Protection. Nella fase 0 non ci sono né backup automatico prima delle migrazioni né cron `pg_dump`. Prima di un aggiornamento importante del server è consigliato uno snapshot Proxmox. La strategia definitiva (eventuale `pg_dump` aggiuntivo, prova di ripristino) si decide in fase 5.

## D-16 L'agent scarica la radice di Caddy e la verifica con l'impronta
Fase 1. Durante la connessione TLS Caddy presenta il certificato del server e l'intermedio, **non la radice**: con la sola impronta l'agent non può verificare che la catena termini con la radice giusta.
- Caddy pubblica il certificato radice (dato pubblico) su `https://<IP>/vedetta-root.crt`, leggendolo dal proprio volume dati (`deploy/Caddyfile`).
- Al primo avvio, o se la copia salvata non corrisponde più, l'agent lo scarica senza validare la connessione e lo accetta **solo se l'impronta SHA-256 coincide con `CertThumbprint`**: la fiducia viene dall'impronta (GPO), non dal canale. La copia verificata resta in `C:\ProgramData\Vedetta\server-root.cer`.
- Da quel momento ogni connessione è accettata solo se la catena costruita con quella radice termina con essa, i certificati sono validi nel tempo e il certificato è emesso per l'indirizzo del server (se Windows segnala il nome non corrispondente, l'agent controlla l'IP nel Subject Alternative Name).
- Se la radice cambia (volume di Caddy perso) l'agent rifiuta il nuovo certificato finché `CertThumbprint` non viene aggiornato nella GPO.

## D-17 `volume_metrics` non partizionata
Fase 1, con al massimo 20 endpoint (punto aperto 1): circa 8.000 righe al giorno, meno di 3 milioni l'anno. Una tabella normale con indice (agent, volume, istante) basta e si gestisce con le migrazioni EF Core; la pulizia dei dati vecchi (fase 5, `MaintenanceJob`) sarà un `DELETE` per data. Se il numero di endpoint crescesse di molto si passa a una tabella partizionata per mese come previsto da D-06.

## D-18 Niente eventi Windows, sessioni e syslog; sì indirizzi IP ed elenco condivisioni
Decisione del 26/10/2026 (cambio di perimetro deciso dal committente).
- **Si tolgono** la vecchia fase 3 (eventi e sessioni) e la fase 4 (syslog):
  - agent: lettore eventi (bookmark, categorie, filtri), collettori `sessions` e `openFiles`;
  - API: `POST /events` e la sezione `events` di `GET /config`;
  - server: ricevitore syslog (`SyslogListener`), gestione dispositivi e parser, variabile `VEDETTA_ROLE`;
  - dashboard: pagine Accessi e Syslog, schede Accessi, Sessioni e file aperti, Eventi critici;
  - database: tabelle `win_events`, `syslog_devices`, `syslog_messages` e colonna `alerts.device_id`;
  - avvisi: `logon.bruteforce`, `logon.lockout`, `system.crash`, `disk.errors`, `syslog.deviceSilent`, `syslog.severity`.
- **Si aggiungono** (nuova fase 3, "Indirizzi IP e condivisioni"):
  - il collettore `system` passa a `schemaVersion` 2 e invia anche le schede di rete attive (nome, MAC, indirizzi IPv4/IPv6 con prefisso, gateway, DNS, DHCP) e l'elenco delle condivisioni (nome, percorso locale, descrizione, tipo). Il server accetta anche la versione 1;
  - gli indirizzi IP compaiono nel Riepilogo e nell'elenco Endpoint; la nuova scheda **Condivisioni** del dettaglio endpoint mostra l'elenco con i percorsi `\\<IP>\<condivisione>` e, quando ci sono, i permessi raccolti dal collettore `shares` della fase 2 (la scheda "Condivisioni e permessi" confluisce in questa).
- **Conseguenze:**
  - `admins.changed` nasce solo dal diff di `localAdmins` (ogni ora), non più in tempo reale dagli eventi 4732/4733;
  - non servono più le policy di audit di Windows né la verifica privacy su accessi e sessioni (punto aperto 11); restano dati personali solo i nomi degli account nei permessi e negli amministratori locali;
  - sulla VM non si apre la porta 514; le risorse della VM si valutano solo sul numero di endpoint;
  - la fase 5 mantiene il suo numero e il suo contenuto, senza la parte di conservazione di eventi e syslog;
  - si eliminano `docs/06-syslog.md` e i punti aperti 2, 6 e 11. La numerazione dei documenti non cambia (dopo `05` viene `07`).
- Residui da togliere con la prima attività di codice: `VEDETTA_ROLE` in `deploy/docker-compose.yml` e `deploy/.env.example` (il server non la legge). Tolti in fase 3.
Sostituisce D-07 e la parte di D-06 su eventi e syslog.

## D-19 La fase 3 si fa prima della fase 2
Decisione del 26/10/2026 (committente). Indirizzi IP ed elenco delle condivisioni servono subito, mentre la fase 2 non è ancora iniziata. Ordine delle fasi: 0, 1, 3, 2, 5; i numeri non cambiano.
- Le parti della fase 3 che dipendono dalla fase 2 passano alla fase 2: permessi nella scheda Condivisioni (con esportazione CSV) e differenze di indirizzi IP e condivisioni nella tabella `changes`.
- In fase 3 la scheda Condivisioni mostra solo l'elenco dal collettore `system`; il collettore `shares` (fase 2) aggiungerà i permessi nella stessa scheda.

## D-20 Repository pubblico con licenza MIT
Decisione del 27/11/2026 (committente). Sostituisce la risposta al punto aperto 12 ("repository privato, nessuna licenza") e l'indicazione di [11-ambiente-sviluppo](11-ambiente-sviluppo.md) di tenere il repository privato.
- Vedetta diventa un repository **pubblico**, con licenza **MIT**, che altri possono scaricare e installare.
- Si pubblica un **repository nuovo** con un solo commit iniziale: la cronologia attuale contiene indirizzi mail aziendali (negli script legacy e come autori dei commit) e non va pubblicata. Il repository privato attuale resta come archivio.
- **`legacy/powershell` viene eliminato** (conteneva indirizzi reali). Per la logica ancora da portare nelle fasi 2 e 5 (permessi delle condivisioni, Hyper-V) si consulta l'archivio privato.
- Installazione per terzi: `scripts/installa-server.sh` (crea `deploy/.env`, avvia, stampa impronta e codice di setup) e la guida [installazione](installazione.md).
- Correzioni di sicurezza fatte prima della pubblicazione, dopo una revisione del codice:
  - **cartella dati dell'agent**: lo script di installazione e l'agent rifiutano o mettono da parte una `C:\ProgramData\Vedetta` creata da un utente o con junction, impostano proprietario e ACL, e si fermano se non ci riescono ([08-sicurezza](08-sicurezza.md));
  - **API agent**: corpo al massimo 4 MB dopo la decompressione, chiave API verificata prima di leggere il corpo, limite di frequenza per IP su tutte le chiamate, al massimo 256 volumi per snapshot in `volume_metrics` ([04-api](04-api.md));
  - **registrazione**: l'approvazione manuale è attiva in modo predefinito (`agents.manualApproval` assente vale `true`; sulle installazioni esistenti che non l'hanno mai salvata i nuovi agent passano in attesa, quelli già registrati non cambiano). Con l'approvazione manuale un agent attivo che si registra di nuovo senza "Azzera identità" torna in attesa, e gli agent non creano gruppi nuovi. Motivo: il token nella GPO è leggibile da ogni utente del dominio (SYSVOL).
- **Flusso di sviluppo con le chat di claude.ai (D-12) fuori dal repository**: eliminati `CLAUDE.md`, `docs/progetto-claude.md` e `scripts/applica-modifiche.sh`. Le regole del progetto passano in `CONTRIBUTING.md`; [11-ambiente-sviluppo](11-ambiente-sviluppo.md) descrive un flusso normale (modifica, `scripts/verifica.sh`, commit). Di D-12 restano validi build e test in container e la compilazione su Linux.
