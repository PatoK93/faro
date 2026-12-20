# Faro

Multi-tenant SaaS platform for coworking operators, built step by step as a learning and portfolio project on .NET 10.

Each tenant is an operating company (for example the fictional "Nido Cowork") with one or more locations. Its members book desks, offices and meeting rooms; the operator invoices, controls access and measures occupancy. All data is synthetic.

## Highlights: applied AI / Lo destacado: IA aplicada

**EN:** The AI work comes first because it is what a reviewer usually wants to see. Details, measurements and failures: [docs/ai.md](docs/ai.md). Numbers and how to verify each: [docs/achievements.md](docs/achievements.md). Write-up: [docs/writing/evaluating-a-rag.md](docs/writing/evaluating-a-rag.md).
**ES:** La IA va primero porque es lo que suele querer ver quien revisa. Detalle, mediciones y fallas en [docs/ai.md](docs/ai.md); números y cómo verificarlos en [docs/achievements.md](docs/achievements.md); texto técnico en [docs/writing/evaluating-a-rag.md](docs/writing/evaluating-a-rag.md).

| Release | What / Qué | Evidence / Evidencia |
|---|---|---|
| v0.15.2 (steps 15, 15B, 15C) | Support assistant with RAG and citations, pgvector, Python service `faro-ai`, booking agent with human approval (LangGraph), MCP server in the API, tracing and cost per run / Asistente con RAG, servicio Python, agente con aprobación humana, MCP, trazas y costo | 40 labeled eval cases, 95% in the last real run, judge validated against human labels; a worse prompt breaks the build ([docs/ai.md](docs/ai.md), [ADR-016](docs/adr/ADR-016-ai-assistant.md) to [ADR-018](docs/adr/ADR-018-agent-evals-mcp.md)) |
| v0.16 (step 16) | Second AI provider (Amazon Bedrock) behind the same interface, run locally / Segundo proveedor de IA detrás de la misma interfaz | [ADR-019](docs/adr/ADR-019-aws-local-sqs-terraform-bedrock.md), [docs/azure-vs-aws.md](docs/azure-vs-aws.md) |
| v0.33 (gaps steps 20 to 26) | Web Vitals budget in both fronts (UC-237), browser telemetry in React (FE-35) and React in Helm, kind, cd.yml and smoke (UC-238), own Roslyn analyzer FARO001 (time only through TimeProvider, UC-239), source-generated JSON metadata for the JSON columns (UC-240); lab step-26 with a generator, an analyzer with code fix and Native AOT against JIT / presupuesto de Web Vitals en los dos fronts, telemetría del navegador en React, React en Helm, kind, cd.yml y smoke, analizador propio FARO001, JSON generado y lab con generador, analizador y Native AOT contra JIT | [ADR-043](docs/adr/ADR-043-analyzer-source-generators-vitals.md) |
| v0.32 (gaps steps 15B to 19) | faro-ai streams the validated answer as Server-Sent Events (UC-235) and joins the Bicep (UC-236, not deployed); labs for Python AI (Ragas, prompt caching, LoRA, notebooks) and AWS on Floci (Lambda, API Gateway, SNS, alarm, Cognito); docs for AI code review, estimation, mentoring, system design with LLMs, technical discovery, RFC template, client post-mortem and confidentiality / faro-ai emite la respuesta validada como SSE y entra al Bicep; labs de IA con Python y de AWS en Floci; docs de revisión de IA, estimación, mentoría, diseño con LLM, discovery, RFC, post-mortem y confidencialidad | [ADR-042](docs/adr/ADR-042-validated-answer-streaming.md) |
| v0.30 (gaps steps 10, 11 and 12) | Platform operator role `PlatformAdmin` (a TenantAdmin of any tenant could create tenants and replay dead letters until now), cross-tenant tenant list with counts, audit line per call; BFF with cookies, containers from the inside and Azure services (Bicep, never deployed) as labs / Rol de operador de plataforma, listado de tenants con conteos y auditoría; BFF, contenedores por dentro y servicios de Azure como labs | [ADR-038](docs/adr/ADR-038-platform-role.md), [ADR-039](docs/adr/ADR-039-bff-cookies-stay-in-the-lab.md), [docs/threat-model.md](docs/threat-model.md) |
| v0.29 (gaps steps 7, 8 and 9) | Own mediator (MediatR out), domain events raised by the Booking aggregate, CQRS read model of the bookings feed, credit note for a refunded cancellation (BR-52), Respawn and test data builders in the tests; labs for AutoFixture, vertical slices, Service Bus sessions, RabbitMQ, Kafka, MassTransit and change data capture / Mediador propio (sin MediatR), eventos de dominio del agregado Booking, modelo de lectura CQRS del listado, nota de crédito por cancelación con reembolso (BR-52), Respawn y builders de datos en las pruebas; labs de AutoFixture, vertical slices, sesiones de Service Bus, RabbitMQ, Kafka, MassTransit y captura de cambios | [ADR-034](docs/adr/ADR-034-own-mediator.md), [ADR-035](docs/adr/ADR-035-aggregate-domain-events.md), [ADR-036](docs/adr/ADR-036-cqrs-read-model.md), [ADR-037](docs/adr/ADR-037-credit-note.md) |
| v0.28 (gaps step 6) | SQL Server row-level security as a second tenant layer, set by an EF Core interceptor (jobs mark themselves cross-tenant), slow-command log; lab with Dapper, views, procedures, triggers, parameter sniffing, expand-contract / Seguridad por fila de SQL Server como segunda capa de tenant fijada por un interceptor de EF, log de comandos lentos; lab con Dapper, vistas, procedimientos, triggers, parameter sniffing y expandir-contraer | [ADR-033](docs/adr/ADR-033-row-level-security-and-ef-interceptors.md) |
| v0.26 (gaps steps 4 and 5) | Bookings by keyset cursor with Cargar más in both fronts, Redis output cache of the catalog reads, Idempotency-Key endpoint filter, GC of the API measured in a 256 MiB container (no change needed); labs for the GC, mapping, options, gRPC and GraphQL / Reservas por cursor con Cargar más en los dos fronts, caché de salida del catálogo en Redis, filtro de Idempotency-Key, GC de la API medido en contenedor de 256 MiB (sin cambios); labs de GC, mapeo, opciones, gRPC y GraphQL | [ADR-030](docs/adr/ADR-030-api-gaps-step-5.md), [ADR-031](docs/adr/ADR-031-gc-configuration-in-containers.md) |
| v0.25 (step 25) | Architecture and extended AI: YARP gateway in front of the API with Polly circuit breakers, Hangfire for scheduled work, Aspire for local development, an agent built with Microsoft Agent Framework that operates Faro through MCP / Arquitectura e IA ampliada: gateway YARP con Polly, Hangfire, Aspire y un agente que opera Faro por MCP | [ADR-023](docs/adr/ADR-023-gateway-yarp-resilience.md) to [ADR-028](docs/adr/ADR-028-multitenant-isolation-models.md), [docs/proposals/](docs/proposals/) |
| v0.24 (step 24) | Data for a .NET backend: Faro publishes `BookingStatusChanged` events through the outbox; the separate project `faro-analytics` (Airflow, dbt, PostgreSQL, Metabase) turns them into a dimensional model with data-quality tests / Datos: eventos de reservas por el outbox y proyecto aparte `faro-analytics` | [ADR-022](docs/adr/ADR-022-analytics-events-outbox.md), [docs/analytics-events.md](docs/analytics-events.md) |
| v0.23 (step 23) | Front: TypeScript, modern Angular and React: second front `web-react/` over the same API, comparison note / Front: segundo front en React, nota de comparación | [ADR-021](docs/adr/ADR-021-react-second-front.md), [docs/front-angular-vs-react.md](docs/front-angular-vs-react.md) |
| v0.22 (step 22) | DevOps and platform: Argo CD, Kustomize, error budget, runbooks, cost per tenant, Checkov and OPA / DevOps y plataforma | [ADR-020](docs/adr/ADR-020-gitops-platform.md), [docs/ops](docs/ops/README.md) |
| Step 17 (docs) | AI assistant design for 1,000 concurrent customers, with monthly cost and degradation plan / Diseño del asistente para 1.000 clientes simultáneos | [docs/system-design-ai.md](docs/system-design-ai.md) |
| Step 18 (docs + lab) | Client cases and a CSV/SFTP bridge with RAG over client documents / Casos de cliente y puente CSV/SFTP con RAG | [docs/client-cases/](docs/client-cases/README.md) |

