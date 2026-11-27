# Punti aperti

Da chiarire prima o durante le fasi indicate. Quando un punto è risolto, spostare la risposta nella documentazione pertinente ed eliminarlo da qui. I numeri non vengono riassegnati.

| # | Domanda | Serve per | Fase |
|---|---|---|---|
| 4 | Provider SMTP: resta Microsoft 365 (SMTP AUTH possibile?) oppure relay/Aruba? Rinviato: le notifiche mail si fanno dopo il resto della fase 1 | notifiche | 1 |
| 7 | Server con controller RAID hardware: quali produttori (Dell PERC, HPE Smart Array…)? Eventuale controllo via strumenti del produttore | salute dischi | 2 |
| 8 | Strumento di backup in uso (Veeam, Windows Server Backup…) per un eventuale controllo futuro | estensioni | dopo fase 5 |
| 9 | Certificato di firma codice per exe, DLL e script di installazione dell'agent | distribuzione | 5 |
| 13 | C'è un server con il ruolo iSCSI Target Server? Le classi WMI `WT_Host`, `WT_LUNMapping`, `WT_Disk` usate dal collettore volumes vanno verificate su un server reale | collettore volumes | 1 |

Risolti: 1 (numero di endpoint) → al massimo 20 endpoint esclusi gli apparati di rete, D-17; 3 (certificato e DNS) → D-13; 5 (.NET 4.7.2) → i server sono Windows Server 2019 e 2022, che lo includono già (02-agent); 10 (licenza WiX) → D-14, WiX non si usa; 12 (licenza del repository) → repository pubblico con licenza MIT, D-20.

Eliminati da D-18 (eventi, sessioni e syslog fuori perimetro): 2 (firewall e switch via syslog), 6 (accessi di rete tipo 3), 11 (privacy su accessi e sessioni).
