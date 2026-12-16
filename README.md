# Faro

Multi-tenant SaaS platform for coworking operators, built step by step as a learning and portfolio project on .NET 10.

Each tenant is an operating company (for example the fictional "Nido Cowork") with one or more locations. Its members book desks, offices and meeting rooms; the operator invoices, controls access and measures occupancy. All data is synthetic.

## Problem

- Avoid double bookings.
- Charge correctly: plans, overage, cancellations.
- Give visibility into occupancy.
- Automate communications.

## Scope

In scope across all releases: tenants and locations, space catalog, availability and bookings, pricing and plans, invoicing and simulated payments, notifications, identity and per-tenant permissions, observability, cloud deployment and an AI assistant.

Out of scope on purpose: real payments, real tax integrations, physical access control, a native mobile app, full accounting.

## Current state: roadmap step 9, Billing as a service with messaging (v0.9)

Faro is one deployable API built from three modules (`Faro.Tenants`, `Faro.Bookings`, `Faro.Notifications`) plus, since v0.9, a separate Billing service (`Faro.Billing`, invoices and payments, own process and database). Until v0.8 it was four modules in one process: `Faro.Tenants`, `Faro.Bookings`, `Faro.Billing` (draft invoices, skeleton) and `Faro.Notifications` (notices, skeleton), plus `Faro.SharedKernel` and `Faro.Bookings.Contracts` (events). Use cases go through MediatR; modules talk through events; `Faro.Architecture.Tests` fails the build on a forbidden reference. Diagrams: [docs/architecture.md](docs/architecture.md). Decisions: ADR-003 to ADR-006.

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
    H --> S[MediatR request<br/>handler in a module]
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
| 6 | SQL Server, EF Core, tenant isolation, no double booking under concurrency, Redis cache |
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
src/Faro.Web                  Angular front end (v0.5.1)
tests/Faro.Domain.Tests       xUnit v3 + Shouldly: rules of every module
tests/Faro.Architecture.Tests Layer and module rules (NetArchTest)
tests/Faro.Api.Tests          HTTP tests (WebApplicationFactory, Testcontainers)
docs/                    ADRs, design notes, AI workflow
services/Faro.Billing.Service  Billing process: consumer, HTTP, own database, simulated provider
tools/servicebus         Service Bus emulator (Docker) and dead-letter script (tools/dead-letters.ps1)
```

## Identity and security (step 10) / Identidad y seguridad

Keycloak local: `KC_ADMIN_PASSWORD=<your-choice>` then `docker compose -f tools/keycloak/docker-compose.yml up -d` (http://localhost:8180, realm `faro`, synthetic users ana/olga/tomas/beto in `tools/keycloak/make-realm.mjs`). Details: `docs/adr/ADR-011-identity-and-api-security.md`, `docs/threat-model.md`, `docs/owasp-api-top10.md`. Calls to the API need `Authorization: Bearer <token>`. / Keycloak local: ver comando arriba; las llamadas a la API necesitan token Bearer.

## Requirements

.NET 10 SDK. Tests run with the Microsoft Testing Platform runner (configured in `global.json`).

## Project premises

Mandatory for every session, human or AI (full text in `AGENTS.md`): bilingual docs (English and Spanish); spec and code kept consistent; tool access via `access.local.md` (git-ignored) and CLI logins; branch + pull request for every change; repeated work becomes versioned skills (`.claude/skills/`, `docs/skills.md`); stale docs/code are tagged (`Status:`, `DEPRECATED`) and indexed in `docs/INDEX.md`.

## Resumen en español

Faro es una plataforma SaaS multi-tenant para operadores de coworking, construida paso a paso sobre .NET 10 como proyecto de aprendizaje y portfolio. Estado actual: Facturación como servicio con mensajería (paso 9, v0.9): confirmar una reserva dispara una saga de pago (outbox, Azure Service Bus, inbox, idempotencia, mensajes muertos con reproceso) y sobrevive a matar al consumidor tras cobrar con un solo cobro. Antes, monolito modular (paso 8, v0.8): cuatro módulos (Tenants, Reservas, Facturación y Notificaciones, estos dos como esqueleto) que se comunican por eventos, casos de uso con MediatR y fronteras verificadas por tests de arquitectura (`docs/architecture.md`, ADR-003 a ADR-006); API REST con OpenAPI, validación, Problem Details, versionado, rate limiting e idempotencia sobre SQL Server y Redis. Convenciones y diagrama del recorrido de una request en `docs/api-guidelines.md`. Para correr los tests: `dotnet test`; para levantarla: `dotnet run --project src/Faro.Api`.

Premisas obligatorias para toda sesión (texto completo en `AGENTS.md`): documentación en inglés y español; spec y código consistentes; accesos por `access.local.md` (ignorado por git) y login de cada CLI; rama y pull request para cada cambio; el trabajo repetitivo se convierte en skills versionados (`.claude/skills/`, `docs/skills.md`); lo viejo se marca (`Status:`, `DEPRECATED`) y se indexa en `docs/INDEX.md`.

## Working with AI / Trabajo con IA

See `AGENTS.md` (any model), `CLAUDE.md` (Claude Code), `docs/local-llm.md` and `docs/ai-workflow.md`.
