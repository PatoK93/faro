# Delivery: CI/CD end to end / Entrega: CI/CD de punta a punta

Status: current

Step / Paso: 13 (v0.13). Spec: UC-100 to UC-107, NFR-44 to NFR-50, FE-19, FE-20. Decision record: [ADR-014](adr/ADR-014-cicd.md).

## Flow / Flujo

**EN:** One pull request runs CI (`.github/workflows/ci.yml`: build, tests, 80% domain coverage, NuGet and image vulnerability gates, Bicep, workflow lint). A green CI on `main` triggers CD (`cd.yml`): build the three images **once**, scan them, publish to GHCR with the version `<VERSION>.<run number>` (`VERSION` holds major.minor), then deploy that same artifact to **dev** automatically and to **prod** after a human approves the `prod` environment. Nothing is rebuilt per environment.
**ES:** Un pull request corre CI (build, pruebas, 80% de cobertura de dominio, gates de dependencias e imágenes, Bicep, lint de workflows). Un CI verde en `main` dispara CD: se construyen las tres imágenes **una vez**, se escanean, se publican en GHCR con la versión `<VERSION>.<número de run>` y esa misma versión va a **dev** sola y a **prod** tras la aprobación humana del environment `prod`. Nada se reconstruye por entorno.

**EN:** Merges that only touch docs, specs, workflows or tests are synced with git but never deploy: `cd.yml` first checks whether the merged commit changes `src/`, `services/`, `deploy/`, `tools/delivery/`, `VERSION`, the package/SDK files or `.trivyignore`; if not, no image is built and nothing is deployed (premise 18). A manual run (`workflow_dispatch`) always deploys.
**ES:** Los merges que solo tocan docs, specs, workflows o pruebas se sincronizan con git pero no despliegan: `cd.yml` revisa si el commit cambia `src/`, `services/`, `deploy/`, `tools/delivery/`, `VERSION`, los archivos de paquetes/SDK o `.trivyignore`; si no, no se construye ni se despliega nada (premisa 18). Una corrida manual (`workflow_dispatch`) siempre despliega.

| Step / Paso | Script (`tools/delivery/`) | What it does / Qué hace |
|---|---|---|
| Build | `build-images.ps1` | Three images with one version (UC-101) / Tres imágenes con una versión |
| Cluster | `cluster.ps1 [-Down]` | Local kind cluster with namespaces `faro-dev` and `faro-prod`; `-Down` deletes it / Clúster kind local; `-Down` lo borra |
| Deploy | `deploy.ps1 -Env dev\|prod -Version X` | Images, Secret per environment, dependencies, migrations, `helm --atomic`, smoke, rollback if the smoke fails (UC-102) |
| Migrations | `migrate.ps1` | EF migration bundles for API and Billing, run before the app (UC-103) / Bundles de EF antes de la app |
| Smoke | `smoke.ps1` | Readiness (with database), `/version`, 401 without token, Billing replicas, front and `/config.json` version (UC-104) |
| Rollback | `rollback.ps1 -Env prod [-Revision N]` | Previous Helm revision plus a new smoke test (UC-105) / Revisión anterior de Helm y nueva prueba de humo |
| Metrics | `dora.ps1 [-Days 30]` | Deployment frequency, lead time, change failure rate and time to restore from the real `cd.yml` runs (UC-107) |

## Branches and versions / Ramas y versiones

**EN:** Short-lived branches (`feature/`, `fix/`, `chore/`, `docs/`) and a pull request into `main`; nothing goes straight to `main`. Release version = `VERSION` (major.minor, edit it by hand) + the CD run number; the released commit gets the tag `v<version>`.
**ES:** Ramas cortas y pull request a `main`. Versión = `VERSION` (mayor.menor, se edita a mano) + número de run de CD; el commit publicado recibe la etiqueta `v<versión>`.

## Approvals, secrets, flags / Aprobaciones, secretos, flags

- **EN:** `prod` needs a required reviewer on the GitHub environment. Registry login uses the workflow token (`GITHUB_TOKEN`), no stored secret. Cluster Secrets are random and live only in the cluster. Azure access in the Azure Pipelines version uses workload identity federation (OIDC), no stored secret.
- **ES:** `prod` exige un reviewer en el environment de GitHub. El login al registro usa el token del workflow. Los Secrets del clúster son aleatorios y viven solo en el clúster. En Azure Pipelines el acceso a Azure es por federación de identidad (OIDC).
- **EN:** Deploy is separate from release with the `availability-cache` feature flag (step 12): the code ships off or on without a new deploy. The web image is the same in dev and prod: its API URL and identity provider come from `/config.json` at runtime (FE-19), and the footer shows its version (FE-20).
- **ES:** El despliegue se separa del lanzamiento con el flag `availability-cache`. La imagen Web es la misma en dev y prod: su configuración sale de `/config.json` y el pie muestra la versión.
- **EN:** Gradual rollout per tenant (gaps step 13, UC-231): the flag is evaluated with a targeting context whose user and group are the tenant id, so a `Microsoft.Targeting` filter can turn it on for listed tenants and a percentage of the rest; a tenant always gets the same answer (the percentage spreads tenants, not requests). A plain `true`/`false` keeps working. Example in App Configuration or `appsettings`:
- **ES:** Lanzamiento gradual por tenant: el flag se evalúa con el tenant como usuario y grupo de targeting; un filtro `Microsoft.Targeting` lo prende para algunos tenants y un porcentaje del resto, y cada tenant recibe siempre la misma respuesta. Un `true`/`false` simple sigue andando.

