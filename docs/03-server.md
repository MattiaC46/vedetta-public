# 3. Server e dashboard

## Struttura del processo `Vedetta.Server`
| Parte | Tipo | Descrizione |
|---|---|---|
| API agent | Minimal API | `/api/agent/v1/*`, autenticazione con chiave API (`Agents/AgentAuthenticator`) |
| Dashboard | Blazor, render interattivo lato server | pagine sotto `/`, autenticazione con cookie di Identity |
| `AlertEngine` | BackgroundService | valuta le regole ogni 60 s e su segnalazione dall'ingest |
| `Notifier` | BackgroundService | invia le mail in coda (MailKit), con ritentativi |
| `MaintenanceJob` | BackgroundService | ogni notte: crea le partizioni future di `snapshot_history`, elimina quelle scadute, pulisce dati vecchi |

Presenti dalla fase 1: API agent, `AlertEngine` (avvisi agent offline; gli avvisi dei volumi si valutano all'arrivo dei dati). `Notifier` arriva con SMTP, `MaintenanceJob` in fase 5. Il ricevitore syslog e la variabile `VEDETTA_ROLE` non sono più previsti (D-18).

Render delle pagine: le pagine di accesso, di amministrazione e quelle di monitoraggio della fase 1 sono renderizzate lato server senza circuito interattivo (form POST classici, filtri in GET), perché il login deve poter scrivere il cookie e perché per i dati della fase 1 basta ricaricare la pagina. Il render interattivo (`@rendermode InteractiveServer`) è abilitato e si usa pagina per pagina dove servirà aggiornamento in tempo reale. Il grafico dello storico dei volumi è un SVG generato dal server, senza JavaScript (compatibile con la CSP di Caddy).

## Elaborazione in ingresso
1. Validazione dello schema (`type` + `schemaVersion`).
2. Scrittura in `snapshot_latest` (sovrascrive) e, per i tipi con storico, in `snapshot_history`.
3. Per `volumes`: righe in `volume_metrics` per i grafici.
4. **Diff**: per `shares`, `localAdmins`, `system` (cambio sistema operativo/build, RAM, indirizzi IP, condivisioni aggiunte/rimosse), `diskHealth` (cambio stato), `hyperv` (VM aggiunte/rimosse, cambio stato) il server confronta con lo snapshot precedente e scrive le differenze in `changes`. Il diff confronta per chiave stabile (es. condivisione = nome; ACE = SID + tipo + diritti + ambito), non per posizione.
5. Notifica al motore avvisi.

In fase 1 (`Agents/SnapshotIngestService`): tipi `system` e `volumes` (dalla fase 3 `system` anche in versione 2); lo snapshot `system` aggiorna anche nome, dominio e sistema operativo dell'agent; lo storico degli snapshot e il diff arrivano in fase 2.

## Pagine della dashboard
| Pagina | Contenuto |
|---|---|
| **Panoramica** | conteggio endpoint online/offline, avvisi aperti per gravità, volumi più pieni, ultime modifiche |
| **Endpoint** | tabella filtrabile (anche per indirizzo IP): nome, gruppo, stato, indirizzi IP, sistema operativo, ultimo contatto, volume più pieno, aggiornamenti in attesa, riavvio pendente, avvisi, versione agent |
| **Dettaglio endpoint** (schede) | Riepilogo (con schede di rete e indirizzi IP) · Volumi (con grafico storico) · Dischi · Aggiornamenti · Condivisioni (elenco con percorsi `\\<IP>\<condivisione>` e permessi) · Amministratori locali · Hyper-V · Modifiche · Configurazione agent (override) |
| **Modifiche** | registro globale delle differenze (permessi, admin, condivisioni, VM…) con filtro |
| **Avvisi** | aperti / presi in carico / risolti, con storico e note |
| **Impostazioni** (Admin) | soglie e regole avvisi, SMTP e destinatari, configurazione collettori (globale e per gruppo), token di registrazione, approvazione agent, conservazione dati, utenti, registro attività |

Esportazione CSV per le tabelle principali (condivisioni e permessi, elenco endpoint, VHDX), come facevano gli script.

Pagine presenti dalla fase 0:
| Percorso | Accesso | Contenuto |
|---|---|---|
| `/setup` | anonimo, solo senza utenti | creazione del primo amministratore con il codice di configurazione |
| `/account/login`, `/account/login-2fa`, `/account/login-recovery` | anonimo | accesso con password, codice TOTP o codice di recupero |
| `/account/manage` | utente | dati dell'account e cambio password |
| `/account/two-factor` | utente | attivazione 2FA (QR code), codici di recupero, disattivazione |
| `/admin/users`, `/admin/users/{id}` | Admin | elenco, creazione, ruolo, blocco/sblocco, reimpostazione password, azzeramento 2FA, eliminazione |
| `/admin/security` | Admin | 2FA obbligatoria |
| `/admin/audit` | Admin | registro attività con filtri (utente, azione, date) e paginazione |

Pagine aggiunte in fase 1:
| Percorso | Accesso | Contenuto |
|---|---|---|
| `/` | utente | Panoramica: endpoint online/offline/in attesa, avvisi aperti per gravità e ultimi 10, 8 volumi più pieni |
| `/endpoints` | utente | elenco con filtri (`cerca`, `gruppo`, `stato`); in cima gli agent in attesa con "Approva" (Admin); segnala MachineGuid duplicati, endpoint silenziati e agent con versione più vecchia della più recente in uso |
| `/endpoints/{id}` | utente | schede Riepilogo (endpoint, sistema, errori di raccolta, avvisi aperti; per gli Admin: approva, disattiva/riattiva, azzera identità, gruppo, silenzia fino a una data, elimina) e Volumi (`?scheda=volumi`: tabella, iSCSI, grafico dell'occupazione su 7/30/90/365 giorni) |
| `/alerts` | utente | avvisi aperti (con "Prendi in carico" per gli Admin) e risolti negli ultimi 30 giorni |
| `/admin/enrollment` | Admin | token di registrazione (creazione con validità, mostrato una sola volta; revoca), approvazione manuale, dati per la GPO |
| `/admin/groups` | Admin | gruppi: creazione, rinomina, eliminazione (gli endpoint restano senza gruppo) |
| `/admin/monitoring` | Admin | soglie degli avvisi e intervalli di raccolta globali |

Modifiche della fase 3:
| Percorso | Accesso | Contenuto |
|---|---|---|
| `/endpoints` | utente | colonna "Indirizzi IP" (IPv4 dallo snapshot `system`); `cerca` trova anche per IP |
| `/endpoints/{id}` | utente | Riepilogo con il pannello Rete (schede, indirizzi con prefisso, gateway, DNS, DHCP, MAC); l'IP visto dal server si chiama "IP di connessione". Nuova scheda Condivisioni (`?scheda=condivisioni`): nome (con "nascosta"), tipo, percorso locale, descrizione, percorsi `\\<IP>\<nome>` e `\\<nome host>\<nome>`. L'IP è il primo IPv4 della scheda con gateway predefinito (APIPA esclusi). Con un agent della fase 1 (`system` versione 1) i due pannelli indicano di aggiornare l'agent |

Il logout è un POST su `/account/logout` con token antiforgery. Le azioni degli Admin nelle pagine aperte anche ai Viewer (endpoint, avvisi) controllano il ruolo anche nel gestore del form, non solo nell'interfaccia.

## Gestione endpoint
- Gruppi (es. "Server", "Client", "Sede X"), assegnati in registrazione o a mano.
- Azioni: approva, rinomina etichetta, cambia gruppo, reset identità (prossimo heartbeat → `reenroll`), disattiva (rifiuta dati), elimina con i suoi dati (con conferma). In fase 1 manca solo "rinomina etichetta": l'endpoint si chiama come il nome host.
- "Silenzia" un endpoint: nessun avviso fino a una data (manutenzione).

## Utenti e autenticazione
- ASP.NET Core Identity con store su PostgreSQL. Accesso con nome utente (l'e-mail non è richiesta).
- Primo avvio: se non esistono utenti, il server scrive nel proprio log un **codice di configurazione** (12 caratteri, es. `ABCD-EFGH-JKLM`) e la pagina `/setup` crea l'amministratore solo con quel codice. Il codice cambia a ogni riavvio finché la configurazione non è completata; `/setup` resta disponibile solo finché non esiste alcun utente. Dopo il setup si viene portati alla configurazione della 2FA.
- Password minimo 12 caratteri; blocco dopo 5 tentativi falliti per 15 minuti (anche i codici 2FA errati contano come tentativi).
- Sessione: cookie di sessione (nessun "ricordami") valido 8 ore e rinnovato con l'attività. Se un amministratore blocca l'utente, gli reimposta la password, gli cambia ruolo o gli azzera la 2FA, le sessioni aperte decadono entro 5 minuti.
- 2FA TOTP (Microsoft Authenticator, Google Authenticator, ecc.) con QR code e 10 codici di recupero. Un Admin può renderla obbligatoria per tutti (`/admin/security`): chi non l'ha configurata viene portato alla configurazione e non può usare le altre pagine finché non l'ha attivata. Se è obbligatoria, l'utente non può disattivarla; se perde il telefono, un Admin la azzera.
- Ruoli: `Admin` (tutto), `Viewer` (sola lettura, nessun accesso a Impostazioni e pagine `/admin`). Ogni utente ha un solo ruolo.
- Regole di gestione utenti: dalle pagine di amministrazione nessuno può bloccare, eliminare o cambiare ruolo al proprio account, e deve sempre restare almeno un Admin attivo (non bloccato).
- Registro attività (`audit_log`): login riusciti e falliti, logout, setup, cambi di password e di 2FA, modifiche a impostazioni, utenti, agent. Codici delle azioni in [05-database](05-database.md).

## Configurazione del server
Variabili d'ambiente (file `deploy/.env`): stringa di connessione al database, IP del server, fuso orario di visualizzazione. Tutto il resto (SMTP, soglie, conservazione) è in tabella `settings` e si modifica dalla dashboard. La password SMTP è cifrata con ASP.NET Data Protection (chiavi persistite nel volume `/data/keys`, impostato con `Vedetta__DataProtectionKeysPath` in `docker-compose.yml`). Le stesse chiavi proteggono i cookie di accesso: se il volume va perso, gli utenti devono semplicemente rientrare.
