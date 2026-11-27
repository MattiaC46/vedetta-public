# Vedetta.Contracts (netstandard2.0)
Classi condivise tra agent e server: richieste e risposte API (`Api/`), configurazione remota (`Config/`), una classe per ogni tipo di snapshot in `Snapshots/`. Nessuna logica e nessun pacchetto NuGet: la serializzazione (System.Text.Json, camelCase) la fanno agent e server. Vedi docs/04-api.md.
