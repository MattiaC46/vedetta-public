# 2. Agent Windows

## Installazione e percorsi
| Elemento | Valore |
|---|---|
| Nome servizio | `VedettaAgent` ("Vedetta Agent"), avvio automatico (ritardato), account LocalSystem |
| Programma | `C:\Program Files\Vedetta\Agent\` (con `version.txt` del pacchetto) |
| Dati | `C:\ProgramData\Vedetta\` (ACL: solo SYSTEM e Administrators) |
| Log | `C:\ProgramData\Vedetta\Logs\agent-AAAAMMGG.log`, rotazione giornaliera, 14 giorni; `setup.log` dello script di installazione |
| Coda offline | `C:\ProgramData\Vedetta\Queue\` |
| Stato | `C:\ProgramData\Vedetta\state.json` (agentId, chiave API cifrata, ultima configurazione ricevuta) |
| Radice del server | `C:\ProgramData\Vedetta\server-root.cer` (CA radice di Caddy verificata con `CertThumbprint`, D-16) |
| Ripristino servizio | riavvio automatico dopo 1 min ai primi tre errori |

Sistemi supportati: Windows 10/11, Windows Server 2016 (con .NET 4.7.2), 2019, 2022, 2025. Solo x64. Nell'ambiente attuale i server sono Windows Server 2019 e 2022, che includono già .NET 4.7.2.

Prova da riga di comando (PowerShell come amministratore, servizio fermo): `& 'C:\Program Files\Vedetta\Agent\Vedetta.Agent.exe' --console` (Ctrl+C per uscire); `--version` stampa la versione.

## Configurazione locale (registro)
Ordine di precedenza, valore per valore: prima la chiave di policy (GPO), poi quella scritta da `Install-VedettaAgent.ps1` per le installazioni manuali.

1. `HKLM\SOFTWARE\Policies\Vedetta\Agent`
2. `HKLM\SOFTWARE\Vedetta\Agent`

| Valore | Tipo | Descrizione |
|---|---|---|
| `ServerUrl` | REG_SZ | es. `https://192.168.1.50` (solo https) |
| `EnrollmentToken` | REG_SZ | token di registrazione generato in dashboard |
| `CertThumbprint` | REG_SZ | facoltativo: impronta SHA-256 della CA radice di Caddy (pinning, D-13 e D-16); spazi, due punti e trattini sono ignorati |
| `Group` | REG_SZ | facoltativo: gruppo proposto in registrazione (es. "Server", "Client Sede Torino"); se non esiste il server lo crea |
| `LogLevel` | REG_SZ | `Information` (predefinito) o `Debug` |

Parametri corrispondenti dello script: `-ServerUrl`, `-EnrollmentToken`, `-CertThumbprint`, `-Group`. L'agent rilegge il registro ogni 5 minuti: se cambiano `ServerUrl` o `CertThumbprint` riapre la connessione (con un `ServerUrl` diverso si registra di nuovo).

Tutti gli altri parametri (intervalli e parametri dei collettori) arrivano dal server con `GET /config`, validati con limiti (intervallo minimo 60 s, massimo 7 giorni).

## Identità della macchina
- `agentId`: assegnato dal server alla registrazione, salvato in `state.json` insieme alla chiave API cifrata con DPAPI (ambito macchina).
- In registrazione l'agent invia anche `MachineGuid` (`HKLM\SOFTWARE\Microsoft\Cryptography`), nome host, dominio, SID della macchina (quello dell'Administrator locale senza il RID, se leggibile). Il server riconosce la stessa macchina da MachineGuid + nome (reinstallazione: stessa riga e stesso storico) e segnala in dashboard i MachineGuid duplicati (VM clonate senza sysprep).
- Se il server risponde `401` con codice `reenroll` (agent resettato o eliminato dall'amministratore), l'agent cancella l'identità e si registra di nuovo con il token. Con `401` senza codice, riprova ogni ora e lo scrive nel log.
- Finché l'agent non è approvato (approvazione manuale) o se è disattivato, invia solo l'heartbeat; quando l'heartbeat risponde `approved: true` avvia subito tutti i collettori.

## Comunicazione
- Solo HTTPS, TLS 1.2 o superiore (impostato esplicitamente su net472).
- Con `CertThumbprint`: pinning sulla CA radice di Caddy (D-16). Senza: normale validazione di Windows.
- Corpo JSON compresso gzip.
- Timeout 30 s; tentativi con attesa crescente (5 s, 30 s, 2 min, 10 min).
- Proxy di sistema rispettato.
- Coda offline: ogni invio fallito diventa un file JSON nella cartella `Queue`, reinviato (20 elementi ogni 5 s) quando l'heartbeat torna a rispondere. Limite 200 MB totali: oltre si scartano prima gli snapshot vecchi di un tipo che ne ha di più recenti (vale solo l'ultimo), poi gli elementi più vecchi, scrivendolo nel log.

