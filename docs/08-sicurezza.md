# 8. Sicurezza

## Canale agent → server
- HTTPS obbligatorio, TLS ≥ 1.2. Il server si raggiunge per indirizzo IP con il certificato generato dalla CA interna di Caddy (D-13):
  - gli agent riconoscono il server tramite **pinning**: `CertThumbprint` contiene l'impronta SHA-256 della CA radice di Caddy e l'agent accetta solo una catena che termina con quella radice e un certificato valido per l'indirizzo;
  - senza `CertThumbprint` l'agent usa la normale validazione di Windows (utile se in futuro si passa a una CA aziendale o a un nome DNS con certificato attendibile);
  - la chiave privata della CA di Caddy sta nel volume dati di Caddy, protetto come il resto della VM.
- Chiave API per agent: 32 byte casuali, mostrata solo all'agent in registrazione, salvata sul server come SHA-256. Sull'endpoint è salvata in `state.json` cifrata con DPAPI (ambito macchina) in una cartella accessibile solo a SYSTEM e Administrators.
- Token di registrazione: più token possibili, con scadenza e revoca; salvati come hash. Il token **non è un vero segreto**: le Preferenze registro della GPO stanno in SYSVOL, leggibile da ogni utente del dominio. Per questo l'approvazione manuale dei nuovi agent è attiva in modo predefinito (D-20), un agent già attivo che si registra di nuovo torna in attesa, e con l'approvazione manuale gli agent non creano gruppi.
- API agent: corpo al massimo 4 MB dopo la decompressione, chiave API verificata prima di leggere il corpo, limiti di frequenza per IP su tutte le chiamate (dettagli in [04-api](04-api.md)).
- Limiti di frequenza sul login.

## Agent
- Nessuna esecuzione di comandi, script o binari ricevuti dal server. La configurazione remota contiene solo intervalli, flag e filtri, validati con limiti (es. intervallo minimo 60 s).
- Script PowerShell incorporati come risorse dell'assembly, mai letti da disco.
- Installazione con script di avvio GPO (D-14): la condivisione con script e pacchetto è leggibile da `Domain Computers` e scrivibile solo dagli amministratori di dominio.
- Cartella dati `C:\ProgramData\Vedetta` (D-20): in ProgramData un utente qualsiasi può creare cartelle, quindi potrebbe preparare la cartella prima dell'installazione (diventandone proprietario) o metterci delle junction, e far scrivere o cancellare file al servizio SYSTEM dove vuole lui, o leggere `state.json`.
  - Lo script di installazione, prima di scrivere qualsiasi cosa (anche il proprio log), controlla la cartella: se è una junction, ne contiene o ha un proprietario diverso da SYSTEM/Administrators la sposta in `Vedetta.non-attendibile-<data>` e ne crea una nuova; poi imposta proprietario Administrators e accesso solo a SYSTEM e Administrators. Se `icacls` fallisce l'installazione si ferma.
  - L'agent all'avvio rifà gli stessi controlli: se la cartella non è sicura non parte, scrive il motivo nel registro eventi (Applicazione) e il servizio si ferma con errore (le azioni di ripristino lo riavviano tre volte).
  - `-Uninstall -RemoveData` cancella la cartella con `rmdir`, che non entra nelle junction.
- In fase 5 exe, DLL e script di installazione firmati con certificato di firma codice (CA interna accettabile se la radice è distribuita via GPO).
- Non legge contenuti dei file, solo metadati.

## Dashboard
- Cookie di accesso, della 2FA e antiforgery `Secure`, `HttpOnly`, `SameSite=Strict`; protezione antiforgery su tutti i form, logout compreso. Il server riceve lo schema `https` da Caddy (`ASPNETCORE_FORWARDEDHEADERS_ENABLED`): senza, i cookie `Secure` non funzionerebbero.
- Password ≥ 12 caratteri, lockout, 2FA TOTP (vedi [03-server](03-server.md)). Sessione di 8 ore senza "ricordami".
- Pagina `/setup` disponibile solo senza utenti e protetta da un codice monouso scritto nel log del server: chi raggiunge la VM dalla LAN non può creare l'amministratore al posto nostro.
- Limite di frequenza: 10 invii al minuto per indirizzo IP sulle pagine di login, 2FA, codice di recupero e setup (risposta 429).
- Ritorno dopo il login solo verso pagine dello stesso server (niente open redirect).
- Ogni pagina richiede l'accesso, quelle sotto `/admin` il ruolo `Admin`. Anonimi solo: pagine di accesso, `/setup`, `/error`, `/health` e i file statici.
- Registro attività di tutte le azioni amministrative e degli accessi.
- Intestazioni di sicurezza impostate in Caddy: `Content-Security-Policy` (solo risorse del server; `style-src 'unsafe-inline'` per l'interfaccia di riconnessione di Blazor, `img-src data:` per il QR code della 2FA), `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`. HSTS non è impostato: i browser lo ignorano quando il sito è un indirizzo IP (D-13).
- Chiavi di Data Protection in `/data/keys` (volume `server_data`), non cifrate a riposo: sono protette come il resto della macchina del server (backup compresi, D-15).
- La dashboard deve essere raggiungibile solo dalla LAN/VPN, non esposta su Internet.

## Server Linux
- Porte aperte: 443 (dashboard + agent), 80 (solo redirect, facoltativa). SSH solo dalla rete di amministrazione. Nessuna porta syslog (D-18).
- Database non esposto fuori dalla rete Docker.
- Segreti in `deploy/.env` con permessi 600.
- Aggiornamenti automatici di sicurezza del sistema operativo (unattended-upgrades).

## Privacy
Vedetta non raccoglie accessi degli utenti, sessioni, file aperti né log di rete (D-18): non registra l'attività dei dipendenti. I soli dati personali sono i nomi degli account che compaiono nei permessi delle condivisioni, tra gli amministratori locali e nel registro attività della dashboard, trattati per la sicurezza dei sistemi. Gli indirizzi IP raccolti sono quelli delle macchine, non delle persone.