## Problem

- Avoid double bookings.
- Charge correctly: plans, overage, cancellations.
- Give visibility into occupancy.
- Automate communications.

## Scope

In scope across all releases: tenants and locations, space catalog, availability and bookings, pricing and plans, invoicing and simulated payments, notifications, identity and per-tenant permissions, observability, cloud deployment and an AI assistant.

Out of scope on purpose: real payments, real tax integrations, physical access control, a native mobile app, full accounting.

## Current state: v0.29 (roadmap step 25 delivered; gaps steps 4, 5, 5B, 6, 7, 8 and 9 applied) / Estado actual

**EN:** Faro is a modular monolith API (`Faro.Tenants`, `Faro.Bookings`, `Faro.Notifications`, plus the `Faro.Billing` library) with a separate Billing service (own process and database, saga with outbox and idempotency), an Angular 22 front end (`src/Faro.Web`) and a Python AI service (`services/ai`, `faro-ai`: RAG with citations, booking agent with human approval, MCP). It runs in containers (Compose, kind + Helm), is delivered by GitHub Actions to dev and prod, is observed with OpenTelemetry and a local Grafana stack, and has a second cloud written and run locally (AWS on Floci; Azure as Bicep, never deployed: no paid cloud). Use cases go through MediatR; modules talk through events; `Faro.Architecture.Tests` fails the build on a forbidden reference. Steps 17 to 19 are documents only; steps 20 to 22 add testing, applied security and DevOps (Argo CD, runbooks, policies as code; see [docs/ops](docs/ops/README.md)): [system design](docs/system-design.md), [client cases](docs/client-cases/README.md), [achievements](docs/achievements.md). What is left for the owner by hand: [docs/todo-patricio.md](docs/todo-patricio.md). Map of every document: [docs/INDEX.md](docs/INDEX.md); decisions: [docs/adr/](docs/adr/).
**ES:** Monolito modular con servicio de Facturación aparte (saga con outbox e idempotencia), front Angular 22 y servicio Python de IA (`faro-ai`). Corre en contenedores (Compose, kind + Helm), se entrega con GitHub Actions a dev y prod, se observa con OpenTelemetry y Grafana local, y tiene una segunda nube escrita y corrida en local (AWS en Floci; Azure como Bicep, sin desplegar). Los pasos 17 a 19 son solo documentos. Lo que queda a mano del dueño: [docs/todo-patricio.md](docs/todo-patricio.md).

