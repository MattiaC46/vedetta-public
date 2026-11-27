# Vedetta

Sistema centralizzato e leggero per monitorare gli endpoint Windows (server e client). Al posto di script PowerShell sparsi che mandano report via mail: un agent installato tramite GPO e una dashboard web unica.

Non è un SIEM completo e non vuole esserlo: raccoglie poche informazioni mirate, le conserva nel tempo, segnala i problemi e soprattutto i **cambiamenti**.

## Cosa raccoglie

Dagli endpoint Windows (agent):

| Dato | Frequenza predefinita |
|---|---|
| Heartbeat (online/offline) | 60 s |
| Inventario: modello, seriale, sistema operativo e build, CPU/RAM, uptime e ultimo riavvio, schede di rete con indirizzi IP, elenco condivisioni | avvio + 24 h |
| Volumi (occupato/totale) e iSCSI | 15 min |
| Condivisioni con permessi di condivisione e NTFS | 24 h |
| Membri del gruppo Administrators locale | 1 h |
| Windows Update: aggiornamenti in attesa, ultimo installato, riavvio pendente | 6 h |
| Salute dei dischi fisici | 1 h |
| Hyper-V: VM, VHDX, checkpoint (solo se il ruolo è presente) | 15 min |

Non raccoglie eventi di Windows, sessioni né syslog di firewall e switch (decisione [D-18](docs/decisioni.md)).

## Installazione

Serve una macchina Linux con Docker e un IP statico. In breve:
```bash
git clone https://github.com/MattiaC46/vedetta-public.git vedetta && cd vedetta
scripts/installa-server.sh
```
Guida completa, dal server agli agent via GPO: [docs/installazione.md](docs/installazione.md).

## Componenti

| Cartella | Contenuto |
|---|---|
| `src/Vedetta.Contracts` | Modelli dati condivisi tra agent e server (netstandard2.0) |
| `src/Vedetta.Agent.Core` | Logica dell'agent indipendente da Windows (netstandard2.0, testabile su Linux) |
| `src/Vedetta.Agent` | Servizio Windows (.NET Framework 4.7.2): solo chiamate a Windows |
| `src/Vedetta.Server` | API, dashboard Blazor, motore avvisi (.NET 10) |
| `deploy` | Docker Compose per la VM Linux (PostgreSQL + server + Caddy) |
| `policy` | Modello ADMX per configurare l'agent via GPO (previsto in fase 5; per ora si usano le Preferenze registro) |
| `scripts` | `installa-server.sh` (installa o aggiorna il server), `pacchetto-agent.sh` (compila il pacchetto dell'agent), `verifica.sh` (build e test in container), `migrazione.sh` (genera una migrazione EF Core in container) |
| `docs` | Specifiche di progetto: **leggerle prima di scrivere codice** |

L'agent non ha un MSI: si installa con uno script di avvio GPO (`Install-VedettaAgent.ps1`, fase 1). Vedi [D-14](docs/decisioni.md) e [10-deploy-agent-gpo](docs/10-deploy-agent-gpo.md).

## Documentazione

1. [Architettura](docs/01-architettura.md)
2. [Agent](docs/02-agent.md)
3. [Server e dashboard](docs/03-server.md)
4. [API agent ↔ server](docs/04-api.md)
5. [Database](docs/05-database.md)
6. (non più usato, D-18)
7. [Avvisi e notifiche](docs/07-avvisi.md)
8. [Sicurezza](docs/08-sicurezza.md)
9. [Installazione server](docs/09-deploy-server.md)
10. [Distribuzione agent via GPO](docs/10-deploy-agent-gpo.md)
11. [Preparazione VM, GitHub e flusso di lavoro](docs/11-ambiente-sviluppo.md)
- [Roadmap](docs/roadmap.md) · [Decisioni](docs/decisioni.md) · [Punti aperti](docs/punti-aperti.md) · [Contribuire](CONTRIBUTING.md) · [Sicurezza](SECURITY.md) · Licenza [MIT](LICENSE)

## Stato

Fasi 0 e 1 consegnate nel codice (fase 1 senza SMTP e mail). Fase 3 (indirizzi IP e scheda Condivisioni) consegnata nel codice, da collaudare su Windows ([09-deploy-server](docs/09-deploy-server.md#collaudo-della-fase-3)). Poi fase 2 e fase 5, vedi [roadmap](docs/roadmap.md) e D-19.
