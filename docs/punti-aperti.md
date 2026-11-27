# Punti aperti

Da chiarire prima o durante le fasi indicate. Quando un punto è risolto, spostare la risposta nella documentazione pertinente ed eliminarlo da qui. I numeri non vengono riassegnati.

| # | Domanda | Serve per | Fase |
|---|---|---|---|
| 4 | Invio mail: quali modalità supportare e provare (SMTP con autenticazione su 587/STARTTLS e 465/SSL, relay interno senza autenticazione, provider che richiedono OAuth)? Rinviato: le notifiche mail si fanno dopo il resto della fase 1 | notifiche | 1 |
| 7 | Controller RAID hardware: quali supportare (es. Dell PERC, HPE Smart Array) e se usare gli strumenti del produttore, visto che Windows non vede i dischi fisici dietro al controller | salute dischi | 2 |
| 8 | Controllo dell'esito dei backup: quali strumenti supportare (es. Veeam, Windows Server Backup) | estensioni | dopo fase 5 |
| 9 | Certificato di firma codice per exe, DLL e script di installazione dell'agent | distribuzione | 5 |
| 13 | Le classi WMI `WT_Host`, `WT_LUNMapping`, `WT_Disk` usate dal collettore volumes vanno verificate su un server reale con il ruolo iSCSI Target Server | collettore volumes | 1 |

Risolti: 1 (numero di endpoint) → dimensionamento per alcune decine di endpoint, D-17; 3 (certificato e DNS) → D-13; 5 (.NET 4.7.2) → incluso da Windows Server 2019 e Windows 10 1803 in poi, sulle versioni precedenti va installato (02-agent); 10 (licenza WiX) → D-14, WiX non si usa; 12 (licenza del repository) → repository pubblico con licenza MIT, D-20.

Eliminati da D-18 (eventi, sessioni e syslog fuori perimetro): 2 (firewall e switch via syslog), 6 (accessi di rete tipo 3), 11 (privacy su accessi e sessioni).