The sections below keep how the first layers work (modules, HTTP API, front end, payment saga). / Las secciones de abajo conservan cómo funcionan las primeras capas.

### Modules and HTTP API (steps 2 to 8) / Módulos y API HTTP

Each module has a pure `Domain/` folder (no database, no web layer). Together they implement the booking rules BR-01 to BR-12 plus tenant isolation (BR-40 to BR-42) and the booking lifecycle (Pending, Confirmed, CheckedIn, Completed, Expired, Cancelled, NoShow).

`src/Faro.Api` (v0.5) exposes it over HTTP: tenants, locations, spaces, members and bookings (create, confirm, check-in, cancel, list). OpenAPI at `/openapi/v1.json`, validation, Problem Details, URL versioning, structured logging, rate limiting, idempotent booking creation and a background task that expires unconfirmed bookings. Data lives in memory until step 6. Conventions and status codes: [docs/api-guidelines.md](docs/api-guidelines.md). Try it with `src/Faro.Api/faro.http`.

Request journey / Recorrido de una request:

```mermaid
flowchart LR
    C[Client] --> K[Kestrel]
    K --> CO[Correlation id + log scope]
    CO --> EX[Exception handler<br/>errors to Problem Details]
    EX --> RL[Rate limiter<br/>429 when over the limit]
    RL --> RT[Routing<br/>api/v1/tenants/...]
    RT --> VB[Model binding +<br/>validation: 400]
    VB --> H[Endpoint handler]
    H --> S[Mediator request<br/>handler in a module]
    S --> D[BookingScheduler<br/>domain rules BR-xx]
    D --> ST[FaroDbContext scoped<br/>SQL Server]
```

