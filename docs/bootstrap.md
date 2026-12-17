# Bootstrap: new account or new machine / Cuenta o máquina nueva

Status: current

**EN:** To continue Faro on another Claude account or another PC, open a session in the repo and say: "Levantá Faro" (or "bootstrap Faro"). The skill `.claude/skills/faro-bootstrap/SKILL.md` does the rest. This page explains what lives where.
**ES:** Para seguir Faro en otra cuenta de Claude u otra PC, abrir una sesión en el repo y decir: "Levantá Faro". La skill `.claude/skills/faro-bootstrap/SKILL.md` hace el resto. Esta página explica qué vive dónde.

## What lives where / Qué vive dónde

| Piece / Pieza | Where / Dónde | Travels with / Viaja con |
|---|---|---|
| Rules, skills, agent, docs, wrappers for Cline and Continue / Reglas, skills, agente, docs, envoltorios | Repo (GitHub) | `git clone` |
| Labs repo `PatoK93/dotnet-labs` (private, steps 1-4 practice; `D:\dotnet-labs`) / Repo de labs (privado, práctica pasos 1-4; `dotnet tool restore` for the leak lab) | GitHub | `gh repo clone PatoK93/dotnet-labs` |
| Spec and roadmap copies, `SYNC.md`, `GAPS.md`, `PUESTOS.md`, `BOOTSTRAP.md`, `machine-config/`, `market-2026-12-08/` (scripts and counts of the stage 4 market reading / scripts y conteos de la lectura de mercado de la etapa 4) | `private/` (git-ignored) | Manual copy of the folder (USB or personal cloud, never git) / Copia manual de la carpeta |
| Access notes / Notas de acceso | `access.local.md` (git-ignored) | Manual copy; template in `docs/access.template.md` / Copia manual |
| Spec and roadmap artifacts / Artifacts | Claude account / Cuenta de Claude | Not transferable: recreate from `private/*.txt` or PDFs / No se transfieren: recrear |
| Connectors (artifacts, Docs, Chrome, scheduled tasks) / Conectores | Claude account | Reconnect by hand / Reconectar a mano |
| Front tools / Herramientas del front: Node 24 LTS, npm packages (`package-lock.json`), Playwright Chromium, NSwag (`dotnet-tools.json`), Angular CLI MCP (`src/Faro.Web/.mcp.json`) | Repo + each PC / cada PC | `npm ci`, `npx playwright install chromium`, `dotnet tool restore` |
| GitHub login | `gh auth login` on each PC / en cada PC | Per machine / Por máquina |
| Local models and MCP configs / Modelos y configs MCP | PC (`~/.lmstudio`, `~/.continue`, VS Code, Ollama) | Copies in `private/machine-config/`; see `docs/local-llm.md` / Copias en `private/machine-config/` |

## Same PC, other account / Misma PC, otra cuenta

**EN:** Repo, `private/`, access notes, local models and `gh` stay. Only the artifacts and the connectors must be redone.
**ES:** Quedan el repo, `private/`, los accesos, los modelos locales y `gh`. Solo hay que rehacer artifacts y conectores.

## Other PC, other account / Otra PC, otra cuenta

**EN:** Clone the repo, copy `private/` and `access.local.md` from the main PC, run `gh auth login`, install the .NET SDK from `global.json`, Node 24 LTS (Playwright runner; not Node 26, see ADR-001), then `dotnet tool restore`, `cd src/Faro.Web; npm ci; npx playwright install chromium`, then say "Levantá Faro". Repo paths in `private/machine-config/` assume `D:\Faro`: adjust them if the clone lives elsewhere.
**ES:** Clonar el repo, copiar `private/` y `access.local.md` desde la PC principal, correr `gh auth login`, instalar el SDK de .NET de `global.json`, Node 24 LTS (runner de Playwright; no Node 26, ver ADR-001), luego `dotnet tool restore`, `cd src/Faro.Web; npm ci; npx playwright install chromium` y decir "Levantá Faro". Las rutas de `private/machine-config/` suponen `D:\Faro`: ajustarlas si el clon está en otro lado.

