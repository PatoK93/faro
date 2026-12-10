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

## Current state: roadmap step 8, modular monolith (v0.8)

Faro is one deployable API built from four modules, each its own project: `Faro.Tenants`, `Faro.Bookings`, `Faro.Billing` (draft invoices, skeleton) and `Faro.Notifications` (notices, skeleton), plus `Faro.SharedKernel` and `Faro.Bookings.Contracts` (events). Use cases go through MediatR; modules talk through events; `Faro.Architecture.Tests` fails the build on a forbidden reference. Diagrams: [docs/architecture.md](docs/architecture.md). Decisions: ADR-003 to ADR-006.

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
| 9 | Invoicing as a service, Service Bus, outbox, saga, idempotency |
| 10 | OIDC + PKCE, per-role and per-tenant permissions, threat model |
| 11 to 14 | Containers, Azure with Bicep, full pipeline, observability and SLOs |
| 15, 15B, 15C | AI assistant with RAG, Python services, agent with human approval and evals |
| 16 | One service on AWS with Terraform and Bedrock |


## Repository layout

```
src/Faro.SharedKernel         Ids, TimeInterval, DomainException, shared exceptions
src/Faro.Tenants              Module: tenants, locations, spaces, plans, members (Domain + Application)
src/Faro.Bookings             Module: bookings, pricing, refunds, availability (Domain + Application)
src/Faro.Bookings.Contracts   Public events of Bookings (BookingConfirmed, BookingCancelled)
src/Faro.Billing              Module: draft invoices (skeleton)
src/Faro.Notifications        Module: notices (skeleton)
src/Faro.Api                  Host: ASP.NET Core minimal API, EF Core mapping, migrations
src/Faro.Web                  Angular front end (v0.5.1)
tests/Faro.Domain.Tests       xUnit v3 + Shouldly: rules of every module
tests/Faro.Architecture.Tests Layer and module rules (NetArchTest)
tests/Faro.Api.Tests          HTTP tests (WebApplicationFactory, Testcontainers)
docs/                    ADRs, design notes, AI workflow
services/                Python AI services (later)
```

## Requirements

.NET 10 SDK. Tests run with the Microsoft Testing Platform runner (configured in `global.json`).

## Project premises

Mandatory for every session, human or AI (full text in `AGENTS.md`): bilingual docs (English and Spanish); spec and code kept consistent; tool access via `access.local.md` (git-ignored) and CLI logins; branch + pull request for every change; repeated work becomes versioned skills (`.claude/skills/`, `docs/skills.md`); stale docs/code are tagged (`Status:`, `DEPRECATED`) and indexed in `docs/INDEX.md`.

## Resumen en español

Faro es una plataforma SaaS multi-tenant para operadores de coworking, construida paso a paso sobre .NET 10 como proyecto de aprendizaje y portfolio. Estado actual: monolito modular (paso 8, v0.8): cuatro módulos (Tenants, Reservas, Facturación y Notificaciones, estos dos como esqueleto) que se comunican por eventos, casos de uso con MediatR y fronteras verificadas por tests de arquitectura (`docs/architecture.md`, ADR-003 a ADR-006); API REST con OpenAPI, validación, Problem Details, versionado, rate limiting e idempotencia sobre SQL Server y Redis. Convenciones y diagrama del recorrido de una request en `docs/api-guidelines.md`. Para correr los tests: `dotnet test`; para levantarla: `dotnet run --project src/Faro.Api`.

Premisas obligatorias para toda sesión (texto completo en `AGENTS.md`): documentación en inglés y español; spec y código consistentes; accesos por `access.local.md` (ignorado por git) y login de cada CLI; rama y pull request para cada cambio; el trabajo repetitivo se convierte en skills versionados (`.claude/skills/`, `docs/skills.md`); lo viejo se marca (`Status:`, `DEPRECATED`) y se indexa en `docs/INDEX.md`.

## Working with AI / Trabajo con IA

See `AGENTS.md` (any model), `CLAUDE.md` (Claude Code), `docs/local-llm.md` and `docs/ai-workflow.md`.
