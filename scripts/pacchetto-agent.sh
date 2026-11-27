#!/usr/bin/env bash
# Compila il pacchetto dell'agent nel container .NET 10 SDK (D-14): niente MSI, una cartella da copiare
# nella condivisione della GPO insieme a Install-VedettaAgent.ps1.
# Uso: scripts/pacchetto-agent.sh [cartella di uscita]   (predefinita: ~/vedetta-agent)
# Risultato: <uscita>/Install-VedettaAgent.ps1, <uscita>/Agent/ (exe, DLL, version.txt) e uno zip con le due cose.
set -euo pipefail
cd "$(dirname "$0")/.."

OUT="${1:-$HOME/vedetta-agent}"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)"
COMMIT="$(git rev-parse --short HEAD 2>/dev/null || date +%Y%m%d%H%M)"
SUFFIX=""
if [ -n "$(git status --porcelain 2>/dev/null)" ]; then SUFFIX="-modificato"; fi
# La versione cambia a ogni commit: lo script di installazione aggiorna se è diversa da quella installata.
FULL_VERSION="${VERSION}+${COMMIT}${SUFFIX}"

# Si cancella solo una cartella che contiene già un pacchetto (o è vuota): mai la home o altre cartelle.
if [ -d "$OUT" ] && [ -n "$(ls -A "$OUT")" ] && [ ! -f "$OUT/Install-VedettaAgent.ps1" ]; then
  echo "La cartella $OUT esiste, non è vuota e non contiene un pacchetto precedente: indicare un'altra cartella."
  exit 1
fi
rm -rf "$OUT"
mkdir -p "$OUT/Agent" "$HOME/.cache/vedetta-nuget"

docker run --rm \
  --user "$(id -u):$(id -g)" \
  -e HOME=/tmp -e DOTNET_CLI_HOME=/tmp -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  -e NUGET_PACKAGES=/nuget \
  -v "$HOME/.cache/vedetta-nuget":/nuget \
  -v "$PWD":/src -v "$OUT":/out -w /src \
  mcr.microsoft.com/dotnet/sdk:10.0 \
  bash -c "dotnet publish src/Vedetta.Agent/Vedetta.Agent.csproj -c Release -o /out/Agent"

find "$OUT/Agent" -name '*.pdb' -delete
printf '%s\r\n' "$FULL_VERSION" > "$OUT/Agent/version.txt"
cp deploy/agent/Install-VedettaAgent.ps1 "$OUT/"

if [ ! -f "$OUT/Agent/Vedetta.Agent.exe" ] || [ ! -f "$OUT/Agent/Vedetta.Agent.exe.config" ]; then
  echo "Pacchetto incompleto: manca Vedetta.Agent.exe o Vedetta.Agent.exe.config in $OUT/Agent"
  exit 1
fi

ZIP="$(dirname "$OUT")/vedetta-agent-${VERSION}-${COMMIT}${SUFFIX}.zip"
if command -v python3 >/dev/null 2>&1; then
  (cd "$OUT" && python3 -c "import shutil,sys; shutil.make_archive(sys.argv[1][:-4], 'zip', '.')" "$ZIP")
  echo "Zip: $ZIP"
fi

echo "Pacchetto agent $FULL_VERSION pronto in $OUT"
echo "Copia Install-VedettaAgent.ps1 e la cartella Agent nella condivisione della GPO (docs/10-deploy-agent-gpo.md)."
