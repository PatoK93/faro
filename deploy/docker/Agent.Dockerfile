# syntax=docker/dockerfile:1
# Faro agent image (step 25, ADR-026). Build from the repo root: docker build -f deploy/docker/Agent.Dockerfile -t faro-agent:dev .
# Imagen del agente de Faro (paso 25, ADR-026). Construir desde la raíz del repo.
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
RUN dotnet restore services/faro-agent/Faro.Agent.csproj
COPY src ./src
COPY services/faro-agent ./services/faro-agent
ARG VERSION=0.0.0-dev
RUN dotnet publish services/faro-agent/Faro.Agent.csproj -c Release --no-restore -o /out -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false -p:GenerateDocumentationFile=false -p:InformationalVersion=$VERSION -p:IncludeSourceRevisionInInformationalVersion=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /out ./
# The base image runs as the non-root user "app" (uid 64198). "Urls" overrides appsettings.json (an env var is read after it). / La imagen base corre como usuario sin root «app». «Urls» pisa a appsettings.json.
ENV Urls=http://+:5110 \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0
EXPOSE 5110
USER app
ENTRYPOINT ["dotnet", "Faro.Agent.dll"]
