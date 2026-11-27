# Sicurezza

## Segnalare una vulnerabilità
**Non aprire una issue pubblica.** Usa la segnalazione privata di GitHub: scheda **Security → Report a vulnerability** di questo repository. La segnalazione resta visibile solo ai manutentori.

Indica, se puoi:
- componente (server, agent, script di installazione, configurazione Docker/Caddy) e versione o commit;
- come riprodurre il problema e cosa permette di fare;
- un'eventuale proposta di correzione.

Vedetta è un progetto mantenuto nel tempo libero: la risposta può richiedere qualche giorno. Le correzioni vengono pubblicate nel repository e annunciate in un advisory di GitHub.

*English: please do not open public issues for security problems; use GitHub's private vulnerability reporting (Security → Report a vulnerability).*

## Versioni supportate
Solo l'ultima versione del ramo `main`.

## Modello di sicurezza
In breve, cosa Vedetta garantisce e cosa no (dettagli in [docs/08-sicurezza.md](docs/08-sicurezza.md)):
- L'agent **legge e invia** metadati: non esegue comandi ricevuti dal server e non scarica eseguibili. Qualsiasi modo per far eseguire codice all'agent tramite il server è una vulnerabilità.
- Il canale agent → server è HTTPS con pinning della CA interna di Caddy (`CertThumbprint`).
- Le chiavi API degli agent sono salvate sul server solo come hash; sull'endpoint sono cifrate con DPAPI in una cartella accessibile solo a SYSTEM e Administrators.
- La dashboard richiede autenticazione su ogni pagina (2FA TOTP disponibile, obbligatoria a scelta), le azioni di amministrazione il ruolo `Admin`.
- **Fuori dal modello:**
  - Vedetta è pensata per una LAN o una VPN: la dashboard non va esposta su Internet.
  - Il token di registrazione distribuito via GPO è leggibile dagli utenti del dominio: per questo l'approvazione manuale dei nuovi agent è attiva in modo predefinito.
  - Chi può scrivere nella condivisione da cui la GPO installa l'agent può eseguire codice come SYSTEM sugli endpoint: la condivisione deve essere scrivibile solo dagli amministratori di dominio.
