# Contribuire a Vedetta

Regole per chi modifica il codice. Ambiente e flusso di lavoro: [docs/11-ambiente-sviluppo](docs/11-ambiente-sviluppo.md).

## Prima di scrivere codice
- Leggere `docs/` nell'ordine indicato nel README. Le specifiche in `docs/` sono la fonte di verità.
- Le scelte tecniche in `docs/decisioni.md` non si cambiano di propria iniziativa: se una sembra sbagliata, proporre una nuova decisione (nuovo paragrafo "D-xx") e discuterla.
- Lavorare per fasi (`docs/roadmap.md`). Non anticipare funzionalità di fasi successive.
- Se un'informazione manca o è in `docs/punti-aperti.md`, chiedere invece di inventare.

## Convenzioni
- Codice, nomi di classi, metodi, variabili, tabelle e colonne: **inglese**.
- Interfaccia della dashboard, testi delle mail, messaggi di log rivolti all'amministratore, documentazione, messaggi di commit: **italiano**.
- Commenti nel codice: italiano, brevi, solo dove spiegano il "perché".
- Date sempre in UTC nel database e nell'API (ISO 8601); conversione al fuso `Europe/Rome` solo in visualizzazione.
- Dimensioni in byte (interi a 64 bit) nell'API e nel database; la formattazione (GB, TB) avviene solo nella UI e nelle mail.

## Vincoli tecnici
- Tutto deve compilare su Linux, agent net472 compreso: verifica con `scripts/verifica.sh`. Logica dell'agent non legata a Windows in `Vedetta.Agent.Core`. Niente `COMReference`.
- Niente WiX né MSI: l'agent si installa e si aggiorna con lo script di avvio GPO `Install-VedettaAgent.ps1`, il pacchetto si produce con `scripts/pacchetto-agent.sh` (D-14).
- Il server si raggiunge per IP con HTTPS e la CA interna di Caddy; gli agent riconoscono il server tramite pinning `CertThumbprint` (D-13).
- Agent: .NET Framework **4.7.2**, servizio Windows, nessuna dipendenza nativa. Pacchetti NuGet ammessi solo se compatibili con net472 e senza DLL native.
- `Vedetta.Contracts`: **netstandard2.0**, usato da agent e server. Ogni modifica ai contratti incrementa `SchemaVersion` del tipo interessato e resta retrocompatibile (il server accetta almeno la versione precedente).
- Serializzazione: `System.Text.Json` su entrambi i lati, camelCase.
- Server: .NET 10, ASP.NET Core, Blazor (render interattivo lato server), EF Core + Npgsql, PostgreSQL 17.
- Solo librerie con licenza compatibile con MIT; niente librerie a pagamento.

## Sicurezza (non negoziabile)
- L'agent **legge e invia**, non esegue comandi ricevuti dal server. Nessuna funzione di esecuzione remota, script remoti, download di eseguibili.
- L'agent non invia contenuti dei file, solo metadati.
- Le chiavi API degli agent sono salvate sul server solo come hash.
- Nessun segreto nel repository: usare `deploy/.env` (ignorato da git) e `.env.example` come modello. Il repository è pubblico: niente indirizzi, nomi o dati di ambienti reali, negli esempi solo valori generici (es. `192.168.1.50`, `192.0.2.10`, `dominio.local`).
- Ogni endpoint della dashboard richiede autenticazione; le azioni di amministrazione richiedono il ruolo `Admin`.

## Definizione di "fatto" per ogni attività
- Compila senza warning nuovi.
- Test unitari per il mapping dei dati raccolti dall'agent, il calcolo degli avvisi e il diff degli snapshot.
- Documentazione in `docs/` aggiornata se cambia un comportamento, un'API o una tabella.
- Le migrazioni EF Core sono incluse nel commit.
