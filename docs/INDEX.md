# Docs index / Índice de docs

Status: current

**EN:** Read this first. Open only `current` files you need; skip `superseded` and `archived` unless asked. Update this table whenever a doc is added, superseded or archived.

**ES:** Leer esto primero. Abrir solo los archivos `current` que hagan falta; saltear `superseded` y `archived` salvo pedido. Actualizar esta tabla al agregar, reemplazar o archivar un doc.

## Tags / Etiquetas

| Where / Dónde | Tag / Etiqueta | Meaning / Significado |
|---|---|---|
| Docs (line 3) | `Status: current` | Valid, read when relevant. / Vigente, leer si aplica. |
| Docs | `Status: superseded → <path> (since <step/date>)` | Replaced; read the target instead. / Reemplazado; leer el destino. |
| Docs | `Status: archived` | History only; lives in `docs/archive/`. / Solo historia; vive en `docs/archive/`. |
| Code / Código | `[Obsolete]` + `DEPRECATED(<step> → <replacement>)` | Do not use or extend; grep `DEPRECATED`. / No usar ni extender; buscar `DEPRECATED`. |

## Files / Archivos

| File / Archivo | Status | Summary / Resumen |
|---|---|---|
| `AGENTS.md` | current | Mandatory premises for any model or tool. / Premisas obligatorias para cualquier modelo o herramienta. |
| `CLAUDE.md` | current | Imports `AGENTS.md`; Claude Code specifics. / Importa `AGENTS.md`; lo propio de Claude Code. |
| `docs/local-llm.md` | current | Using Ollama / LM Studio models with these premises. / Usar modelos de Ollama / LM Studio con estas premisas. |
| `.clinerules/`, `.continue/` | current | Rules, workflows/prompts and MCP for Cline and Continue (wrappers of `.claude/`). / Reglas, workflows/prompts y MCP para Cline y Continue (envoltorios de `.claude/`). |
| `tools/claude-local.ps1` | current | Launcher: Claude Code on a local model, session only. / Lanzador: Claude Code con modelo local, solo esa sesión. |
| `.claude/agents/` | current | Project subagents (`faro-spec-reviewer`). / Subagentes del proyecto. |
| `README.md` | current | Project overview, release map. / Resumen y mapa de releases. |
| `docs/INDEX.md` | current | This index. / Este índice. |
| `docs/adr/ADR-000-domain-and-scope.md` | current | Why this domain and scope. / Por qué este dominio y alcance. |
| `docs/adr/ADR-002-persistence-and-double-booking.md` | current | SQL Server, EF Core, tenant filter, no double booking (UPDLOCK + SERIALIZABLE), Redis cache (step 6). / SQL Server, EF Core, filtro por tenant, sin doble reserva, caché Redis (paso 6). |
| `docs/queries.md` | current | Five report queries with plan and reads before/after; N+1, isolation levels, deadlock, cache (step 6). / Cinco consultas con plan y lecturas antes/después; N+1, aislamiento, deadlock, caché (paso 6). |
| `docs/testing-strategy.md` | current | What is tested at each level, Testcontainers, coverage gate, Stryker log, what is not tested (step 7). / Qué se prueba en cada nivel, Testcontainers, cobertura, Stryker, qué no se prueba (paso 7). |
| `docs/testing-ai-generated.md` | current | How AI-written tests are reviewed and the step 20 log (UC-166). / Cómo se revisan las pruebas escritas con IA (paso 20). |
| `docs/architecture.md` | current | C4 diagrams (context, containers, components, sequence) and context map of the modular monolith (step 8). / Diagramas C4 y mapa de contextos del monolito modular (paso 8). |
| `docs/adr/ADR-003-modular-monolith.md`, `ADR-004-mediator.md`, `ADR-005-domain-vs-integration-events.md`, `ADR-006-cqrs-when-not.md` | current | One project per module, MediatR, events between modules, CQRS level 1 (step 8). / Un proyecto por módulo, MediatR, eventos entre módulos, CQRS nivel 1 (paso 8). |
| `docs/adr/ADR-007-billing-as-a-service.md`, `ADR-008-payment-saga.md`, `ADR-009-outbox-inbox-idempotency.md`, `ADR-010-message-versioning-and-resilience.md` | current | Billing as a service, payment saga, outbox/inbox/idempotency, versioning and resilience (step 9). / Facturación como servicio, saga de pago, outbox/inbox/idempotencia, versionado y resiliencia (paso 9). |
| `docs/adr/ADR-001-angular-front.md` | current | Angular front, NSwag client, CORS, Scalar, seed and test layers (step 5B). / Front Angular, cliente NSwag, CORS, Scalar, semilla y capas de prueba (paso 5B). |
| `src/Faro.Web/README.md`, `src/Faro.Web/CLAUDE.md` | current | How to run and test the front; Angular best practices for AI (Angular CLI generated). / Cómo correr y probar el front; buenas prácticas de Angular para la IA. |
| `docs/threat-model.md`, `docs/owasp-api-top10.md`, `docs/adr/ADR-011-identity-and-api-security.md` | current | STRIDE threat model with compliance notes, OWASP API Top 10 answered with tests, identity decision (step 10). / Modelo de amenazas STRIDE con cumplimiento, OWASP API Top 10 respondido con pruebas, decisión de identidad (paso 10). |
| `docs/security/` | current | Step 21: STRIDE of the whole system, own pentest report with findings and fixes, supply chain (SBOM, signing), ASVS checklist, control table. / STRIDE del sistema completo, informe de pentest propio, cadena de suministro, lista ASVS y tabla de controles. |
| `docs/runbook.md`, `docs/adr/ADR-012-containers-and-kubernetes.md` | current | Run Faro in Docker Compose and kind, measured requests/limits, rolling update under load, three provoked failures, pod replacement step by step; decisions of step 11. / Faro en Compose y kind, requests y limits medidos, rolling update bajo carga, tres fallas provocadas; decisiones del paso 11. |
| `docs/api-guidelines.md` | current | REST API conventions with their why, request journey, status codes (step 5). / Convenciones de la API REST con su porqué, recorrido de una request, códigos de estado (paso 5). |
| `docs/design-notes.md` | current | Design decisions with discarded alternatives: pricing pipeline and refund rules (step 3). / Decisiones de diseño con alternativas descartadas: pipeline de precios y reglas de reembolso (paso 3). |
| `docs/domain-notes.md` | current | Spec gaps and assumptions (steps 2, 3, 5 and 5B). / Huecos y supuestos de la spec (pasos 2, 3, 5 y 5B). |
| `docs/ai-workflow.md` | current | Method for working with AI. / Método de trabajo con IA. |
| `docs/access.md` | current | How to handle tool access. / Manejo de accesos. |
| `docs/access.template.md` | current | Template for `access.local.md`. / Plantilla de `access.local.md`. |
| `docs/bootstrap.md` | current | New account or PC: what lives where and how to say "Levantá Faro". / Cuenta o PC nueva: qué vive dónde y cómo pedir "Levantá Faro". |
| `docs/skills.md` | current | Project skills list. / Lista de skills. |
| `private/` (not in git / fuera de git) | current | Local spec and roadmap copies + `SYNC.md` + `GAPS.md` (topics outside the roadmap / temas fuera del roadmap) + `PUESTOS.md` (job titles to search / puestos a buscar) + `market-2026-12-08/` (stage 4 market data / datos de mercado de la etapa 4). / Copias locales de spec y roadmap + `SYNC.md`. |
| `docs/archive/` | archived | Old material; do not read by default. / Material viejo; no leer por defecto. |
| `docs/adr/ADR-013-azure-iac.md`, `docs/costs.md`, `deploy/bicep/README.md` | current | Azure as Bicep without deploying (no credit), managed identities, Entra ID, feature flag, what is not verified; estimated monthly cost; validate and destroy commands (step 12). / Azure como Bicep sin desplegar (sin crédito), identidades administradas, Entra ID, feature flag, qué no se verificó; costo mensual estimado; comandos de validar y destruir (paso 12). |
| `docs/delivery.md`, `docs/adr/ADR-014-cicd.md` | current | CI/CD end to end (GitHub Actions, mirrored in Azure Pipelines), delivery scripts, rollback, DORA, what was not verified |
| `docs/ai.md`, `docs/adr/ADR-016-ai-assistant.md`, `docs/adr/ADR-017-faro-ai-python.md`, `docs/adr/ADR-018-agent-evals-mcp.md`, `services/ai/README.md` | current | Support assistant: RAG with citations, pgvector, providers behind IChatClient, prompt-injection defenses, evaluation |
| `docs/observability.md`, `docs/adr/ADR-015-observability.md`, `docs/postmortems/` | current | Logs, metrics and traces (OpenTelemetry), local Grafana stack, SLOs and burn-rate alerts, k6, postmortem |
| `docs/adr/ADR-019-aws-local-sqs-terraform-bedrock.md`, `docs/azure-vs-aws.md`, `deploy/terraform/README.md` | current | AWS as a second cloud run locally on Floci: SQS transport, Terraform (queues, IAM, network without NAT, RDS, ECS Fargate), Bedrock provider, Azure/AWS equivalence table, what was not verified (step 16). / AWS como segunda nube en local con Floci: transporte SQS, Terraform, proveedor Bedrock, tabla de equivalencias, qué no se verificó (paso 16). |
| `docs/ops/`, `docs/adr/ADR-020-gitops-platform.md`, `deploy/gitops/README.md`, `deploy/policy/` | current | Step 22: Argo CD (GitOps), Kustomize, SLO budget policy, on-call, runbooks, game-day post-mortem, cost per tenant, Well-Architected, Checkov and OPA. / Paso 22: GitOps, política de presupuesto, guardia, runbooks, post-mortem, costo por tenant, Well-Architected, Checkov y OPA. |
| `web-react/README.md`, `docs/front-angular-vs-react.md`, `docs/adr/ADR-021-react-second-front.md` | current | Step 23: second front in React (Vite, same API, same Keycloak client, same screens and test ids), comparison with Angular in state, lifecycle and tests, Angular audit. / Paso 23: segundo front en React, comparación con Angular en estado, ciclo de vida y pruebas, auditoría de Angular. |
| `docs/analytics-events.md`, `docs/adr/ADR-022-analytics-events-outbox.md` | current | Step 24: `BookingStatusChanged` v1 on `analytics.events` through the outbox, the contract with `../faro-analytics` and the ELT decision. / Paso 24: el evento, el contrato con faro-analytics y la decisión ELT. |
| `docs/adr/ADR-023` to `ADR-028`, `docs/proposals/`, `docs/rfc/RFC-002-booking-slice-extraction.md`, `src/Faro.Gateway/`, `src/Faro.AppHost/`, `services/faro-agent/` | current | Step 25: YARP gateway and Polly (023), Hangfire (024), Aspire dev only (025), Agent Framework as MCP client (026), event sourcing only in the lab (027), multi-tenant isolation models (028); example technical proposal with estimate, RFC, technical roadmap, code review that teaches. / Paso 25: gateway, Hangfire, Aspire, agente, propuestas. |
| `docs/adr/ADR-029-monthly-fee-and-relocation.md`, `src/Faro.Bookings/Application/RelocationHandlers.cs`, `MonthlyFeeHandlers.cs`, `src/Faro.Web/src/app/features/staff/`, `web-react/src/features/staff/`, runbook section 9 | current | Gaps step 3: maintenance, relocation (BR-07, BR-57), monthly plan fee and retry (BR-58, UC-216), staff screens in both fronts. / Paso 3 de gaps. |
| `docs/adr/ADR-030-api-gaps-step-5.md`, `src/Faro.Bookings/Application/BookingFeed.cs`, `src/Faro.Api/Services/OutputCaching.cs`, `src/Faro.Api/Infrastructure/IdempotencyKeyFilter.cs`, runbook section 10 | current | Gaps step 5: bookings by cursor (UC-218, FE-34), Idempotency-Key filter (UC-219), Redis output cache of the catalog (UC-220); what goes to the lab. / Paso 5 de gaps: reservas por cursor, filtro de Idempotency-Key, caché de salida del catálogo; qué va al lab. |
| `docs/adr/ADR-031-gc-configuration-in-containers.md` | current | Gaps step 4: GC of the API measured under the 256 MiB limit (workstation vs server vs non-concurrent), what the container tells the GC, decision: no change. / Paso 4 de gaps: GC de la API medido con el límite de 256 MiB; decisión: sin cambios. |
| `docs/adr/ADR-032-synthetic-bulk-seed-and-playwright-node-26.md`, `src/Faro.Api/Services/BulkSeeder.cs` | current | Gaps step 5B: optional Bogus bulk seed (`Seed:BulkMembers`), Playwright 1.66.1 on Node 26, what 5B already had in Faro and what was left out on purpose. / Paso 5B de gaps: semilla masiva opcional con Bogus, Playwright en Node 26, lo que Faro ya tenía y lo que quedó afuera. |
| `docs/adr/ADR-033-row-level-security-and-ef-interceptors.md`, `src/Faro.Api/Data/TenantSessionInterceptor.cs`, `SlowCommandInterceptor.cs`, runbook section 11 | current | Gaps step 6: SQL Server row-level security as a second tenant layer set by an EF interceptor, `UseCrossTenant` for jobs, slow-command log (UC-222, UC-223); Dapper and the rest go to the lab. / Paso 6 de gaps: seguridad por fila de SQL Server como segunda capa, marca entre-tenants para jobs, log de comandos lentos; Dapper y lo demás van al lab. |
| `tools/hooks/premise-guard.mjs`, `tools/hooks/premise-guard.test.mjs`, `.claude/agents/faro-premise-auditor.md` | current | Premise 25: permanent guard (hooks) and mandatory auditor agent. / Premisa 25: guardián permanente y agente auditor obligatorio. |
| `docs/tech-debt.md` | current | Register of technical debt and open items across steps, for the end-of-project sweep / Registro de deuda técnica y puntos abiertos |
| `deploy/docker/extra-ca/README.md` | current | Optional root CA for image builds behind an HTTPS-inspecting antivirus or proxy (step 12). / CA raíz opcional para construir imágenes detrás de un antivirus o proxy que inspecciona HTTPS (paso 12). |
| `docs/system-design.md`, `docs/rfc/RFC-001-billing-real-psp.md`, `docs/system-design-ai.md` | current | Step 17 (no code): Faro system design with load numbers, failure modes, 10x/100x and video script; RFC on a real payment provider for Billing (draft); AI assistant design for 1,000 concurrent customers with monthly cost and degradation plan. / Paso 17: diseño de sistema con números, RFC de proveedor de pagos real (borrador) y diseño del asistente de IA con costo y degradación. |
| `docs/client-cases/` | current | Step 18 (no Faro code): 3 simulated client cases (discovery, 3-day prototype in lab `step-18-client-bridge`, delivery and operations), one-pager template, hard-client script and 4-point evaluation. / Paso 18: tres casos de cliente simulados, plantilla de alcance, guion del cliente difícil y evaluación. |
| `docs/achievements.md`, `docs/writing/evaluating-a-rag.md` | current | Step 19 (no Faro code): numbers with where to verify them, for CV and interviews; English draft «what I learned evaluating a RAG» for Patricio to review and publish. / Paso 19: logros con números y dónde verificarlos; borrador en inglés para que Patricio revise y publique. |
| `docs/todo-patricio.md` | current | Hands-on items of the owner from steps 7 to 19, considered done by his order. / Tareas a mano del dueño de los pasos 7 a 19, dadas por hechas por orden suya. |
