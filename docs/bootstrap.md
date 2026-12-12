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

## Containers and Kubernetes (step 11) / Contenedores y Kubernetes (paso 11)

**EN:** Needs Docker. New tools: `kind` and `helm` (`winget install -e --id Kubernetes.kind --source winget`, `winget install -e --id Helm.Helm --source winget`; open a new shell so PATH updates); `kubectl` comes with Docker Desktop. The cluster, k6 (container `grafana/k6`), metrics-server and Traefik are pulled on demand and deleted with `deploy/kind/down.ps1`. Compose: `deploy/compose/.env` from `.env.example` (git-ignored; EULA already accepted by the owner on 2026-12-10). Everything in `docs/runbook.md`.
**ES:** Necesita Docker. Herramientas nuevas: `kind` y `helm` (winget, comandos arriba; abrir una terminal nueva); `kubectl` viene con Docker Desktop. El clúster, k6, metrics-server y Traefik se bajan a pedido y se borran con `deploy/kind/down.ps1`. Compose: `deploy/compose/.env` desde `.env.example`. Todo en `docs/runbook.md`.

