# Cosmos.Reportes. Contexto de construcción: la raíz del repositorio (ver docker-compose.yml).
# Incluye la librería compartida Cosmos.Mensajeria (eventos, RabbitMQ, outbox).
# Etapa 1: compilación con el SDK. Etapa 2: solo el runtime de ASP.NET (imagen liviana, sin SDK).

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS compilacion
WORKDIR /src
# Primero solo el .csproj: la restauración de paquetes queda en caché mientras no cambien las dependencias.
COPY src/Cosmos.Mensajeria/Cosmos.Mensajeria.csproj src/Cosmos.Mensajeria/
COPY src/Cosmos.Reportes/Cosmos.Reportes.csproj src/Cosmos.Reportes/
RUN dotnet restore src/Cosmos.Reportes/Cosmos.Reportes.csproj
COPY src/Cosmos.Mensajeria/ src/Cosmos.Mensajeria/
COPY src/Cosmos.Reportes/ src/Cosmos.Reportes/
RUN dotnet publish src/Cosmos.Reportes/Cosmos.Reportes.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS ejecucion
# curl: solo para la verificación de salud (GET /health) de docker compose.
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=compilacion /app .
# Escucha en todas las interfaces del contenedor (en desarrollo, appsettings usa localhost:5005).
ENV Urls=http://+:8080
EXPOSE 8080
USER $APP_UID
HEALTHCHECK --interval=10s --timeout=3s --start-period=20s --retries=5 CMD curl -fsS http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "Cosmos.Reportes.dll"]
