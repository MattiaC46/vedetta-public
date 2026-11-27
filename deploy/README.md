# Deploy

| File | Contenuto |
|---|---|
| `docker-compose.yml` | servizi `db` (PostgreSQL 17), `server` (immagine costruita dal repository), `caddy` (HTTPS sull'IP, D-13) |
| `Caddyfile` | proxy verso il server con la CA interna di Caddy; pubblica la radice su `/vedetta-root.crt` per gli agent (D-16) |
| `.env.example` | modello delle variabili: copiarlo in `.env` (ignorato da git, permessi 600) |
| `agent/Install-VedettaAgent.ps1` | installazione, aggiornamento e disinstallazione dell'agent (script di avvio GPO, D-14); va nella condivisione insieme al pacchetto prodotto da `scripts/pacchetto-agent.sh` |

Procedura completa in [docs/09-deploy-server.md](../docs/09-deploy-server.md) e [docs/10-deploy-agent-gpo.md](../docs/10-deploy-agent-gpo.md).