## Keep it current / Mantenerlo al día

**EN:** When a tool, connector or machine-level file is added or removed, update this page, the skill and `private/BOOTSTRAP.md` in the same change.
**ES:** Al sumar o quitar una herramienta, conector o archivo de la máquina, actualizar esta página, la skill y `private/BOOTSTRAP.md` en el mismo cambio.

## Data tools (step 6) / Herramientas de datos

**EN:** Docker Desktop (`winget install -e --id Docker.DockerDesktop --source winget`, then `wsl --install --no-distribution` as admin; the first start asks to accept the Docker licence, which is free only for personal use, small companies and education: check it applies at work) runs the Testcontainers of step 7; without it the tests fall back to the local services below. SQL Server on the machine (Windows login) and Memurai (Redis-compatible, `winget install --id Memurai.MemuraiDeveloper -e --source winget`) on `localhost:6379`; `dotnet tool restore` brings `dotnet-ef`. Connection strings live in configuration (`appsettings.Development.json` has the local, secret-free one). CI starts SQL Server with a random per-run password (no repository secret).
**ES:** Docker Desktop (winget y WSL como arriba; pide aceptar su licencia, gratuita solo para uso personal, empresas chicas y educación: verificar que aplique en el trabajo) corre los Testcontainers del paso 7; sin él las pruebas usan lo local. SQL Server en la máquina (login de Windows) y Memurai en `localhost:6379`; `dotnet tool restore` trae `dotnet-ef`. Las cadenas de conexión viven en la configuración. El CI arranca SQL Server con clave aleatoria por corrida (sin secreto de repositorio).

## Modular monolith (step 8) / Monolito modular (paso 8)

**EN:** No new machine tool. New NuGet package: MediatR 15 (restored by `dotnet restore`). If MediatR asks for a community license key, store it with `dotnet user-secrets set "MediatR:LicenseKey" "<LICENSE_KEY>" --project src/Faro.Api` (see `docs/access.template.md` and ADR-004); never in the repo. The database has one schema per module; `dotnet ef database update` or the app (`Database:MigrateOnStartup`) applies `ModularSchemas`.
**ES:** Sin herramienta nueva en la máquina. Paquete NuGet nuevo: MediatR 15 (lo trae `dotnet restore`). Si MediatR pide una clave de licencia comunitaria, guardarla con `dotnet user-secrets` (ver arriba); nunca en el repo. La base tiene un esquema por módulo; `dotnet ef database update` o la app aplican `ModularSchemas`.

## Messaging and Billing service (step 9) / Mensajería y servicio de Facturación (paso 9)

**EN:** Needs Docker (already required for Testcontainers). New NuGet packages (restored by `dotnet restore`): Azure.Messaging.ServiceBus, Microsoft.Extensions.Http.Resilience, Testcontainers.ServiceBus. The Service Bus emulator image `mcr.microsoft.com/azure-messaging/servicebus-emulator` is pulled on first use and requires accepting Microsoft's EULA yourself: `docker compose -f tools/servicebus/docker-compose.yml up -d` with `ACCEPT_EULA=Y` and `SB_SQL_PASSWORD=<STRONG_PASSWORD>` in your shell (never in the repo). Billing needs its own connection string: `dotnet user-secrets set "ConnectionStrings:Billing" "<CONNECTION_STRING>" --project services/Faro.Billing.Service` (Development already points at a local `FaroBilling`). Real-broker tests are opt-in: `FARO_TEST_REAL_BROKER=1` (own container) or `FARO_TEST_SERVICEBUS=<connection string>`. Stop with `docker compose -f tools/servicebus/docker-compose.yml down`.
**ES:** Necesita Docker (ya requerido por Testcontainers). Paquetes NuGet nuevos (los trae `dotnet restore`): Azure.Messaging.ServiceBus, Microsoft.Extensions.Http.Resilience, Testcontainers.ServiceBus. La imagen del emulador de Service Bus se baja al primer uso y exige aceptar vos el EULA de Microsoft: comando de arriba con `ACCEPT_EULA=Y` y `SB_SQL_PASSWORD` en tu shell (nunca en el repo). Facturación tiene su cadena de conexión: `dotnet user-secrets` (Development ya apunta a un `FaroBilling` local). Las pruebas con broker real son opt-in: `FARO_TEST_REAL_BROKER=1` (contenedor propio) o `FARO_TEST_SERVICEBUS`. Apagar con `docker compose ... down`.