```json
"FeatureManagement": { "availability-cache": { "EnabledFor": [ { "Name": "Microsoft.Targeting", "Parameters": { "Audience": {
  "Groups": [ { "Name": "<tenant id>", "RolloutPercentage": 100 } ], "DefaultRolloutPercentage": 20 } } } ] } }
```

## Quality gate and dependencies / Gate de calidad y dependencias (gaps step 13)

- **EN:** Quality gate with SonarQube, local and free (UC-232, NFR-124): `powershell -File tools/quality/sonar.ps1` starts SonarQube Community in a throwaway container, analyzes the solution with the SonarScanner for .NET plus the domain test coverage, prints the gate and the measures and removes the container. No account, no CI, no stored secret (random admin password and token, alive only during the run). `-Keep` leaves it at http://localhost:9000 to browse. First run (2026-12-20): gate OK, 5 bugs, 24 vulnerabilities, 43 smells, 0% duplication, 12.4k lines (review pending, TD-81). SonarCloud is free for this public repo but needs an account and a token: not used. The CI gate that already blocks a merge is domain coverage at 80% (NFR-03).
- **ES:** Gate de calidad con SonarQube local y gratis: el script levanta SonarQube Community en un contenedor descartable, analiza la solución con la cobertura de dominio, muestra el gate y borra el contenedor. Sin cuenta, sin CI y sin secreto guardado. Primera corrida: gate OK, 5 bugs, 24 vulnerabilidades (revisión pendiente, TD-81). SonarCloud no se usa (pide cuenta y token). El gate que ya bloquea el merge es la cobertura de dominio al 80%.
- **EN:** Dependencies: NuGet audit on every restore (`NuGetAudit`, mode `all` = direct and transitive, level `moderate`, in `Directory.Build.props`): with warnings as errors a vulnerable package fails the local build, not only the weekly `security.yml` scan. Dependabot watches NuGet, both fronts' npm, the Python assistant's uv lock, GitHub Actions and the Dockerfiles' base images.
- **ES:** Dependencias: auditoría de NuGet en cada restore (directos y transitivos, desde moderada): un paquete vulnerable rompe el build local. Dependabot vigila NuGet, npm de los dos fronts, el lock de uv del asistente, las Actions y las imágenes base.
- **EN:** Canary and blue-green: still not in Faro (ADR-014, decision 7; TD-13); practiced for real with Argo Rollouts in `dotnet-labs/step-13-delivery` (canary with automatic analysis, a forced failing release aborted and rolled back on its own, blue-green with manual promotion and rollback).
- **ES:** Canary y blue-green: siguen fuera de Faro; se practicaron con Argo Rollouts en el lab (análisis automático, falla forzada con vuelta atrás sola, blue-green con promoción manual).

## Rollback

**EN:** `deploy.ps1` uses `helm --atomic` (a failed rollout returns on its own) and runs the smoke test; if it fails it calls `rollback.ps1`. The database is **not** rolled back: migrations must be backward compatible (expand, then contract in a later release) so the previous app version works on the new schema.
**ES:** `deploy.ps1` usa `helm --atomic` y la prueba de humo; si falla, llama a `rollback.ps1`. La base **no** se revierte: las migraciones son compatibles hacia atrás (expandir y contraer en otro release).

## Azure Pipelines

