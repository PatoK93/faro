# ADR-000: Why this domain and this scope

Status: accepted. Date: 2026-12-05.

## Context

Faro is the main deliverable of a roadmap from Senior .NET to Tech Lead / Architect. It needs a domain that is easy to explain, rich enough in rules to justify design patterns, and able to grow through every roadmap stage: concurrency, multi-tenancy, messaging, security, cloud and AI.

## Decision

Build a multi-tenant SaaS for coworking operators.

- Real enough business rules: opening hours, capacities, price by time slot, cancellation policies, memberships, invoicing and taxes.
- Natural concurrency problem (no double booking) for the data and messaging steps.
- Natural multi-tenant isolation requirement for the security steps.
- Natural fit for an AI assistant over tenant policies (RAG, agent with human approval).
- Fictional domain and synthetic data only: no real companies or people.

Out of scope on purpose: real payments, real tax integrations, physical access control, a native mobile app, full accounting.

## Consequences

- The system is built incrementally, one release per roadmap step; each release only uses what the roadmap has already taught.
- Scope changes are logged in the spec; architecture decisions get their own ADR.
- Pricing and refunds (BR-20 to BR-34) are deliberately deferred until the pattern chapter of the roadmap.