## Identity and security (step 10) / Identidad y seguridad (paso 10)

**EN:** Needs Docker. Keycloak: `KC_ADMIN_PASSWORD=<your-choice> docker compose -f tools/keycloak/docker-compose.yml up -d` (port 8180, realm `faro`, synthetic users). New packages come with `dotnet restore` and `npm install`. e2e starts Keycloak itself if it is not running. ZAP, Juice Shop and gitleaks are Docker images pulled on demand.
**ES:** Necesita Docker. Keycloak: comando arriba (puerto 8180, realm `faro`, usuarios sintéticos). Los paquetes nuevos los traen `dotnet restore` y `npm install`. El e2e levanta Keycloak solo si no está. ZAP, Juice Shop y gitleaks son imágenes Docker que se bajan a pedido.

## AI assistant (step 15) / Asistente de IA (paso 15)

**EN:** Docker (the `pgvector/pgvector:pg17` image, Compose and the faro-ai integration test) and, for a real model, Ollama on the host: `ollama pull gemma4:12b` (chat, ~8 GB) and `ollama pull nomic-embed-text` (embeddings, ~270 MB). New NuGet packages (restored by `dotnet restore`): Microsoft.Extensions.AI, OllamaSharp, Anthropic, Npgsql, Pgvector, Testcontainers.PostgreSql. No key is needed except for the Anthropic provider: `dotnet user-secrets set "Ai:AnthropicApiKey" "<API_KEY>" --project src/Faro.Api` (never in the repo). Without a model use `Ai:Provider=Fake`. See `docs/ai.md`.
**ES:** Docker (imagen `pgvector/pgvector:pg17`, Compose y la prueba de integración de faro-ai) y, para un modelo real, Ollama en el host con los dos modelos de arriba. Paquetes NuGet nuevos: los de arriba. Solo el proveedor Anthropic necesita clave (user-secrets). Sin modelo: `Ai:Provider=Fake`.

## Observability (step 14) / Observabilidad (paso 14)

**EN:** Needs Docker only. The `otel` service of `deploy/compose` pulls `grafana/otel-lgtm` (about 1 GB; 2 to 3 GB of memory while running); k6 runs as the `grafana/k6` container (nothing installed). npm needs the `@opentelemetry/*` packages already in `package.json` (`npm install` brings them). No Azure, no account, no key.
**ES:** Solo necesita Docker. El servicio `otel` de `deploy/compose` baja `grafana/otel-lgtm` (~1 GB; 2 a 3 GB de memoria); k6 corre como contenedor `grafana/k6` (no se instala nada). Sin Azure, sin cuenta, sin claves.

## Containers and Kubernetes (step 11) / Contenedores y Kubernetes (paso 11)

**EN:** Needs Docker. New tools: `kind` and `helm` (`winget install -e --id Kubernetes.kind --source winget`, `winget install -e --id Helm.Helm --source winget`; open a new shell so PATH updates); `kubectl` comes with Docker Desktop. The cluster, k6 (container `grafana/k6`), metrics-server and Traefik are pulled on demand and deleted with `deploy/kind/down.ps1`. Compose: `deploy/compose/.env` from `.env.example` (git-ignored; EULA already accepted by the owner on 2026-12-10). Everything in `docs/runbook.md`.
**ES:** Necesita Docker. Herramientas nuevas: `kind` y `helm` (winget, comandos arriba; abrir una terminal nueva); `kubectl` viene con Docker Desktop. El clúster, k6, metrics-server y Traefik se bajan a pedido y se borran con `deploy/kind/down.ps1`. Compose: `deploy/compose/.env` desde `.env.example`. Todo en `docs/runbook.md`.


## Azure and infrastructure as code (step 12) / Azure e infraestructura como código (paso 12)

