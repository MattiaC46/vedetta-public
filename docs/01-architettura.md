# 1. Architettura

## Obiettivo
Vedere in un'unica dashboard lo stato di tutti gli endpoint Windows, ricevere avvisi via mail quando qualcosa non va o cambia, conservare lo storico.

## Schema

```
 Endpoint Windows (N)                       VM Linux (Ubuntu 26.04)
 ┌─────────────────────┐   HTTPS 443        ┌──────────────────────────────────────┐
 │ Vedetta Agent       │ ─────────────────▶ │ Caddy (TLS)                          │
 │ servizio, SYSTEM    │  solo in uscita    │   │                                  │
 │ - collettori        │                    │   ▼                                  │
 │ - coda locale       │                    │ Vedetta.Server (.NET 10)             │
 └─────────────────────┘                    │  - API agent      /api/agent/v1      │
                                            │  - Dashboard      Blazor + Identity  │
                                            │  - Motore avvisi + mail              │
                                            │  - Job conservazione dati            │
                                            │   │                                  │
                                            │   ▼                                  │
 Amministratore ── browser HTTPS ─────────▶ │ PostgreSQL 17                        │
                                            └──────────────────────────────────────┘
```

## Dati: snapshot di stato

L'agent invia solo **snapshot**: fotografie periodiche (inventario con indirizzi IP ed elenco condivisioni, volumi, permessi delle condivisioni, admin locali, aggiornamenti, dischi, Hyper-V). Per ognuna il server conserva:
- l'ultimo valore (per la dashboard);
- lo storico dove serve un grafico (es. occupazione volumi);
- l'elenco delle **differenze** rispetto allo snapshot precedente (tabella `changes`), che è la parte più utile: nuova condivisione, permesso cambiato, nuovo amministratore, indirizzo IP cambiato.

Eventi di Windows, sessioni e syslog non si raccolgono (D-18).

## Flusso dell'agent
1. Al primo avvio legge `ServerUrl` e `EnrollmentToken` dal registro (GPO o script di installazione) e si registra: riceve `agentId` e una chiave API personale.
2. Invia l'heartbeat ogni 60 s; il server risponde con la versione della configurazione e, se cambiata, l'agent scarica la nuova configurazione (intervalli e parametri dei collettori).
3. Ogni collettore gira al suo intervallo e invia lo snapshot.
4. Se il server non è raggiungibile, i dati finiscono in una coda su disco e vengono reinviati dopo.

## Motore avvisi
Gira sul server, non sull'agent: le soglie si cambiano dalla dashboard senza toccare gli endpoint. Valuta i dati all'arrivo e con un controllo periodico (es. agent offline). Ogni avviso ha uno stato (aperto, preso in carico, risolto) e genera mail all'apertura e alla risoluzione. Dettagli in [07-avvisi](07-avvisi.md).

## Cosa NON fa (per scelta)
- Nessuna esecuzione remota di comandi sugli endpoint.
- Nessuna raccolta di eventi di Windows, sessioni, file aperti o syslog (D-18), e quindi nessuna correlazione stile SIEM.
- Nessun aggiornamento automatico dell'agent: gli aggiornamenti passano dalla GPO (nuovo pacchetto nella condivisione, D-14).
- Nessun monitoraggio di Linux/macOS nella prima versione.
