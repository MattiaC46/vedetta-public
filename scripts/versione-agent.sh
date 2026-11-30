#!/usr/bin/env bash
# Stampa la versione del pacchetto dell'agent: <Version di Directory.Build.props>+<commit>[-modificato].
# La usano pacchetto-agent.sh e installa-server.sh (zip scaricabile dalla dashboard): stesso commit,
# stessa versione, così Install-VedettaAgent.ps1 non reinstalla se si mescolano le due fonti.
set -euo pipefail
cd "$(dirname "$0")/.."

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)"
COMMIT="$(git rev-parse --short HEAD 2>/dev/null || date +%Y%m%d%H%M)"
SUFFIX=""
# deploy/.env è ignorato da git: non conta come modifica.
if [ -n "$(git status --porcelain 2>/dev/null)" ]; then SUFFIX="-modificato"; fi
echo "${VERSION}+${COMMIT}${SUFFIX}"
