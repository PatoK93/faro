# RFC-001: Real payment provider and 100x scale for Billing / Proveedor de pagos real y escala 100x para Facturación

Status: current (Draft, decision pending / borrador, decisión pendiente)

Author / Autor: Patricio (with Claude) · Date / Fecha: 2026-12-16 · Step / Paso: 17 · Reviewers / Revisores: to assign / a asignar · Related: ADR-007, ADR-008, ADR-009, ADR-010, BR-53, UC-63, `docs/system-design.md` section 5.

## 1. Summary / Resumen

**EN:** Replace the simulated payment provider inside `Faro.Billing.Service` (BR-53) with a real one behind a port, and make Billing hold 100x today's load (77 charges/s at peak, see system design) without losing or duplicating a charge.
**ES:** Reemplazar el proveedor simulado dentro de Facturación por uno real detrás de un puerto, y que Facturación aguante 100x la carga (77 cobros/s en el pico) sin perder ni duplicar un cobro.

## 2. Problem and why now / Problema y por qué ahora

**EN:** The simulation never rate-limits, never sends webhooks late or twice, never disagrees with our records. A real provider does all of that. Today's saga (UC-63) is proven against a fake; its guarantees at the real edge are unverified. Cost of not deciding: the first real tenant finds the gaps in production.
**ES:** La simulación nunca limita tasa, nunca manda webhooks tarde o repetidos, nunca discrepa con nuestros registros. Uno real sí. La saga está probada contra un falso; sus garantías en el borde real no están verificadas.

## 3. Goals and non-goals / Objetivos y no objetivos

| Goals / Objetivos | Non-goals / No objetivos |
|---|---|
| One charge per payment key, also under retries and webhook duplicates (NFR-05) / Un cobro por clave | Choosing the provider (open question 1) / Elegir proveedor |
| Faro never stores or sees card data (tokens only) / Faro nunca ve datos de tarjeta | Multi-currency settlement beyond ARS and USD (Tenant currency) |
| Daily reconciliation provider vs `FaroBilling` / Conciliación diaria | Credit notes (BR-52, still out) / Notas de crédito |
| A noisy tenant cannot starve the others / Un tenant ruidoso no frena a los demás | Real call in this step: **no code, no spend** (premises 16 and 17) |

## 4. Proposal / Propuesta

1. **Port and adapter.** The port `IPaymentProvider` already exists (`src/Faro.Billing/Application/IBillingDb.cs`) with `SimulatedPaymentProvider` as its adapter; add a `Real<Provider>` adapter chosen by configuration (same pattern as ADR-017 and ADR-019) and widen the port only if refund or get-by-key are missing. Contract tests run against both.
2. **Idempotency end to end.** The payment key already travels (UC-63); send it as the provider's idempotency key and store the provider's reference next to it before replying.
3. **Webhooks through the inbox.** Provider events enter an HTTP endpoint that verifies the signature, writes to the existing inbox (ADR-009) and returns 2xx fast; handlers are idempotent and tolerate out-of-order events (state machine: pending, approved, declined, refunded, chargeback).
4. **Backpressure.** Per-tenant concurrency limit (bulkhead) and a global rate limiter below the provider's quota; retries with exponential backoff and jitter; circuit breaker as in ADR-010. Command queue partitioned by tenant (SQS FIFO message group or Service Bus session) so ordering holds per tenant, not globally.
5. **Reconciliation.** Daily job lists provider charges and compares with invoices; differences go to a review table and an alert, never auto-fixed.
6. **PCI scope.** Hosted fields or redirect from the provider: the card number never reaches Faro (smallest scope, SAQ A). Needs front work: a new screen state, a new FE and test.
7. **Rollout.** Shadow mode (call provider's sandbox, compare with simulation), then one pilot tenant, then everyone; kill switch by feature flag back to `Simulated`.

## 5. Numbers / Números

| | Today (1x) | 100x |
|---|---|---|
| Charges/s at peak | 0.8 | 77 |
| Messages/s (Billing) | 5 | 460 |
| Reconciliation rows/day | 5,000 | 500,000 |

**EN:** 77 charges/s needs the provider's quota to be at least that per account; many providers publish lower default limits, so the limiter (item 4) and a quota request are part of the plan. If the quota is the cap, queue depth and user-visible latency grow instead of failures (the saga already times out and cancels, BR-53).
**ES:** 77 cobros/s exigen una cuota del proveedor al menos igual; si la cuota es el tope, crece la cola y la latencia visible, no las fallas.

## 6. Alternatives / Alternativas

| Option | Why not / Por qué no |
|---|---|
| A. Synchronous provider call inside the booking request | Couples bookings availability to the provider; ADR-007 exists to avoid this. |
| B. Keep the simulation | Safe and free, but the guarantees stay unproven at the real edge; fine until a real tenant. **Valid default if no real tenant is planned.** |
| C. Ledger / event sourcing for money | Strong audit but high cost and learning curve; revisit if reconciliation shows frequent differences. |
| D. Provider-hosted subscription billing | Moves logic out of Faro; loses BR-53 control of the saga. |

## 7. Risks and mitigations / Riesgos

| Risk | Mitigation |
|---|---|
| Duplicate or reordered webhooks | Inbox + state machine + tests with replayed events |
| Quota lower than 77/s | Limiter, quota request, queue depth alert |
| Provider outage | Breaker, saga timeout (BR-53), kill switch |
| Reconciliation drift | Daily job, alert, manual review table |
| Compliance misunderstanding | Hosted fields only; validate with the responsible area (legal, tax, payments) before any real use |

## 8. Success metrics / Métricas de éxito

0 duplicate charges (reconciliation), saga success p95 < 10 s at 1x, reconciliation differences < 0.1 % of charges, kill-switch drill under 5 minutes.

## 9. Open questions / Preguntas abiertas

1. Which provider? (not evaluated; depends on the target market and its fees; verify current terms).
2. Is there a real tenant planned? If not, option B is the decision.
3. Who owns reconciliation review?
4. Local equivalent for tests: provider sandbox or a contract-faithful fake container (premise 16).

## 10. Decision requested / Decisión pedida

**EN:** Approve the direction (port + inbox webhooks + limiter + reconciliation) and the rollout, or choose option B. If approved, the work is split into steps with its own spec (back and front), ADR and tests.
**ES:** Aprobar la dirección y el despliegue gradual, o elegir la opción B. Si se aprueba, se parte en pasos con su spec (back y front), ADR y pruebas.
