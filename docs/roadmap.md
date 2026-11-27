# Roadmap

Le fasi si fanno nell'ordine 0, 1, 3, 2, 5 (D-18, D-19). Ogni fase si chiude solo quando i criteri di accettazione sono verificati su un ambiente reale (almeno un server e un client di test).

## Fase 0 – Fondamenta
- Soluzione `Vedetta.sln` con i progetti in `src/` e i riferimenti corretti (Contracts e Agent.Core netstandard2.0, Agent net472, Server net10.0, test xUnit net10.0). Build e test devono funzionare con `scripts/verifica.sh`.
- `Dockerfile` multi-stage del server (build con sdk:10.0, esecuzione con aspnet:10.0), `deploy/docker-compose.yml` con `build:` dal repository, `.env.example`, Caddyfile funzionanti (HTTPS sull'IP con la CA interna di Caddy, D-13).
- GitHub Actions: build e test su ubuntu-latest.
- Server: pagina `/setup`, login, logout, gestione utenti, 2FA TOTP con codici di recupero, ruoli Admin/Viewer, registro attività.
- Migrazione iniziale del database.

**Accettazione:** `scripts/verifica.sh` passa sulla VM; `docker compose up -d --build` porta a una dashboard raggiungibile su `https://<IP>` con login e 2FA funzionanti; la CI su GitHub è verde.

## Fase 1 – MVP: endpoint, volumi, avvisi base
- Agent: servizio, lettura configurazione da registro, registrazione, heartbeat, coda offline, log su file, pinning `CertThumbprint` (D-13, D-16).
- Collettori `system` e `volumes` (incluso iSCSI).
- Pacchetto agent compilato sulla VM e script `Install-VedettaAgent.ps1` per lo script di avvio GPO: installazione, aggiornamento, disinstallazione, verifica .NET 4.7.2 (D-14).
- Server: API `enroll`, `heartbeat`, `config`, `snapshots`; token di registrazione; approvazione; gruppi.
- Dashboard: Panoramica, elenco Endpoint, dettaglio con schede Riepilogo e Volumi (grafico storico).
- Avvisi `agent.offline*`, `volume.*`, `iscsi.disconnected`; SMTP con mail di prova; mail apertura/risoluzione.

**Stato:** consegnato tutto tranne SMTP e mail (punto aperto 4, rinviato): gli avvisi si aprono, si aggiornano e si chiudono nella pagina Avvisi. In più: pagina Avvisi con presa in carico, impostazioni di soglie e intervalli di raccolta.

**Accettazione:** installazione via GPO su 2 macchine, comparsa in dashboard, mail ricevuta riempiendo un volume di test oltre il 90% e spegnendo un agent. Finché manca SMTP: avviso visibile in dashboard nei due casi.

## Fase 3 – Indirizzi IP e condivisioni
Sostituisce la vecchia fase 3 (eventi e sessioni), vedi D-18. Si fa prima della fase 2 (D-19).
- Collettore `system` con `schemaVersion` 2: schede di rete attive con indirizzi IP, elenco delle condivisioni ([02-agent](02-agent.md)). Il server accetta anche la versione 1.
- Riepilogo con le schede di rete; colonna IP e ricerca per IP nell'elenco Endpoint.
- Scheda **Condivisioni** nel dettaglio endpoint: elenco con tipo, percorso locale, descrizione e percorsi `\\<IP>\<condivisione>` e `\\<nome host>\<condivisione>`.
- Tolto `VEDETTA_ROLE` da `docker-compose.yml` e `.env.example` (residuo di D-18).

**Stato:** consegnata nel codice, da collaudare su Windows.

**Accettazione:** su un server e un client di test, dopo l'aggiornamento dell'agent, le schede di rete mostrate coincidono con `ipconfig /all` e le condivisioni con `net share` (escluse quelle amministrative); una condivisione creata o rimossa compare o sparisce dopo il riavvio del servizio dell'agent (o entro l'intervallo di `system`). Un agent della fase 1 continua a funzionare e la dashboard indica "aggiornare l'agent".

## Fase 2 – Stato e modifiche
Si fa dopo la fase 3 (D-19).
- Collettori `shares`, `localAdmins`, `windowsUpdate`, `diskHealth`.
- Motore di diff e tabella `changes`; pagina Modifiche.
- Permessi di condivisione e NTFS nella scheda Condivisioni della fase 3, per ogni condivisione, con esportazione CSV; schede Amministratori locali, Aggiornamenti, Dischi.
- Diff di `system` esteso: indirizzi IP cambiati, condivisioni aggiunte o rimosse nella tabella `changes` (spostato dalla fase 3, D-19).
- Avvisi corrispondenti; riepilogo giornaliero.

**Accettazione:** aggiungere un utente agli Administrators e cambiare un permesso NTFS producono le modifiche e le mail attese.

## Fase 4 – Syslog
Eliminata da D-18.

## Fase 5 – Hyper-V e rifinitura
- Collettore `hyperv` con script incorporato derivato da `Report-HyperV.ps1`; scheda Hyper-V; avvisi `hyperv.*`.
- `MaintenanceJob` completo (conservazione, comprese le partizioni mensili di `snapshot_history` e la pulizia di `volume_metrics`, D-17); strategia di backup definitiva (D-15) documentata e provata con un ripristino.
- Modello ADMX in `policy/`.
- Firma di exe, DLL e script di installazione dell'agent.
- Aggiornamento di `docs/09` e `docs/10` con la procedura definitiva.