**EN:** New tool: Azure CLI (`winget install -e --id Microsoft.AzureCLI --source winget`; `--source winget` avoids the msstore certificate error), then `az login --tenant <tenant-id>` (the browser asks for MFA) and `az bicep install`. Nothing is deployed to Azure (pay-as-you-go, no credit): `pwsh tools/azure/validate.ps1` compiles and lints the Bicep, `-WhatIf` adds a free what-if with a temporary empty group, `pwsh tools/azure/reset-local.ps1` recreates the local stack. Entra ID (free): `pwsh tools/entra/setup.ps1 -AssignMe Admin` creates the `faro-api` and `faro-web` registrations (no secret; `-Remove` deletes them). If an antivirus inspects HTTPS (AVG did), `az` fails with CERTIFICATE_VERIFY_FAILED: export the antivirus root certificate and set `REQUESTS_CA_BUNDLE` to a bundle that contains it plus `certifi`; never disable verification. New NuGet packages: Azure.Identity, Azure.Extensions.AspNetCore.Configuration.Secrets, Microsoft.Azure.AppConfiguration.AspNetCore, Microsoft.FeatureManagement.AspNetCore (`dotnet restore`). Front: `ng build --configuration azure`.
**ES:** Herramienta nueva: Azure CLI (comando arriba; `--source winget` evita el error de certificado de msstore), luego `az login --tenant <id>` (pide MFA en el navegador) y `az bicep install`. No se despliega nada en Azure (pago por uso, sin crédito): `tools/azure/validate.ps1` compila y lintea Bicep, `-WhatIf` agrega un what-if gratis con un grupo vacío temporal, `tools/azure/reset-local.ps1` recrea el stack local. Entra ID (gratis): `tools/entra/setup.ps1 -AssignMe Admin` crea los registros `faro-api` y `faro-web` (sin secreto; `-Remove` los borra). Si un antivirus inspecciona HTTPS (AVG lo hacía), `az` falla con CERTIFICATE_VERIFY_FAILED: exportar el certificado raíz del antivirus y apuntar `REQUESTS_CA_BUNDLE` a un bundle que lo contenga más `certifi`; nunca desactivar la verificación. Paquetes NuGet nuevos arriba (`dotnet restore`). Front: `ng build --configuration azure`.

**EN (step 12, additions):** Providers needed even for what-if: `az provider register --namespace <Microsoft.App|Microsoft.AppConfiguration|Microsoft.ContainerRegistry|Microsoft.ManagedIdentity|Microsoft.OperationalInsights|Microsoft.ServiceBus> --wait` (free). Python 3.13 (`winget install -e --id Python.Python.3.13 --source winget`, then `python -m pip install pypdf`) is only used to check the roadmap and spec PDFs; open a new shell for PATH. To run compose and the full Playwright suite you must accept, yourself, the EULAs of SQL Server and of the Service Bus emulator (`ACCEPT_EULA=Y` in the git-ignored `deploy/compose/.env`); an HTTPS-inspecting antivirus needs its root certificate in `deploy/docker/extra-ca/` (see its README) for the image builds. Full run: `RATE_LIMIT_PERMIT=100000 pwsh tools/azure/reset-local.ps1`, then `cd src/Faro.Web; FARO_E2E_CONTAINERS=1 npm run e2e:node24` (once per fresh stack: the tests share state).
**ES (paso 12, agregados):** Providers necesarios incluso para el what-if: comando arriba (gratis). Los PDF se verifican con Node (pdfjs-dist), no con Python: ver la regla «Sin Python» de CLAUDE.md. Para correr compose y Playwright completo hay que aceptar vos los EULA de SQL Server y del emulador de Service Bus (`ACCEPT_EULA=Y` en `deploy/compose/.env`, ignorado por git); un antivirus que inspecciona HTTPS necesita su certificado raíz en `deploy/docker/extra-ca/` para construir las imágenes. Corrida completa: comando arriba (una vez por stack nuevo: los tests comparten estado).

