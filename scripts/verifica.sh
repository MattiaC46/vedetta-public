#!/usr/bin/env bash
# Compila ed esegue i test dentro il container ufficiale .NET 10 SDK:
# sul server non serve installare l'SDK. GitHub Actions fa lo stesso (.github/workflows/ci.yml).
# Uso: scripts/verifica.sh   (l'output va incollato nella chat se ci sono errori)
set -euo pipefail
cd "$(dirname "$0")/.."

TARGET=""
if   ls ./*.slnx >/dev/null 2>&1; then TARGET="$(ls ./*.slnx | head -1)"
elif ls ./*.sln  >/dev/null 2>&1; then TARGET="$(ls ./*.sln  | head -1)"
else echo "Nessuna soluzione presente: la fase 0 non è ancora stata fatta."; exit 0; fi

mkdir -p "$HOME/.cache/vedetta-nuget"
docker run --rm \
  --user "$(id -u):$(id -g)" \
  -e HOME=/tmp -e DOTNET_CLI_HOME=/tmp -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  -e NUGET_PACKAGES=/nuget \
  -v "$HOME/.cache/vedetta-nuget":/nuget \
  -v "$PWD":/src -w /src \
  mcr.microsoft.com/dotnet/sdk:10.0 \
  bash -c "dotnet restore '$TARGET' && dotnet build '$TARGET' --no-restore -c Release && dotnet test '$TARGET' --no-build -c Release"
echo "Verifica completata."