Prices every booking (plans, promo codes, peak, included hours, VAT: see [docs/design-notes.md](docs/design-notes.md)). Covers UC-10 (catalog with edit, logical delete and filters), UC-11 (availability), UC-12 (create, confirm, cancel with refund, tenant cancellation policy), UC-13 (expiry task) and UC-14 (bookings by member, status and date).

Refunds follow BR-30 to BR-34 (first matching rule wins) and three no-shows in 30 days block a member (BR-31). Not yet: a real database, authentication.

`src/Faro.Web` (v0.5.1, step 5B) is the Angular 22 front: spaces with filters, availability by day, new booking with the price breakdown and API errors on screen, and my bookings with cancellation and refund notice (UC-20 to UC-23). It uses a client generated from the OpenAPI document with NSwag. Decisions: [docs/adr/ADR-001-angular-front.md](docs/adr/ADR-001-angular-front.md). Run and test details: [src/Faro.Web/README.md](src/Faro.Web/README.md).

Run both locally (API with synthetic seed data, Scalar UI at `/scalar`):

```powershell
dotnet test
dotnet run --project src/Faro.Api          # http://localhost:5080/scalar (API reference), /openapi/v1.json
cd src/Faro.Web; npm install; npm start   # http://localhost:4200
cd web-react; npm install; npm run dev   # http://localhost:4300 (second front, step 23 / segundo front)
```

### Step 9: payment saga and the failure it survives / Paso 9: saga de pago y la falla que sobrevive

Confirming a booking no longer confirms at once: the API answers `202`, writes a charge request to its outbox and a separate service (`services/Faro.Billing.Service`, own database `FaroBilling`) charges the simulated provider and replies through Azure Service Bus queues. The booking becomes Confirmed (with an invoice number) or Cancelled if the payment is rejected or never answers. Design: [ADR-007](docs/adr/ADR-007-billing-as-a-service.md) to [ADR-010](docs/adr/ADR-010-message-versioning-and-resilience.md), diagrams in [docs/architecture.md](docs/architecture.md).

**The failure scenario / El escenario de falla.** The Billing consumer dies right after the provider charged and before the invoice is saved. The message comes back, the same payment key goes to the provider and the same charge returns: **one charge, one invoice, booking Confirmed**. Evidence (all green; `dotnet test`):

| Scenario / Escenario | Test | Result / Resultado |
|---|---|---|
| Consumer killed after the charge / Consumidor muerto tras cobrar | `PaymentSagaTests.Killing_the_Billing_consumer_after_the_charge_converges_to_one_charge_and_a_confirmed_booking` | 1 charge |
| Same crash, idempotency key ignored / Misma caída sin clave | `ReliabilityTests.Without_the_idempotency_key_the_same_crash_charges_twice_so_the_failure_test_detects_it` | 2 charges: the test can fail / la prueba puede fallar |
| Response lost after charging / Respuesta perdida | `PaymentSagaTests.A_lost_response_after_the_provider_charged_...` | 1 charge |
| Declined, no answer, late approval / Rechazo, sin respuesta, aprobación tardía | `PaymentSagaTests` | cancelled and released; refund on late approval |
| Duplicate messages / Mensajes repetidos | `PaymentSagaTests.Duplicate_commands_are_absorbed_...` | no double effect |
| Broker down / Broker caído | `PaymentSagaTests.With_the_broker_down_...` | accepted; goes out when it returns |
| Dead-letter and replay / Mensajes muertos y reproceso | `ReliabilityTests` | dead-lettered after 5 deliveries; replay completes the saga |
| Billing down / Facturación caída | `ReliabilityTests.Billing_down_gives_a_503_...` | 503 + Retry-After; circuit opens |
| Same guarantees on the real emulator / En el emulador real | `RealBrokerTests` (opt-in) | pass |

