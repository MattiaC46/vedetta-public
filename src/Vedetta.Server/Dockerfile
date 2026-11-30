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

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# /data è un volume: chiavi di Data Protection e dati del server.
# La cartella creata qui fa sì che il volume nuovo sia scrivibile dall'utente non root.
RUN mkdir -p /data/keys && chown -R "$APP_UID" /data

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Vedetta.Server.dll"]
