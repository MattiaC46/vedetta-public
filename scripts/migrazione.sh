#!/usr/bin/env bash
# Crea una migrazione EF Core del server dentro il container .NET 10 SDK (sul server non c'è l'SDK).
# Uso: scripts/migrazione.sh NomeMigrazione   (es. InitialCreate)
# I file generati finiscono in src/Vedetta.Server/Data/Migrations e vanno committati.
set -euo pipefail
NAME="${1:?Indica il nome della migrazione, es. scripts/migrazione.sh InitialCreate}"
if ! [[ "$NAME" =~ ^[A-Za-z][A-Za-z0-9_]*$ ]]; then
  echo "Nome non valido: usa solo lettere, numeri e _ (es. InitialCreate)."
  exit 1
fi
cd "$(dirname "$0")/.."

mkdir -p "$HOME/.cache/vedetta-nuget"
docker run --rm \
  --user "$(id -u):$(id -g)" \
  -e HOME=/tmp -e DOTNET_CLI_HOME=/tmp -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  -e NUGET_PACKAGES=/nuget \
  -v "$HOME/.cache/vedetta-nuget":/nuget \
  -v "$PWD":/src -w /src \
  mcr.microsoft.com/dotnet/sdk:10.0 \
  bash -c "dotnet tool restore && dotnet ef migrations add '$NAME' --project src/Vedetta.Server/Vedetta.Server.csproj --output-dir Data/Migrations"
echo "Migrazione '$NAME' creata in src/Vedetta.Server/Data/Migrations: controlla i file e committali."
