# Immagine del server Vedetta. Contesto di build: radice del repository
# (docker compose lo imposta da deploy/docker-compose.yml).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Prima solo i file di progetto: il restore resta in cache finché non cambiano.
COPY Directory.Build.props ./
COPY src/Vedetta.Contracts/Vedetta.Contracts.csproj src/Vedetta.Contracts/
COPY src/Vedetta.Server/Vedetta.Server.csproj src/Vedetta.Server/
RUN dotnet restore src/Vedetta.Server/Vedetta.Server.csproj

COPY src/Vedetta.Contracts/ src/Vedetta.Contracts/
COPY src/Vedetta.Server/ src/Vedetta.Server/
# Script di installazione dell'agent, incorporato nel server per il download dalla dashboard.
COPY deploy/agent/Install-VedettaAgent.ps1 deploy/agent/
RUN dotnet publish src/Vedetta.Server/Vedetta.Server.csproj -c Release -o /app --no-restore -p:UseAppHost=false

# Pacchetto dell'agent (.NET Framework 4.7.2, compila su Linux con le reference assemblies, D-12),
# scaricabile come zip dalla dashboard. Stesso contenuto di scripts/pacchetto-agent.sh.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS agent
WORKDIR /src

COPY Directory.Build.props ./
COPY src/Vedetta.Contracts/Vedetta.Contracts.csproj src/Vedetta.Contracts/
COPY src/Vedetta.Agent.Core/Vedetta.Agent.Core.csproj src/Vedetta.Agent.Core/
COPY src/Vedetta.Agent/Vedetta.Agent.csproj src/Vedetta.Agent/
RUN dotnet restore src/Vedetta.Agent/Vedetta.Agent.csproj

COPY src/Vedetta.Contracts/ src/Vedetta.Contracts/
COPY src/Vedetta.Agent.Core/ src/Vedetta.Agent.Core/
COPY src/Vedetta.Agent/ src/Vedetta.Agent/
RUN dotnet publish src/Vedetta.Agent/Vedetta.Agent.csproj -c Release -o /package/Agent --no-restore \
    && find /package/Agent -name '*.pdb' -delete \
    && test -f /package/Agent/Vedetta.Agent.exe && test -f /package/Agent/Vedetta.Agent.exe.config

# Versione in version.txt: la passa scripts/installa-server.sh (versione+commit, come pacchetto-agent.sh).
# Senza, si usa versione+data di build: cambia solo quando cambiano i sorgenti dell'agent (cache di Docker).
ARG VEDETTA_AGENT_VERSION=""
RUN version="$VEDETTA_AGENT_VERSION"; \
    if [ -z "$version" ]; then \
      version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)+build$(date -u +%Y%m%d%H%M)"; \
    fi; \
    printf '%s\r\n' "$version" > /package/Agent/version.txt
COPY deploy/agent/Install-VedettaAgent.ps1 /package/

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# /data è un volume: chiavi di Data Protection e dati del server.
# La cartella creata qui fa sì che il volume nuovo sia scrivibile dall'utente non root.
RUN mkdir -p /data/keys && chown -R "$APP_UID" /data

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app ./
COPY --from=agent /package ./agent-package
USER $APP_UID
ENTRYPOINT ["dotnet", "Vedetta.Server.dll"]
