# Vedetta.Agent (.NET Framework 4.7.2, servizio Windows)
Parte legata a Windows dell'agent; la logica testabile sta in `Vedetta.Agent.Core`.

| Cartella | Contenuto |
|---|---|
| `Service/` | servizio `VedettaAgent` e composizione (`AgentHost`) |
| `Config/` | lettura del registro (policy GPO, poi chiave locale) |
| `Security/` | DPAPI per la chiave API |
| `Transport/` | gestore HTTPS con pinning della CA radice di Caddy (D-13, D-16) |
| `Platform/` | WMI, servizi Windows, identità della macchina |
| `Collectors/` | collettori `system` e `volumes` |

Avvio di prova da riga di comando (PowerShell come amministratore): `Vedetta.Agent.exe --console`. Vedi docs/02-agent.md.