## Collettori
Ogni collettore: nome, intervallo (dal server), timeout, flag "abilitato", e un controllo `IsApplicable()` (es. Hyper-V solo se il ruolo è installato). Un collettore che va in errore non blocca gli altri: l'errore viene inviato al server nello snapshot (`errors[]`) e mostrato in dashboard. Se la raccolta fallisce del tutto (o supera il timeout, predefinito 5 min) lo snapshot arriva senza dati e il server conserva i dati precedenti.

Logica di riferimento: gli script PowerShell originali, nell'archivio privato del progetto (D-20).

### `system` – inventario (avvio + 24 h, e al cambio di LastBootUpTime)
Implementato in fase 1. Dato che l'agent riparte a ogni avvio del sistema, il cambio di LastBootUpTime coincide con la raccolta all'avvio.
- `Win32_ComputerSystem`: produttore, modello, dominio, ruolo nel dominio (DomainRole), RAM totale
- `Win32_BIOS`: numero di serie
- `Win32_OperatingSystem`: nome, versione, build, data installazione, LastBootUpTime
- `UBR` da `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion` (build completa es. 20348.2849)
- `Win32_Processor`: modello, socket, core, thread
- Ruoli rilevati: domain controller (DomainRole ≥ 4), Hyper-V (servizio `vmms`), file server (condivisioni non amministrative presenti), iSCSI Target (servizio `WinTarget`)
- Versione agent

Dalla fase 3 (`schemaVersion` 2, D-18; implementato) anche:
- **schede di rete**: da `Win32_NetworkAdapterConfiguration` con `IPEnabled = true`, unite a `Win32_NetworkAdapter` (stesso `Index`) per il nome della connessione (`NetConnectionID`). Per ogni scheda: nome, descrizione, MAC, indirizzi IPv4 e IPv6 con lunghezza del prefisso, gateway predefiniti, server DNS, DHCP attivo sì/no. Esclusi loopback e indirizzi IPv6 link-local (`fe80::/10`); gli indirizzi APIPA (`169.254.0.0/16`) restano, perché indicano un DHCP che non risponde;
- **condivisioni**: da `Win32_Share`, nome, percorso locale, descrizione e tipo (disco, stampante). Escluse quelle amministrative (`Type` con il bit `0x80000000`: `C$`, `D$`, `ADMIN$`, `IPC$`…), `print$` e i tipi dispositivo e IPC. Le condivisioni nascoste create dagli utenti (nome che termina con `$`, es. `Contabilita$`) restano, segnate come nascoste. È solo l'elenco: i permessi li raccoglie il collettore `shares` (fase 2).

Il mapping (prefissi, filtri sugli indirizzi, tipi di condivisione) è in `Vedetta.Agent.Core` (`NetworkBuilder`, `ShareListBuilder`), coperto da test. Un errore in una delle due letture finisce in `errors[]` e non blocca il resto dell'inventario. Il server accetta sia la versione 1 sia la 2.

