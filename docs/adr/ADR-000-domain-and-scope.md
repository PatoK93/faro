# ADR-000: Why this domain and this scope / Por qué este dominio y este alcance

Status / Estado: accepted / aceptado. Date / Fecha: 2026-12-05.

## Context / Contexto

**EN:** Faro is the main deliverable of a roadmap from Senior .NET to Tech Lead / Architect. It needs a domain that is easy to explain, rich enough in rules to justify design patterns, and able to grow through every roadmap stage: concurrency, multi-tenancy, messaging, security, cloud and AI.

**ES:** Faro es el entregable principal de un roadmap de Senior .NET a Tech Lead / Arquitecto. Necesita un dominio fácil de explicar, con reglas suficientes para justificar patrones de diseño, y que pueda crecer en cada etapa del roadmap: concurrencia, multi-tenancy, mensajería, seguridad, nube e IA.

## Decision / Decisión

**EN:** Build a multi-tenant SaaS for coworking operators.

- Real enough business rules: opening hours, capacities, price by time slot, cancellation policies, memberships, invoicing and taxes.
- Natural concurrency problem (no double booking) for the data and messaging steps.
- Natural multi-tenant isolation requirement for the security steps.
- Natural fit for an AI assistant over tenant policies (RAG, agent with human approval).
- Fictional domain and synthetic data only: no real companies or people.

Out of scope on purpose: real payments, real tax integrations, physical access control, a native mobile app, full accounting.

**ES:** Construir un SaaS multi-tenant para operadores de coworking.

- Reglas de negocio suficientemente reales: horarios, capacidades, precio por franja, políticas de cancelación, membresías, facturación e impuestos.
- Problema natural de concurrencia (sin doble reserva) para los pasos de datos y mensajería.
- Requisito natural de aislamiento multi-tenant para los pasos de seguridad.
- Encaje natural con un asistente de IA sobre las políticas del tenant (RAG, agente con aprobación humana).
- Dominio ficticio y solo datos sintéticos: sin empresas ni personas reales.

Fuera de alcance a propósito: pagos reales, integraciones fiscales reales, control de acceso físico, app móvil nativa, contabilidad completa.

## Consequences / Consecuencias

**EN:**
- The system is built incrementally, one release per roadmap step; each release only uses what the roadmap has already taught.
- Scope changes are logged in the spec; architecture decisions get their own ADR.
- Pricing and refunds (BR-20 to BR-34) are deliberately deferred until the pattern chapter of the roadmap.

**ES:**
- El sistema se construye de forma incremental, un release por paso del roadmap; cada release usa solo lo que el roadmap ya enseñó.
- Los cambios de alcance se anotan en la spec; las decisiones de arquitectura tienen su propio ADR.
- Precios y reembolsos (BR-20 a BR-34) se postergan a propósito hasta el capítulo de patrones del roadmap.
