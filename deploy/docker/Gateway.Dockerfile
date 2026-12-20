# syntax=docker/dockerfile:1
# Faro gateway image (step 25, ADR-023). Build from the repo root: docker build -f deploy/docker/Gateway.Dockerfile -t faro-gateway:dev .
# Imagen del gateway de Faro (paso 25, ADR-023). Construir desde la raíz del repo.
# Multi-stage: the SDK stage builds, the runtime stage only carries the published output on a minimal "chiseled" base (no shell, no package manager, non-root user).
# Multi-stage: la etapa del SDK compila; la de ejecución solo lleva lo publicado sobre una base mínima «chiseled» (sin shell, sin gestor de paquetes, usuario sin root).
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
# Optional extra root CA for build machines behind an HTTPS-inspecting antivirus or proxy (deploy/docker/extra-ca/README.md). Build stage only.
# CA raíz extra opcional para máquinas con antivirus o proxy que inspecciona HTTPS. Solo la etapa de build.
COPY deploy/docker/extra-ca/ /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
# Layer cache: project files and build settings first, so a code change does not repeat the restore. / Caché de capas: primero los proyectos y la configuración, así un cambio de código no repite el restore.
COPY Directory.Build.props Directory.Packages.props global.json .editorconfig ./
COPY --parents src/**/*.csproj services/**/*.csproj ./
RUN dotnet restore src/Faro.Gateway/Faro.Gateway.csproj
COPY src ./src
ARG VERSION=0.0.0-dev
RUN dotnet publish src/Faro.Gateway/Faro.Gateway.csproj -c Release --no-restore -o /out -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false -p:GenerateDocumentationFile=false -p:InformationalVersion=$VERSION -p:IncludeSourceRevisionInInformationalVersion=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /out ./
# The base image runs as the non-root user "app" (uid 64198). "Urls" overrides appsettings.json (an env var is read after it). / La imagen base corre como usuario sin root «app». «Urls» pisa a appsettings.json.
# Links the new GHCR package to this repository so the workflow token may create and push it. / Vincula el paquete nuevo de GHCR a este repositorio para que el token del workflow pueda crearlo y subirlo.
LABEL org.opencontainers.image.source="https://github.com/PatoK93/faro"
ENV Urls=http://+:5080 \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0
EXPOSE 5080
USER app
ENTRYPOINT ["dotnet", "Faro.Gateway.dll"]
