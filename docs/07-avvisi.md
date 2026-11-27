# 7. Avvisi e notifiche

## Funzionamento
- Ogni regola ha una chiave (`rule_key`), una gravità (`info`, `warning`, `critical`) e parametri modificabili in dashboard.
- Un avviso è identificato da regola + endpoint + soggetto (es. volume `D:`). Finché è aperto non se ne crea un altro uguale.
- Gli avvisi di **stato** (es. volume pieno) si chiudono da soli quando la condizione sparisce. Gli avvisi di **evento** (es. nuovo amministratore, permesso cambiato) restano aperti finché qualcuno non li prende in carico/chiude.
- Endpoint silenziati (manutenzione) non generano avvisi.

## Regole predefinite
| Chiave | Condizione | Gravità | Tipo |
|---|---|---|---|
| `agent.offline` | nessun heartbeat da 15 min | warning | stato |
| `agent.offline.long` | nessun heartbeat da 24 h | critical | stato |
| `agent.collectorError` | un collettore fallisce 3 volte di fila | warning | stato |
| `agent.outdated` | versione agent inferiore alla minima impostata | info | stato |
| `volume.warning` | occupazione ≥ 80% | warning | stato |
| `volume.critical` | occupazione ≥ 90% | critical | stato |
| `iscsi.disconnected` | target iSCSI noto non connesso | critical | stato |
| `update.stale` | nessun aggiornamento installato da 45 giorni | warning | stato |
| `update.pendingSecurity` | aggiornamenti di sicurezza/critici in attesa da più di 14 giorni | warning | stato |
| `update.rebootPending` | riavvio in attesa da più di 7 giorni | warning | stato |
| `disk.unhealthy` | disco fisico con HealthStatus diverso da Healthy | critical | stato |
| `admins.changed` | membri del gruppo Administrators cambiati | warning | evento |
| `shares.changed` | condivisione aggiunta/rimossa o permessi cambiati | info | evento |
| `hyperv.vmCritical` | VM in stato critico o heartbeat perso con VM accesa | critical | stato |
| `hyperv.vmOff` | VM spenta (disattivata per default, come `AllarmeVMSpente`) | warning | stato |
| `hyperv.checkpointOld` | checkpoint più vecchio di 7 giorni | warning | stato |
| `hyperv.vhdxMissing` | VHDX collegato a una VM non trovato | critical | stato |

`admins.changed` e `shares.changed` nascono dal diff degli snapshot, quindi arrivano entro l'intervallo del collettore. Le regole basate su eventi di Windows e syslog (`disk.errors`, `system.crash`, `logon.*`, `syslog.*`) sono state tolte da D-18.

Le soglie dei volumi sono sovrascrivibili per singolo volume (es. un volume di backup sempre al 95%). Esclusioni per VM come `VMEscluse` negli script.

## Fase 1: regole attive e dettagli
Regole attive: `agent.offline`, `agent.offline.long`, `volume.warning`, `volume.critical`, `iscsi.disconnected`. Codice in `src/Vedetta.Server/Alerts/` (il calcolo delle condizioni, `AlertEvaluator`, è coperto da test).
- Soglie in **Amministrazione → Soglie e raccolta** (impostazione `alerts.thresholds`): percentuali dei volumi, minuti e ore per gli agent offline. Le soglie per singolo volume non ci sono ancora.
- `agent.offline` e `agent.offline.long` sono valutati ogni 60 s da `AlertEngine` (il primo controllo un minuto dopo l'avvio del server); per un agent mai sentito si conta dalla registrazione. Per lo stesso agent è aperto al massimo uno dei due.
- `volume.warning` / `volume.critical` e `iscsi.disconnected` sono valutati all'arrivo di ogni snapshot `volumes`. Per ogni volume è aperto al massimo uno dei due avvisi di volume; il soggetto è la chiave stabile del volume, il titolo riporta percentuale e spazio libero aggiornati.
- Target iSCSI "noto": destinazione preferita (sessione persistente), oppure connesso nello snapshot precedente, oppure con l'avviso già aperto. Se il servizio iSCSI Initiator è fermo, i target noti valgono come non connessi. Un target rimosso dalla configurazione dell'initiator (non più elencato) chiude l'avviso.
- Endpoint silenziato: gli avvisi già aperti restano e si chiudono da soli, ma non se ne aprono di nuovi. Endpoint disattivati o in attesa di approvazione: i loro avvisi vengono chiusi.
- Pagina **Avvisi**: aperti (con "Prendi in carico" per gli Admin) e risolti negli ultimi 30 giorni. La Panoramica mostra i conteggi e gli ultimi avvisi.
- Notifiche mail: non ancora attive (punto aperto 4, SMTP rinviato). La colonna `last_notified_at` è già presente.

## Notifiche mail
- SMTP con MailKit: porta 587 (STARTTLS), 465 (SSL), 25 senza autenticazione (relay interno).
- Destinatari diversi per gravità (es. critical a più persone).
- Mail immediata all'apertura per `warning` e `critical`; mail di risoluzione; `info` solo nel riepilogo.
- Riepilogo giornaliero (orario impostabile, es. 07:30): avvisi aperti, nuovi, risolti, endpoint offline, modifiche del giorno. Sostituisce i report settimanali degli script.
- Raggruppamento: avvisi aperti entro 2 minuti per lo stesso endpoint finiscono in una sola mail.
- Ripetizione dei critical ancora aperti ogni 24 h (impostabile, 0 = mai).
- Oggetto, mantenendo lo stile degli script:
  - `ATTENZIONE SPAZIO IN ESAURIMENTO - FS01` per `volume.critical`
  - `[CRITICO] FS01 - <titolo>`, `[AVVISO] FS01 - <titolo>`, `[RISOLTO] FS01 - <titolo>`
  - `Vedetta - riepilogo del 26/10/2026 (3 critici, 5 avvisi)`
- Pulsante "Mail di prova" nelle impostazioni.
