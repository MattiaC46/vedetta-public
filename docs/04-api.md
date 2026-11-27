# 4. API agent ↔ server

Base: `https://<server>/api/agent/v1`. JSON camelCase, gzip ammesso in richiesta (`Content-Encoding: gzip`) e risposta. Date ISO 8601 UTC.
Tutte le chiamate tranne `enroll` richiedono `Authorization: Bearer <apiKey>` e l'intestazione `X-Agent-Id: <agentId>`.
Le API agent non usano i cookie della dashboard. Le risposte di errore hanno il corpo `{ "code": "…", "message": "…" }` (`code` può essere null).

Limiti (D-20):
- corpo della richiesta al massimo **4 MB, misurati dopo la decompressione gzip**: oltre, `413`;
- `heartbeat`, `config` e `snapshots` verificano la chiave API **prima** di leggere il corpo: senza credenziali valide la risposta è `401` e il corpo non viene né decompresso né letto;
- frequenza: `enroll` 10 richieste al minuto per IP, le altre chiamate 600 al minuto per IP (un agent che svuota la coda ne fa circa 250); oltre, `429`;
- al massimo 256 volumi per snapshot finiscono in `volume_metrics`.

In fase 1 sono attivi `enroll`, `heartbeat`, `config` e `snapshots` con i tipi `system` e `volumes`; dalla fase 3 `system` arriva in versione 2. Implementazione: `src/Vedetta.Server/Agents/`.

## GET /vedetta-root.crt (fuori dall'API)
Certificato radice della CA interna di Caddy in formato PEM, servito da Caddy (D-16). Serve all'agent con `CertThumbprint` per verificare la catena: lo accetta solo se l'impronta SHA-256 coincide.

## POST /enroll
Richiesta:
```json
{
  "enrollmentToken": "…",
  "hostname": "FS01",
  "domain": "dominio.local",
  "machineGuid": "…",
  "computerSid": "S-1-5-21-…",
  "osCaption": "Microsoft Windows Server 2022 Standard",
  "osBuild": "20348.2849",
  "agentVersion": "1.0.0",
  "group": "Server"
}
```
Risposta `200`:
```json
{ "agentId": "uuid", "apiKey": "stringa casuale 32 byte base64url", "approved": true }
```
- Token errato, scaduto o revocato: `403`. Nome host mancante: `400`.
- Stessa macchina (stesso `machineGuid` e stesso nome host) già registrata: si riusa la sua riga (storico e stato) con una chiave nuova. Lo stato resta quello attuale (un agent disattivato resta disattivato), con un'eccezione: con l'approvazione manuale, un agent **attivo** che si registra di nuovo senza che l'amministratore abbia usato "Azzera identità" torna `pending`. `machineGuid` e nome host non sono segreti: senza questa regola chi ha il token potrebbe prendere il posto di una macchina già registrata.
- `group`: se l'agent non ha già un gruppo, finisce nel gruppo con quel nome (senza distinzione tra maiuscole e minuscole). Se il gruppo non esiste viene creato solo quando l'approvazione manuale è spenta; con l'approvazione manuale i gruppi li crea l'amministratore e l'agent resta senza gruppo.
- Approvazione manuale (attiva in modo predefinito, D-20): i nuovi agent sono `pending` e `approved` è `false`; l'agent invia solo heartbeat finché un amministratore non lo approva (i dati vengono rifiutati con `409 notApproved`).
- Limite di frequenza: 10 richieste al minuto per IP (`429`).

## POST /heartbeat (ogni 60 s)
```json
{ "agentVersion": "1.0.0", "uptimeSeconds": 123456, "queueLength": 0, "configVersion": 7 }
```
Risposta: `{ "serverTimeUtc": "…", "configVersion": 8, "approved": true }`. Se `configVersion` è diverso da quello dell'agent, l'agent chiama `GET /config`. `approved` è true solo per gli agent attivi: quando passa a true l'agent avvia i collettori, quando passa a false (agent disattivato) li ferma.