**EN:** `azure-pipelines.yml` and `.azure/templates/` implement the same stages with the same scripts. It is validated against its schema and **never run**: Azure DevOps is discarded (Patricio's order of 2026-12-13: it has a free tier, but no organization is created, ever; AGENTS.md premise 17). The file stays as a written and validated deliverable.
**ES:** Mismas etapas y scripts. Se valida contra el esquema y **nunca se corrió**: Azure DevOps está descartado (orden de Patricio del 2026-12-13: tiene nivel gratuito, pero no se crea organización); el archivo queda como entregable escrito y validado.

## What was not verified / Qué no se pudo verificar

- **EN:** Verified on GitHub (2026-12-13): `cd.yml` ran end to end (build once, Trivy gate, push to GHCR, deploy to `dev` and, after the reviewer's approval, to `prod`, EF migration bundles, smoke test, tag). Environments `dev`/`prod` (required reviewer on `prod`) and the self-hosted runner `faro-local` (label `faro-delivery`, `D:\actions-runner`, started by hand with `run.cmd`, not a service) exist. The GHCR packages had to be linked to the repository (package settings, Manage Actions access, role Write) because they pre-existed from a personal token.
- **EN:** Rollback: tested by hand on kind (manual), and `helm --atomic` plus the smoke test cover automatic rollback; no failing production deploy was forced on GitHub. `dora.ps1` ran on the real `cd.yml` runs (10 runs, 80% failure rate, median restore 6.17 h: the failures are this step's own iterations fixing the pipeline).
- **EN: Self-hosted runner risk:** the repository is public and the runner is the owner's PC. `cd.yml` runs only from `main` or manual dispatch, never from pull requests or forks, and the fork-approval policy is `first_time_contributors`; keep it that way and keep the runner off when not deploying.
- **EN:** The Azure Pipelines file is checked by `tools/delivery/validate-pipeline.js` (Node) against Microsoft's schema; the script handles two known false positives of that schema on purpose (compile-time `${{ if }}` blocks and a boolean parameter default) and was run locally, but the CI job that calls it has not run on GitHub yet. No real agent, service connection or environment approval was exercised.
- **ES:** Verificado en GitHub (2026-12-13): `cd.yml` corrió de punta a punta (build una vez, gate Trivy, GHCR, `dev` y, con aprobación, `prod`, migraciones, smoke, tag). Existen los environments, el reviewer de `prod` y el runner `faro-local` (manual, no servicio). Los paquetes de GHCR hubo que vincularlos al repo. Rollback: probado a mano en kind; `helm --atomic` + smoke lo cubren, no se forzó una falla en prod. `dora.ps1` corrió con runs reales (10, 80% de fallas por las iteraciones del paso, recuperación mediana 6,17 h). Riesgo del runner propio en repo público: `cd.yml` solo corre desde `main` o manualmente, nunca desde PR ni forks; apagar el runner cuando no se despliega. Azure Pipelines pasa el esquema salvo dos falsos positivos conocidos; no se probó con un agente real.

## Vulnerability gate exceptions / Excepciones del gate de vulnerabilidades

**EN:** The image gate (Trivy, high or critical with a known fix fails) reads `.trivyignore`. Each exception is scoped to one CVE, justified in the file and has an expiry date: after it the exception stops applying and the gate fails again, so it cannot be forgotten. Current: CVE-2026-136270 (glibc `libc6` in Microsoft chiseled base image, fix not published yet; no shell, no setuid programs, non-root user) and six nginx CVEs in the web image (nginx.org build pinned by the base image, `apk upgrade` cannot update it; mail, resolver, TLS and HTTP/2 unused), all expire 2026-12-27, decision of Patricio on 2026-12-13. Remove it when the base image is rebuilt.
**ES:** El gate de imágenes lee `.trivyignore`. Cada excepción es de un solo CVE, está justificada en el archivo y vence: pasada la fecha deja de aplicar y el gate vuelve a fallar. Vigentes: CVE-2026-136270 (glibc en la base chiseled de Microsoft) y seis CVE de nginx en la imagen Web (compilación de nginx.org fijada por la base, apk upgrade no la actualiza; no se usan mail, resolver, TLS ni HTTP/2), vencen el 2026-12-27, decisión de Patricio del 2026-12-13. Se quita cuando se reconstruya la base.

**EN:** Not verified locally: antivirus TLS interception blocks Trivy's database download on this machine (see `docs/runbook.md`), so the exception was first exercised by the CI of the pull request.
**ES:** No verificado en local: el antivirus intercepta el TLS y Trivy no puede bajar su base de datos; la excepción se probó recién en el CI del pull request.

## Run it / Correrlo

```powershell
tools/delivery/cluster.ps1                                   # create the cluster / crear el clúster
tools/delivery/build-images.ps1 -Version 0.13.0
tools/delivery/deploy.ps1 -Env dev -Version 0.13.0 -AcceptEula
tools/delivery/rollback.ps1 -Env dev
tools/delivery/cluster.ps1 -Down                             # delete everything / borrar todo
```

If antivirus intercepts TLS to the local API server, set `FARO_KUBE_VIA_DOCKER=1` (kubectl and helm run inside the kind network; see `docs/runbook.md`). On the self-hosted runner it comes from the repository variable `FARO_KUBE_VIA_DOCKER` (value `1`), read by `cd.yml`; the runner machine here needs it.