**EN (step 13, additions):** Tools: `actionlint` (workflow lint), Trivy (runs in CI as a container), a GitHub self-hosted runner (v2.339.0) in `D:\actions-runner` with label `faro-delivery`, registered by the owner with a token generated on GitHub (never in chat or repo) and started by hand with `run.cmd`. Repository variable `FARO_KUBE_VIA_DOCKER=1` (antivirus vs kubectl). GHCR packages `faro-api`, `faro-billing`, `faro-web` must be linked to the repository (Manage Actions access, role Write). Environments `dev` and `prod` (required reviewer on `prod`). Details: `docs/delivery.md`.
**ES (paso 13, agregados):** Herramientas: `actionlint`, Trivy (en CI, como contenedor), runner propio de GitHub (v2.339.0) en `D:\actions-runner` con label `faro-delivery`, registrado por el dueño con un token generado en GitHub (nunca en el chat ni el repo) y arrancado a mano con `run.cmd`. Variable de repo `FARO_KUBE_VIA_DOCKER=1`. Los paquetes de GHCR hay que vincularlos al repo. Environments `dev` y `prod` (reviewer en `prod`). Detalle: `docs/delivery.md`.

**EN (step 15B, additions):** Nothing to install on the host: faro-ai (Python) builds and tests only inside Docker (`deploy/docker/Ai.Dockerfile`, images `python:3.15.3-slim-trixie` and `ghcr.io/astral-sh/uv:0.13.15`; never Python, pip or uv on the PC, order 2026-12-13). The antivirus root certificate in `deploy/docker/extra-ca/` is also trusted by this build. Ollama (already used in step 15) runs on the host only for the opt-in real-model runs. `dotnet nswag run src/Faro.Ai/nswag.json` regenerates the .NET client (tool already in `dotnet-tools.json`). Compose needs `SERVICE_KEY` for faro-ai too (same key as Billing).
**ES (paso 15B, agregados):** Nada que instalar en el host: faro-ai (Python) se construye y prueba solo dentro de Docker. Ollama solo para las corridas opt-in con modelo real. `dotnet nswag run src/Faro.Ai/nswag.json` regenera el cliente .NET. Compose necesita `SERVICE_KEY` también para faro-ai (la misma que Facturación).

**EN (step 16, additions):** Nothing to install on the host: Floci (`floci/floci:2.7.0`), Terraform (`hashicorp/terraform:1.17.3`) and the AWS CLI (`amazon/aws-cli`) run as Docker images, pulled on first use; no AWS account, no `aws` or `terraform` on the PC. New NuGet package `AWSSDK.SQS` (restored by `dotnet restore`); faro-ai gets `boto3` inside its image. Compose with SQS: `deploy/compose/compose.aws.yaml` (runbook section 8). Terraform in `deploy/terraform`, local runner in `deploy/aws-local`.
**ES (paso 16, agregados):** Nada que instalar en la PC: Floci, Terraform y AWS CLI corren como imágenes de Docker; sin cuenta de AWS. Paquete NuGet nuevo `AWSSDK.SQS`; faro-ai trae `boto3` en su imagen. Compose con SQS y Terraform: archivos arriba.

## Editors / Editores

**EN:** Visual Studio reads everything that is not the front (C#, Python in faro-ai, Terraform, YAML, Docker, PowerShell); VS Code reads only `src/Faro.Web`. VS Code extensions (`code --install-extension <id>`): `angular.ng-template`, `esbenp.prettier-vscode`, `ms-playwright.playwright`, `vitest.explorer`, `editorconfig.editorconfig`, `mechatroner.rainbow-csv` (CSV legible, premise 22). Visual Studio: Python language support (`Microsoft.Component.PythonTools`, without the CPython interpreter) and container tools (`Microsoft.VisualStudio.Component.DockerTools`) through the Visual Studio Installer; Terraform has only a third-party extension there (basic highlighting). Do not install a Python interpreter or the mypy extension (mypy runs in a container).
**ES:** Visual Studio lee todo lo que no es front (C#, Python de faro-ai, Terraform, YAML, Docker, PowerShell); VS Code solo `src/Faro.Web`. Extensiones y componentes: los de arriba. No instalar intérprete de Python ni la extensión mypy (mypy corre en contenedor).
