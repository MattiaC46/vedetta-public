# 5. Database (PostgreSQL 17)

Schema gestito con migrazioni EF Core. Le partizioni (solo `snapshot_history`, D-06 e D-18) sono create e rimosse da `MaintenanceJob` con SQL esplicito.

## Convenzioni e migrazioni
- Nomi di tabelle e colonne in snake_case, generati dal pacchetto `EFCore.NamingConventions` (es. `UserName` → `user_name`). Le tabelle di Identity mantengono i nomi che assegna Identity stesso (`AspNetUsers`, …).
- Date in UTC (`timestamp with time zone`), JSON in colonne `jsonb`.
- Le migrazioni stanno in `src/Vedetta.Server/Data/Migrations` e si generano sulla VM con `scripts/migrazione.sh NomeMigrazione` (dotnet-ef nel container SDK, versione fissata in `.config/dotnet-tools.json`). I file generati vanno committati insieme al codice che cambia il modello.
- All'avvio il server applica le migrazioni mancanti e crea i ruoli `Admin` e `Viewer` se non esistono (`DatabaseInitializer`). Con `Vedetta:MigrateOnStartup=false` non lo fa (usato nei test, insieme ai lavori in background, che si spengono anche con `Vedetta:BackgroundJobs=false`).
- Se il modello cambia senza una migrazione corrispondente, all'avvio EF Core segnala l'errore e il server non parte: generare sempre la migrazione prima di `docker compose up -d --build`.

## Tabelle principali
| Tabella | Contenuto | Note |
|---|---|---|
| Identity (`AspNetUsers`, …) | utenti, ruoli, 2FA | standard |
| `agents` | id, hostname, domain, machine_guid, computer_sid, group_id, os_caption, os_build, agent_version, enrolled_at, last_seen_at, status (pending/active/disabled), api_key_hash, config_override (jsonb), muted_until, reenroll_requested, uptime_seconds, queue_length, config_version, last_ip | indici su last_seen_at e machine_guid |
| `agent_groups` | id, name, config_override (jsonb) | nome unico |
| `enrollment_tokens` | id, token_hash, description, created_at, expires_at, revoked | token_hash unico |
| `snapshot_latest` | agent_id, type, schema_version, collected_at, received_at, data (jsonb), errors (jsonb) | PK (agent_id, type) |
| `snapshot_history` | come sopra + id | solo tipi `system`, `localAdmins`, `shares`, `diskHealth`, `windowsUpdate`; partizionata per mese |
| `volume_metrics` | id, agent_id, volume_key, ts, total_bytes, free_bytes | non partizionata (D-17); indice (agent_id, volume_key, ts); base dei grafici |
| `changes` | id, agent_id, type, ts, kind (added/removed/modified), subject, before (jsonb), after (jsonb) | indice (agent_id, ts) |
| `alerts` | id, rule_key, severity, agent_id, subject_key, title, details (jsonb), opened_at, acknowledged_at, acknowledged_by, resolved_at, last_notified_at, note | unicità sugli avvisi aperti (rule_key, agent_id, subject_key) con filtro `resolved_at IS NULL` |
| `notifications` | id, alert_id, kind (open/resolve/digest), status, attempts, sent_at, error | coda mail |
| `settings` | key, value (jsonb), updated_at, updated_by | soglie, SMTP, conservazione, config collettori globale |
| `audit_log` | id, ts, user_name, action, target, details (jsonb), ip | indice su ts |

Presenti dalla fase 0: Identity, `settings`, `audit_log`. Dalla fase 1: `agents`, `agent_groups`, `enrollment_tokens`, `snapshot_latest`, `volume_metrics`, `alerts`. Le altre tabelle arrivano con le fasi che le usano. Eliminando un agent si eliminano a cascata i suoi snapshot, metriche e avvisi; eliminando un gruppo gli agent restano senza gruppo.

Nota: in PostgreSQL una tabella partizionata richiede che la colonna di partizione faccia parte di chiavi primarie e vincoli di unicità: in `snapshot_history` la colonna di partizione (`collected_at`) dovrà far parte della chiave primaria.

Gli indirizzi IP e l'elenco delle condivisioni (fase 3, D-18) non hanno tabelle proprie: stanno nel JSONB dello snapshot `system` (`snapshot_latest`, `snapshot_history`) e le loro differenze in `changes`. La ricerca per IP nell'elenco Endpoint legge `snapshot_latest`. La colonna `agents.last_ip` resta un'altra cosa: è l'indirizzo da cui il server vede arrivare l'agent (può essere un NAT o una VPN).

Tabelle non più previste (D-18): `win_events`, `syslog_devices`, `syslog_messages`.

## Chiavi di `settings`
| Chiave | Valore | Dalla |
|---|---|---|
| `security.require2fa` | `true` / `false` (assente = `false`) | fase 0 |
| `agents.manualApproval` | `true` / `false` (assente = `true`, D-20): i nuovi agent restano in attesa di approvazione | fase 1 |
| `alerts.thresholds` | `{ "volumeWarningPercent": 80, "volumeCriticalPercent": 90, "offlineMinutes": 15, "offlineLongHours": 24 }` | fase 1 |
| `agents.collectors` | configurazione globale dei collettori, stesso formato di `collectors` in `GET /config` ([04-api](04-api.md)) | fase 1 |

## Azioni di `audit_log`
`user_name` è chi ha eseguito l'azione (null se sconosciuto, es. login con un nome utente inesistente, che finisce in `details.attemptedUserName`); `target` è l'oggetto (utente modificato o chiave di impostazione); `ip` è l'indirizzo del client ricavato dagli header di Caddy.

| Azione | Quando | `details` |
|---|---|---|
| `setup.completed` | creazione del primo amministratore | |
| `login.success` | accesso riuscito | `method`: `password`, `totp`, `recovery` |
| `login.failed` | password errata o utente inesistente | `attemptedUserName` se l'utente non esiste |
| `login.locked` | tentativo su account bloccato (o blocco appena scattato) | |
| `login.2fa-failed` | codice TOTP o di recupero errato | `method` |
| `logout` | uscita | |
| `account.password-changed` | l'utente cambia la propria password | |
| `account.2fa-enabled`, `account.2fa-disabled`, `account.recovery-codes` | gestione della propria 2FA | |
| `user.created`, `user.role-changed`, `user.locked`, `user.unlocked`, `user.password-reset`, `user.2fa-reset`, `user.deleted` | gestione utenti da parte di un Admin | `role`, oppure `from`/`to` per il cambio ruolo |
| `settings.changed` | modifica di un'impostazione | `from`, `to` (soglie e raccolta: valori salvati) |
| `agent.enrolled` | registrazione di un agent (utente null, `target` = nome host) | `agentId`, `token` (descrizione), `status`, `reused`, `group` |
| `agent.approved`, `agent.reset`, `agent.disabled`, `agent.enabled`, `agent.deleted` | gestione endpoint da parte di un Admin | `agentId` |
| `agent.group-changed` | cambio gruppo di un endpoint | `from`, `to` |
| `agent.muted`, `agent.unmuted` | silenziamento degli avvisi di un endpoint | `untilUtc` |
| `token.created`, `token.revoked` | token di registrazione (`target` = descrizione) | `validDays` |
| `group.created`, `group.renamed`, `group.deleted` | gestione gruppi | `from` per la rinomina |
| `alert.acknowledged` | avviso preso in carico (`target` = titolo) | `alertId`, `rule` |
