# 11. Ambiente di sviluppo e flusso di lavoro

Per installare Vedetta e basta, vedi la [guida di installazione](installazione.md). Questa pagina è per chi modifica il codice. Regole del progetto: [CONTRIBUTING](../CONTRIBUTING.md).

## Macchine
| Macchina | Ruolo |
|---|---|
| **Linux con Docker** (anche la VM del server) | repository, build e test in container, immagine del server, pacchetto dell'agent |
| **GitHub** | repository pubblico (D-20); Actions esegue build e test su ubuntu-latest (`.github/workflows/ci.yml`) |
| **PC/VM Windows di test** | installazione e prova reale dell'agent (meglio se nel dominio) |

Non serve installare l'SDK .NET: build, test, migrazioni e pacchetto dell'agent girano nel container ufficiale `mcr.microsoft.com/dotnet/sdk:10.0`. Tutto compila su Linux, agent net472 compreso (con i reference assemblies); l'agent si esegue solo su Windows.

## 1. Preparare la macchina
Docker Engine e Compose come nel passo 1 della [guida di installazione](installazione.md), più `git`. L'utente deve essere nel gruppo `docker`.
```bash
git clone https://github.com/MattiaC46/vedetta-public.git ~/vedetta
cd ~/vedetta
```

## 2. Ciclo di lavoro
1. Modificare il codice.
2. Se cambia il modello del database, generare la migrazione (va inclusa nel commit):
   ```bash
   scripts/migrazione.sh NomeDellaMigrazione
   ```
3. Compilare ed eseguire i test:
   ```bash
   scripts/verifica.sh
   ```
   Deve terminare con "Verifica completata" senza warning nuovi.
4. Commit e push; la CI su GitHub ripete gli stessi comandi e costruisce l'immagine del server (`gh run watch` o `gh run list --limit 5`; se è rossa, `gh run view --log-failed`).
5. Se la modifica riguarda il server: `scripts/installa-server.sh` (ricostruisce e riavvia; le migrazioni si applicano all'avvio).

Per annullare modifiche non ancora committate: `git reset --hard && git clean -fd` (attenzione: cancella tutto ciò che non è committato).

## 3. Pacchetto dell'agent
Non c'è un MSI (D-14). Il pacchetto si compila nel container SDK:
```bash
scripts/pacchetto-agent.sh                 # oppure scripts/pacchetto-agent.sh /percorso/uscita
```
Risultato: `~/vedetta-agent/` con `Install-VedettaAgent.ps1` e `Agent\`, più `~/vedetta-agent-<versione>-<commit>.zip`. La versione scritta in `Agent\version.txt` contiene il commit (e `-modificato` se ci sono modifiche non committate): conviene produrre il pacchetto dopo il commit.

Per la prova:
1. copiare lo zip sul PC Windows di test (`scp utente@IP:vedetta-agent-*.zip .` oppure tramite una condivisione) e scompattarlo;
2. eseguire lo script a mano come amministratore con `-ServerUrl https://<IP>`, `-EnrollmentToken` e `-CertThumbprint` (vedi [10-deploy-agent-gpo](10-deploy-agent-gpo.md));
3. controllare `C:\ProgramData\Vedetta\Logs\` e la pagina **Endpoint** della dashboard.

## 4. Attenzione se si sviluppa sulla macchina del server in uso
Su una macchina di sola prova è tutto libero. Se invece lo stesso server raccoglie dati reali:
- prima di aggiornare il server con una versione nuova fare un backup o uno snapshot della VM (D-15);
- per tornare indietro: ripristinare lo snapshot, oppure `git checkout <commit-precedente>` e di nuovo `scripts/installa-server.sh` (le migrazioni del database già applicate non si annullano da sole: per questo serve lo snapshot).
