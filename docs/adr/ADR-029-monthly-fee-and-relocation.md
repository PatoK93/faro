# ADR-029: Maintenance relocation and the monthly plan fee / Reubicación por mantenimiento y cuota mensual del plan

Status: current

**Context / Contexto.** EN: Gaps step 3 (OOP and design) found two rules the spec named but never defined: what happens to bookings of a space that goes under maintenance (BR-07) and the monthly fee of a plan (BR-50 monthly). Patricio chose to define and build both (2026-12-18). **ES:** el paso 3 de gaps encontró dos reglas nombradas en la spec pero nunca definidas; Patricio decidió definirlas y construirlas.

**Decision / Decisión.**
1. **EN (Patricio):** maintenance has no period; it lasts until staff end it. Starting it flags (`NeedsRelocation`) the active, not-yet-started bookings of the space; ending it clears the flags. **ES:** sin período; las reservas sin empezar quedan marcadas.
2. **EN:** relocation is a staff decision, one booking at a time, to a space of the same type and location with capacity and free (cleaning buffer included, lock order space then member, ADR-002). Time, price and payment do not change. The other exit is the operator cancel with reason Maintenance (BR-33, full refund). **ES:** decisión del personal, mismo tipo y sede; horario, precio y pago no cambian.
3. **EN (Patricio):** the monthly fee is the plan price plus VAT, nothing else: included-hours overage is already in each booking invoice. Billed at the start of the UTC month by the Hangfire job `issue-monthly-fees` (ADR-024), no proration, skipped for suspended tenants. **ES:** cuota = precio del plan más IVA; el excedente ya va en cada factura de reserva.
4. **EN:** the fee is an `Invoice` of kind `MonthlyFee` in Billing (same numbering, same provider, same BR-54 idempotency) with a unique index per (tenant, member, period). The command lives in Bookings because plans and members are read there; it reaches Billing through the outbox like any charge. No reply goes back: the fee has no booking to confirm. **ES:** una factura de tipo cuota mensual en Facturación; el comando vive en Bookings y llega por el outbox.
5. **EN:** a rejected fee stays `Voided` without a number (BR-51). UC-216 charges it again: the invoice returns to Draft with a new payment key derived from the attempt number, so the provider sees a new charge while a repeated message of the same attempt never charges twice. **ES:** el reintento usa una clave nueva por intento.
6. **EN:** both fronts get staff screens (`/mantenimiento`, `/cuotas`, FE-32 and FE-33) with the same labels and test ids, visible only to Operator and TenantAdmin (FE-13). **ES:** pantallas del personal en los dos fronts.

**Alternatives not taken / No tomadas.** Automatic relocation (hides a decision that changes the room a member planned for); a maintenance period (more state, nobody asked); billing overage in the monthly fee (double charge); a separate Billing job (Billing does not know plans).

**Consequences / Consecuencias.** One migration per database (`BookingRelocation`, `MonthlyFeeInvoices`); a nullable `BookingId` in invoices; `ListBookings` gained `needsRelocation` (last parameter, so the generated clients only append). **ES:** una migración por base (`BookingRelocation`, `MonthlyFeeInvoices`); `BookingId` pasa a ser anulable en las facturas; `ListBookings` ganó `needsRelocation` como último parámetro, así los clientes generados solo agregan.