### `volumes` – volumi e iSCSI (15 min)
Implementato in fase 1. Porting di `Get-DatiVolumi` e `Get-DatiIscsi` in `Comune.ps1` con WMI:
- volumi da `Win32_Volume` (DriveType 3, esclusi quelli senza lettera né punto di montaggio e quelli a capacità zero): nome, etichetta, file system, totale, libero, chiave stabile (DeviceID); disco fisico, tipo di bus e salute da `MSFT_Disk`/`MSFT_Partition` (`root\Microsoft\Windows\Storage`) tramite i percorsi di accesso; i Cluster Shared Volumes compaiono con file system CSVFS;
- iSCSI Initiator (solo se il servizio MSiSCSI è avviato): sessioni (`MSFT_iSCSISession`) con portale, stato, preferito e dischi associati, target rilevati collegati e non collegati (`MSFT_iSCSITarget`), dischi con bus iSCSI con stato offline/sola lettura e volumi;
- iSCSI Target Server (solo con il servizio `WinTarget`): target esportati, LUN e dischi virtuali da `WT_Host`, `WT_LUNMapping`, `WT_Disk` (`root\wmi`), da verificare su un server reale (punto aperto 13).
Il mapping volumi/dischi è in `Vedetta.Agent.Core` (`VolumeBuilder`), coperto da test.

### `shares` – condivisioni e permessi (24 h)
Porting di `Report-Condivisioni.ps1`: per ogni condivisione non amministrativa permessi di condivisione e NTFS (identità, consenti/nega, diritti, ambito, ereditato), proprietario, ereditarietà disattivata, sottocartelle con permessi espliciti fino a `depth` livelli e massimo `maxFolders` cartelle. Esclusioni configurabili. Thread a priorità bassa. Le identità vengono inviate con SID e nome risolto. L'elenco delle condivisioni senza permessi arriva già dal collettore `system` (fase 3): i permessi si aggiungono nella stessa scheda Condivisioni della dashboard.

### `localAdmins` – gruppo Administrators (1 h)
Membri del gruppo con SID `S-1-5-32-544` (nome, SID, tipo: utente/gruppo, locale/dominio). Sui domain controller è il gruppo builtin del dominio. Il server calcola le differenze: una modifica si vede al più entro l'intervallo del collettore (gli eventi 4732/4733 non si leggono, D-18).

### `windowsUpdate` (6 h, timeout 10 min)
- Ricerca con l'API Windows Update Agent (COM `Microsoft.Update.Session`), criterio `IsInstalled=0 and IsHidden=0`, sorgente configurata sulla macchina (WSUS se presente). Per ogni aggiornamento: KB, titolo, classificazione, gravità MSRC, data rilascio.
- Data dell'ultimo aggiornamento installato (cronologia WUA).
- Riavvio in attesa: chiavi `Component Based Servicing\RebootPending`, `WindowsUpdate\Auto Update\RebootRequired`, `PendingFileRenameOperations`.
- Se la ricerca fallisce o va in timeout si invia comunque riavvio pendente e ultima installazione, con l'errore.

### `diskHealth` – dischi fisici (1 h)
`MSFT_PhysicalDisk` (nome, seriale, tipo SSD/HDD, bus, dimensione, HealthStatus, OperationalStatus) e `MSFT_StorageReliabilityCounter` (temperatura, usura, errori di lettura non corretti, ore di accensione) quando disponibili. Nota: dietro controller RAID hardware Windows vede solo il disco logico; il controllo dei dischi fisici richiede gli strumenti del produttore (fuori ambito, vedi punti aperti).

### `hyperv` (15 min, solo con ruolo Hyper-V)
Esegue lo script incorporato derivato da `Report-HyperV.ps1` (vedi D-04), adattato per restituire solo dati (niente HTML, niente mail), serializzati in JSON. Include VM, stato, heartbeat, uptime, CPU/RAM, schede di rete, replica, checkpoint, ISO, VHDX (tipo, dimensioni, catena, volume), VHDX orfani, host, switch virtuali, nodi cluster.

## Consumo risorse
Obiettivo: CPU media < 1%, RAM < 80 MB. La scansione delle condivisioni e la ricerca Windows Update girano una alla volta, a priorità bassa, mai in contemporanea.
