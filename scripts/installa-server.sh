#!/usr/bin/env bash
# Installa o aggiorna il server Vedetta (PostgreSQL + server + Caddy) con Docker Compose.
# Uso: scripts/installa-server.sh [--ip <indirizzo>]
#  - prima volta: crea deploy/.env (IP della macchina, password casuale), costruisce e avvia;
#  - volte successive: ricostruisce e riavvia con il .env esistente (aggiornamento).
# Alla fine stampa l'indirizzo, l'impronta per CertThumbprint e, se serve, il codice di setup.
set -euo pipefail
cd "$(dirname "$0")/../deploy"

IP=""
while [ $# -gt 0 ]; do
  case "$1" in
    --ip) IP="${2:-}"; shift 2 ;;
    -h|--help) sed -n '2,6p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "Parametro sconosciuto: $1 (usa --help)"; exit 2 ;;
  esac
done

err() { echo "ERRORE: $*" >&2; exit 1; }
warn() { echo "ATTENZIONE: $*" >&2; }

# --- Prerequisiti ---------------------------------------------------------
command -v docker >/dev/null 2>&1 || err "Docker non è installato (vedi docs/installazione.md, passo 1)."
docker compose version >/dev/null 2>&1 || err "Manca il plugin Docker Compose (pacchetto docker-compose-plugin)."
docker info >/dev/null 2>&1 || err "L'utente $(id -un) non può usare Docker: aggiungerlo al gruppo docker (sudo usermod -aG docker $(id -un)), poi uscire e rientrare."
command -v openssl >/dev/null 2>&1 || err "Manca openssl (sudo apt install openssl)."

mem_kb=$(awk '/^(MemTotal|SwapTotal):/{s+=$2} END{print s+0}' /proc/meminfo)
if [ "$mem_kb" -lt $((3500 * 1024)) ]; then
  warn "RAM + swap inferiori a 3,5 GB: la compilazione dell'immagine potrebbe interrompersi. Aggiungere swap (docs/installazione.md)."
fi
free_kb=$(df -Pk . | awk 'NR==2{print $4}')
if [ "$free_kb" -lt $((5 * 1024 * 1024)) ]; then
  warn "Meno di 5 GB liberi sul disco: immagini e build occupano circa 3 GB, più il database."
fi

# --- File .env ------------------------------------------------------------
if [ -e .env ] && [ ! -r .env ]; then
  err "deploy/.env esiste ma $(id -un) non lo può leggere (proprietario: $(stat -c %U .env)). Correggere con: sudo chown $(id -un): deploy/.env"
fi

if [ ! -e .env ]; then
  if docker volume inspect vedetta_db_data >/dev/null 2>&1; then
    err "Esiste già il volume del database (vedetta_db_data) ma non deploy/.env: una password nuova non funzionerebbe con il database esistente.
  Se il database non contiene dati da conservare: docker compose -f deploy/docker-compose.yml down -v  e rilanciare.
  Altrimenti ricreare deploy/.env con la password originale."
  fi
  if [ -z "$IP" ]; then
    IP=$(ip -4 route get 1.1.1.1 2>/dev/null | awk '{for(i=1;i<NF;i++) if($i=="src"){print $(i+1); exit}}' || true)
    [ -n "$IP" ] || err "Impossibile rilevare l'IP della macchina: indicarlo con --ip <indirizzo>."
    echo "IP rilevato: $IP (se non è quello giusto: rm deploy/.env e rilanciare con --ip <indirizzo>)"
  fi
  [[ "$IP" =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]] || err "Indirizzo IPv4 non valido: $IP"
  # Solo lettere e cifre: la password finisce nella stringa di connessione.
  PW=$(openssl rand -base64 64 | tr -dc 'A-Za-z0-9' | head -c 40)
  (
    umask 077
    sed -e "s/^VEDETTA_SERVER_IP=.*/VEDETTA_SERVER_IP=$IP/" \
        -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$PW/" .env.example > .env
  )
  unset PW
  echo "Creato deploy/.env (permessi 600). Conservarne una copia sicura: contiene la password del database."
else
  [ -z "$IP" ] || warn "--ip ignorato: deploy/.env esiste già (modificare VEDETTA_SERVER_IP a mano)."
  chmod 600 .env
  grep -q '^POSTGRES_PASSWORD=cambiami' .env && err "deploy/.env contiene ancora la password di esempio: cambiarla prima di avviare."
  grep -q '^VEDETTA_SERVER_IP=192\.168\.1\.50$' .env && warn "VEDETTA_SERVER_IP è ancora l'indirizzo di esempio 192.168.1.50."
fi

IP=$(sed -n 's/^VEDETTA_SERVER_IP=//p' .env | tr -d '[:space:]')
[ -n "$IP" ] || err "VEDETTA_SERVER_IP mancante in deploy/.env"

# --- Avvio ----------------------------------------------------------------
echo "Costruzione e avvio dei container (la prima volta servono alcuni minuti)..."
# Versione del pacchetto agent scaricabile dalla dashboard: la stessa di scripts/pacchetto-agent.sh.
VEDETTA_AGENT_VERSION="$(../scripts/versione-agent.sh)"
export VEDETTA_AGENT_VERSION
docker compose up -d --build

echo -n "Attesa del server"
ok=""
for _ in $(seq 1 60); do
  if curl -sk --max-time 3 "https://$IP/health" 2>/dev/null | grep -q '"ok"'; then ok=1; break; fi
  echo -n "."; sleep 2
done
echo
if [ -z "$ok" ]; then
  docker compose ps
  err "Il server non risponde su https://$IP/health. Controllare: docker compose -f deploy/docker-compose.yml logs server caddy"
fi

thumb=$(docker compose exec -T caddy cat /data/caddy/pki/authorities/local/root.crt \
  | openssl x509 -noout -fingerprint -sha256 | cut -d= -f2 | tr -d ':')

echo
echo "Vedetta è in esecuzione: https://$IP"
echo "CertThumbprint per gli agent: $thumb"
code=$(docker compose logs --no-log-prefix server 2>/dev/null \
  | grep -o 'codice di configurazione [A-Z0-9-]*' | tail -1 | awk '{print $NF}')
# /setup risponde 200 solo finché non esiste alcun utente; dopo reindirizza al login.
if [ -n "$code" ] && [ "$(curl -sk -o /dev/null -w '%{http_code}' "https://$IP/setup")" = "200" ]; then
  echo "Primo accesso: aprire https://$IP/setup con il codice $code"
fi