Real broker (free, local; EULA accepted by the developer): `docker compose -f tools/servicebus/docker-compose.yml up -d` with `ACCEPT_EULA=Y` and `SB_SQL_PASSWORD` set in your shell, then `FARO_TEST_SERVICEBUS="Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;"` before `dotnet test`. Dead letters: `tools/dead-letters.ps1`. Fictional provider rules by cents of the amount: `.13` declined, `.14` charged but response lost, `.15` never answers.

Run it all locally / Todo local: emulator (above), then `dotnet run --project services/Faro.Billing.Service` (5090), `dotnet run --project src/Faro.Api` (5080) and the front.

## Release map

Each release matches a step of the learning roadmap.

| Roadmap step | Adds |
|---|---|
| 2 | Pure domain library: tenants, locations, spaces, bookings, rules BR-01 to BR-12 |
| 3 | Pricing and cancellation with a justified pattern (BR-20 to BR-33) |
| 5 | REST API: OpenAPI, validation, Problem Details, versioning, rate limiting |
| 5B | Angular front end with four screens and a generated client (delivered, v0.5.1) |
| 6 | SQL Server + EF Core, tenant isolation, no double booking, Redis cache (delivered, v0.6; [ADR-002](docs/adr/ADR-002-persistence-and-double-booking.md), [queries](docs/queries.md)) |
| 7 | Unit, integration (Testcontainers) and architecture tests, coverage gate, mutation testing (delivered, v0.7; [strategy](docs/testing-strategy.md)) |
| 8 | Modular monolith, ADRs, C4 diagrams (delivered, v0.8; [architecture](docs/architecture.md)) |
| 9 | Invoicing as a service, Service Bus, outbox, saga, idempotency (delivered, v0.9; [ADR-007 to ADR-010](docs/adr/ADR-008-payment-saga.md)) |
| 10 | OIDC + PKCE, per-role and per-tenant permissions, threat model |
| 11 | Containers and Kubernetes (delivered, v0.11; [ADR-012](docs/adr/ADR-012-containers-and-kubernetes.md), [runbook](docs/runbook.md)) |
| 12 | Azure with Bicep, managed identities, Entra ID, feature flag; validated and run on emulators, not deployed (delivered, v0.12; [ADR-013](docs/adr/ADR-013-azure-iac.md), [costs](docs/costs.md)) |
| 13 | CI/CD end to end on GitHub Actions: CI, CD to dev and prod with approval, local kind, Trivy gate, DORA (delivered, v0.13; [ADR-014](docs/adr/ADR-014-cicd.md), [delivery](docs/delivery.md)) |
| 14 | Observability: OpenTelemetry logs, metrics and traces, local Grafana stack, SLOs with burn-rate alerts, k6, postmortem (delivered, v0.14; [ADR-015](docs/adr/ADR-015-observability.md), [observability](docs/observability.md)) |
| 15, 15B, 15C | AI assistant with RAG, Python service (`faro-ai`), booking agent with human approval (LangGraph), MCP server in the API, evals that stop the merge, model traces (v0.15.2) |
| 16 | AWS as a second cloud, run locally on Floci: SQS transport (Service Bus becomes SQS by configuration), Terraform (queues, IAM, network without NAT, RDS, ECS Fargate), Amazon Bedrock provider in `faro-ai`, Azure/AWS equivalence table (v0.16) |


## Repository layout

