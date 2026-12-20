# syntax=docker/dockerfile:1
# Faro Billing service image (UC-80). Build from the repo root: docker build -f deploy/docker/Billing.Dockerfile -t faro-billing:dev .
# Imagen del servicio de Facturación (UC-80). Construir desde la raíz del repo. Misma estrategia que la API.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
# Optional extra root CA for build machines behind an HTTPS-inspecting antivirus or proxy (deploy/docker/extra-ca/README.md). Build stage only.
# CA raíz extra opcional para máquinas con antivirus o proxy que inspecciona HTTPS. Solo la etapa de build.
COPY deploy/docker/extra-ca/ /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
COPY Directory.Build.props Directory.Packages.props global.json .editorconfig ./
COPY --parents src/**/*.csproj services/**/*.csproj ./
RUN dotnet restore services/Faro.Billing.Service/Faro.Billing.Service.csproj
COPY src ./src
COPY services ./services
ARG VERSION=0.0.0-dev
RUN dotnet publish services/Faro.Billing.Service/Faro.Billing.Service.csproj -c Release --no-restore -o /out -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false -p:GenerateDocumentationFile=false -p:InformationalVersion=$VERSION -p:IncludeSourceRevisionInInformationalVersion=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /out ./
ENV Urls=http://+:5090 \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0
EXPOSE 5090
USER app
ENTRYPOINT ["dotnet", "Faro.Billing.Service.dll"]
