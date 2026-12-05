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

## Current state: roadmap step 2, pure domain library

`src/Faro.Domain` is a plain class library with no database and no web layer. It implements the booking rules BR-01 to BR-12 plus tenant isolation (BR-40 to BR-42) and the booking lifecycle (Pending, Confirmed, CheckedIn, Completed, Expired, Cancelled, NoShow).

Not yet: pricing (BR-20 to BR-28) and refunds (BR-30 to BR-34), which arrive with the next release.

```powershell
dotnet test
```

## Release map

Each release matches a step of the learning roadmap.

| Roadmap step | Adds |
|---|---|
| 2 | Pure domain library: tenants, locations, spaces, bookings, rules BR-01 to BR-12 |
| 3 | Pricing and cancellation with a justified pattern (BR-20 to BR-33) |
| 5 | REST API: OpenAPI, validation, Problem Details, versioning, rate limiting |
| 5B | Angular front end with four screens and a generated client |
| 6 | SQL Server, EF Core, tenant isolation, no double booking under concurrency, Redis cache |
| 7 | Unit, integration and architecture tests in CI |
| 8 | Modular monolith, ADRs, C4 diagrams |
| 9 | Invoicing as a service, Service Bus, outbox, saga, idempotency |
| 10 | OIDC + PKCE, per-role and per-tenant permissions, threat model |
| 11 to 14 | Containers, Azure with Bicep, full pipeline, observability and SLOs |
| 15, 15B, 15C | AI assistant with RAG, Python services, agent with human approval and evals |
| 16 | One service on AWS with Terraform and Bedrock |


## Repository layout

```
src/Faro.Domain          Pure domain library
tests/Faro.Domain.Tests  xUnit v3 + Shouldly
docs/                    ADRs, design notes, AI workflow
services/                Python AI services (later)
```

## Requirements

.NET 10 SDK. Tests run with the Microsoft Testing Platform runner (configured in `global.json`).

## Working with AI

See `CLAUDE.md` and `docs/ai-workflow.md`.