```
src/Faro.SharedKernel         Ids, TimeInterval, DomainException, shared exceptions
src/Faro.Tenants              Module: tenants, locations, spaces, plans, members (Domain + Application)
src/Faro.Bookings             Module: bookings, pricing, refunds, availability (Domain + Application)
src/Faro.Bookings.Contracts   Public events of Bookings (BookingConfirmed, BookingCancelled)
src/Faro.Billing              Module library: invoices and payment handlers (hosted by services/Faro.Billing.Service)
src/Faro.Billing.Contracts    Messages and queue names between Bookings and Billing
src/Faro.Messaging            Outbox, inbox, Service Bus and in-memory transports, dead-letter admin
src/Faro.Notifications        Module: notices (skeleton)
src/Faro.Api                  Host: ASP.NET Core minimal API, EF Core mapping, migrations
src/Faro.Web                  Angular 22 front end
tests/Faro.Domain.Tests       xUnit v3 + Shouldly: rules of every module
tests/Faro.Architecture.Tests Layer and module rules (NetArchTest)
tests/Faro.Api.Tests          HTTP tests (WebApplicationFactory, Testcontainers)
docs/                    ADRs, design notes, AI, system design, client cases, achievements (map: docs/INDEX.md)
services/Faro.Billing.Service  Billing process: consumer, HTTP, own database, simulated provider
tools/servicebus         Service Bus emulator (Docker) and dead-letter script (tools/dead-letters.ps1)
services/ai              faro-ai: Python service (FastAPI, pgvector, LangGraph, MCP client), evals in tests/evals
deploy/                  Compose, Dockerfiles, kind + Helm, Bicep (never deployed), Terraform (run on Floci)
```

## Identity and security (step 10) / Identidad y seguridad

Keycloak local: `KC_ADMIN_PASSWORD=<your-choice>` then `docker compose -f tools/keycloak/docker-compose.yml up -d` (http://localhost:8180, realm `faro`, synthetic users ana/olga/tomas/beto in `tools/keycloak/make-realm.mjs`). Details: `docs/adr/ADR-011-identity-and-api-security.md`, `docs/threat-model.md`, `docs/owasp-api-top10.md`. Calls to the API need `Authorization: Bearer <token>`. / Keycloak local: ver comando arriba; las llamadas a la API necesitan token Bearer.

## Requirements

.NET 10 SDK. Tests run with the Microsoft Testing Platform runner (configured in `global.json`).

## Project premises

Mandatory for every session, human or AI (full text in `AGENTS.md`): bilingual docs (English and Spanish); spec and code kept consistent; tool access via `access.local.md` (git-ignored) and CLI logins; branch + pull request for every change; repeated work becomes versioned skills (`.claude/skills/`, `docs/skills.md`); stale docs/code are tagged (`Status:`, `DEPRECATED`) and indexed in `docs/INDEX.md`.

## Resumen en español

Faro es una plataforma SaaS multi-tenant para operadores de coworking, construida paso a paso sobre .NET 10 como proyecto de aprendizaje y portfolio. Estado actual: v0.24, paso 24 entregado (ver arriba; eventos de analytics en `docs/analytics-events.md` y proyecto hermano `faro-analytics`): monolito modular con Facturación como servicio (saga de pago con outbox, inbox e idempotencia), dos fronts (Angular 22 y React 19 en `web-react/`), asistente de IA con RAG y agente con aprobación humana (`docs/ai.md`), contenedores, CI/CD, observabilidad y segunda nube en local. Los pasos 17 a 19 son documentos (`docs/system-design.md`, `docs/client-cases/`, `docs/achievements.md`). Decisiones en `docs/adr/`, mapa de documentos en `docs/INDEX.md`. Para correr los tests: `dotnet test`; para levantarla: `dotnet run --project src/Faro.Api`.

Premisas obligatorias para toda sesión (texto completo en `AGENTS.md`): documentación en inglés y español; spec y código consistentes; accesos por `access.local.md` (ignorado por git) y login de cada CLI; rama y pull request para cada cambio; el trabajo repetitivo se convierte en skills versionados (`.claude/skills/`, `docs/skills.md`); lo viejo se marca (`Status:`, `DEPRECATED`) y se indexa en `docs/INDEX.md`.

## Working with AI / Trabajo con IA

See `AGENTS.md` (any model), `CLAUDE.md` (Claude Code), `docs/local-llm.md` and `docs/ai-workflow.md`.