## GET /config
```json
{
  "configVersion": 8,
  "collectors": {
    "system":        { "enabled": true, "intervalSeconds": 86400 },
    "volumes":       { "enabled": true, "intervalSeconds": 900 },
    "shares":        { "enabled": true, "intervalSeconds": 86400, "depth": 2, "maxFolders": 3000,
                       "excludeShares": ["print$"], "excludeFolders": ["$RECYCLE.BIN", "System Volume Information", "DfsrPrivate"] },
    "localAdmins":   { "enabled": true, "intervalSeconds": 3600 },
    "windowsUpdate": { "enabled": true, "intervalSeconds": 21600, "timeoutSeconds": 600 },
    "diskHealth":    { "enabled": true, "intervalSeconds": 3600 },
    "hyperv":        { "enabled": true, "intervalSeconds": 900, "searchOrphanVhdx": true }
  }
}
```
In fase 1 la risposta contiene solo `collectors.system` e `collectors.volumes` (con `enabled`, `intervalSeconds`, `timeoutSeconds`); le altre sezioni si aggiungono con le fasi che le usano.
La configurazione è globale (impostazione `agents.collectors`, pagina "Soglie e raccolta") con possibilità di override per gruppo e per singolo agent (colonne `config_override`, unione in quest'ordine: globale → gruppo → agent). `configVersion` è un'impronta del contenuto: cambia da sola quando cambia una delle tre parti. Server e agent applicano gli stessi limiti (intervallo tra 60 s e 7 giorni).

## POST /snapshots
```json
{
  "type": "volumes",
  "schemaVersion": 1,
  "collectedAtUtc": "…",
  "durationMs": 840,
  "errors": [],
  "data": { }
}
```
`type` ∈ `system`, `volumes`, `shares`, `localAdmins`, `windowsUpdate`, `diskHealth`, `hyperv`. La struttura di `data` per ogni tipo è definita dalle classi in `Vedetta.Contracts/Snapshots/` (una classe per tipo, documentata con commenti XML). Risposta `202`.
- `system`: `schemaVersion` 1 (fase 1) o 2 (fase 3, D-18). La versione 2 aggiunge `networkAdapters` e `shares` (elenco senza permessi):
  ```json
  {
    "networkAdapters": [
      { "name": "Ethernet0", "description": "Intel(R) Ethernet Connection", "macAddress": "02:00:00:AA:BB:CC",
        "dhcpEnabled": false,
        "addresses": [ { "address": "192.168.1.20", "prefixLength": 24 }, { "address": "fd00::20", "prefixLength": 64 } ],
        "gateways": ["192.168.1.1"], "dnsServers": ["192.168.1.10", "192.168.1.11"] }
    ],
    "shares": [
      { "name": "Dati", "path": "D:\\Dati", "description": "Cartelle condivise", "type": "disk", "hidden": false }
    ]
  }
  ```
  `type` della condivisione: `disk` o `printer`; `hidden` è vero se il nome termina con `$`. Indirizzi senza prefisso noto hanno `prefixLength` null. Con la versione 1 i due elenchi mancano e la dashboard mostra "dato non disponibile: aggiornare l'agent".
- Tipo o `schemaVersion` non gestiti, dati non validi: `400` con codice `invalidSnapshot` (l'agent scarta lo snapshot).
- `data` null (raccolta fallita): il server aggiorna solo gli errori e conserva i dati precedenti.
- `collectedAtUtc` nel futuro di oltre 10 minuti (orologio dell'endpoint sbagliato): vale l'ora di arrivo.
- Agent in attesa di approvazione: `409 notApproved`; agent disattivato: `409 disabled`.

## Errori comuni
| Codice | Significato | Comportamento agent |
|---|---|---|
| 401 + `{"code":"reenroll"}` | agent resettato o eliminato | cancella identità e si registra di nuovo |
| 401 | chiave non valida | riprova ogni ora, log errore |
| 403 (solo enroll) | token di registrazione non valido | riprova ogni ora, log errore |
| 409 `notApproved` / `disabled` | in attesa di approvazione / disattivato | solo heartbeat |
| 400 `invalidSnapshot` | snapshot non accettato | scarta, log errore |
| 413 | richiesta troppo grande | scarta lo snapshot, log errore |
| 429 | troppe richieste | attende `Retry-After` |
| 5xx / rete | errore server | coda offline |

## Versionamento
Il prefisso `/v1` cambia solo con modifiche incompatibili. Le aggiunte di campi sono compatibili e incrementano `schemaVersion` del solo tipo interessato.
