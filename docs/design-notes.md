# Design notes / Notas de diseño

Status: current

**EN:** Design decisions of the domain with the alternatives discarded and what would make us change. Architecture-level decisions go to `docs/adr/`. Approved by Patricio on 2026-12-08.
**ES:** Decisiones de diseño del dominio con las alternativas descartadas y qué nos haría cambiar. Las decisiones de arquitectura van en `docs/adr/`. Aprobadas por Patricio el 2026-12-08.

## 1. Pricing: a pipeline of steps / Precios: un pipeline de pasos

**EN:** Rules BR-20 to BR-28 are a chain with a fixed order (BR-25): base, peak surcharge, included hours, discount (plan or promo code), VAT, rounding. Each rule is an `IPricingStep` that reads and updates a shared `PricingContext` and adds its own line to the breakdown; `PriceCalculator` runs the steps in order. Code: `src/Faro.Domain/PriceCalculator.cs`, tests: `tests/Faro.Domain.Tests/PricingTests.cs`.

**ES:** Las reglas BR-20 a BR-28 son una cadena con orden fijo (BR-25): base, recargo pico, horas incluidas, descuento (plan o código), IVA, redondeo. Cada regla es un `IPricingStep` que lee y actualiza un `PricingContext` compartido y agrega su propia línea al desglose; `PriceCalculator` corre los pasos en orden.

| Alternative / Alternativa | Why discarded / Por qué se descartó |
|---|---|
| Strategy per rule / Strategy por regla | Picks one behavior by context; the price needs all rules chained, so the order and the breakdown would be built by hand outside the strategies. / Elige un comportamiento por contexto; el precio necesita todas las reglas encadenadas, así que el orden y el desglose quedarían armados a mano fuera de las estrategias. |
| Decorator | Hides the order inside the nesting and makes a per-step breakdown awkward. / Esconde el orden en el anidado y complica el desglose por paso. |
| One method / Un solo método | Violates open/closed: every new rule edits the same method; tests of one rule drag the others. / Rompe abierto/cerrado: cada regla nueva edita el mismo método; probar una regla arrastra a las otras. |

**What would make us change / Qué nos haría cambiar:** if rules became tenant-configurable at runtime (stored in the database), steps would become data (a rule table) instead of classes; if two rules needed to interleave, we would revisit the fixed order. / Si las reglas pasaran a ser configurables por tenant en tiempo de ejecución, los pasos serían datos (una tabla de reglas) y no clases; si dos reglas tuvieran que intercalarse, se revisaría el orden fijo.

### Pricing decisions / Decisiones de precios

| Topic / Tema | Decision / Decisión |
|---|---|
| Purity / Pureza | The calculator takes a `PricingInput` with everything resolved (rate, zone, VAT, discounts, remaining included hours): no entities, no I/O. `BookingScheduler.Create` builds it and stores the `PriceBreakdown` in the booking (UC-01). / El calculador recibe un `PricingInput` ya resuelto: sin entidades ni E/S. `BookingScheduler.Create` lo arma y guarda el `PriceBreakdown` en la reserva (UC-01). |
| Peak / Pico (BR-21) | Per 30-minute slot: a slot is peak when it starts Monday to Friday between 10:00 and 16:00 local time of the location; the 20% applies only to peak slots. / Por franja de 30 minutos: es pico si empieza de lunes a viernes entre 10:00 y 16:00 hora local de la sede; el 20% se aplica solo a las franjas pico. |
| Included hours / Horas incluidas (BR-23) | Meeting rooms only, covering the earliest slots of the booking. Hours used in the month come from the member's bookings (Pending not expired, Confirmed, CheckedIn, Completed, NoShow count; Cancelled and Expired give them back), measured by the booking start in the local calendar month. / Solo salas de reunión, cubriendo las primeras franjas de la reserva. Las horas usadas del mes salen de las reservas del miembro (cuentan Pendiente vigente, Confirmada, Check-in, Completada y No-show; Cancelada y Vencida las devuelven), medidas por el inicio de la reserva en el mes calendario local. |
| Discount / Descuento (BR-22, BR-24) | Plan or promo code, never both: the greater applies, the plan on a tie. Applies to the slots not covered by included hours. / Plan o código, nunca ambos: se aplica el mayor, el plan si empatan. Se aplica a las franjas no cubiertas por horas incluidas. |
| Promo code | Belongs to the tenant, case-insensitive, with validity window and usage cap. Validated when the booking is created; the use is counted when it is confirmed (and confirming fails if the cap was reached meanwhile). / Pertenece al tenant, sin distinguir mayúsculas, con vigencia y tope de usos. Se valida al crear la reserva; el uso se cuenta al confirmarla (y confirmar falla si el tope se alcanzó mientras tanto). |
| Rounding / Redondeo (BR-26) | Every step keeps full precision. The total is the banker's rounding (to even) of net plus VAT, applied once; the difference is a `Rounding` line, so lines add up exactly to the total (UC-02). / Cada paso conserva toda la precisión. El total es el redondeo bancario (al par) de neto más IVA, una sola vez; la diferencia es una línea `Rounding`, así las líneas suman exactamente el total (UC-02). |
| VAT and currency / IVA y moneda (BR-27, BR-28) | The tenant's currency, no conversion. Prices are reported without VAT (`NetAmount`) and the total includes it. / La moneda del tenant, sin conversión. Los precios se informan sin IVA (`NetAmount`) y el total lo incluye. |
| Monthly plan fee / Cuota del plan | Not part of the booking price; it belongs to invoicing (release 0.9 of the spec). / No forma parte del precio de la reserva; es de la facturación (release 0.9 de la spec). |

## 2. Cancellation and refunds / Cancelación y reembolsos

**EN:** Refund is an ordered list of `IRefundRule`; the first rule that applies decides (`RefundPolicy`). Order: operator cancels (BR-33), Pending booking (BR-34), no-show (BR-30), plan free cancellation (BR-32), time tiers of the tenant policy (BR-30, always decides, so it goes last). Each decision carries the rule id and an explanation, so it can be audited. Unlike pricing (which accumulates steps), here the rules compete, so the pattern is "first match wins". **ES:** El reembolso es una lista ordenada de `IRefundRule`; decide la primera que aplica (`RefundPolicy`). Orden: cancela el operador (BR-33), reserva Pendiente (BR-34), no-show (BR-30), cancelación gratuita del plan (BR-32), tramos de tiempo de la política del tenant (BR-30, siempre decide, por eso va última). Cada decisión lleva el id de la regla y una explicación, para poder auditarla. A diferencia del precio (que acumula pasos), acá las reglas compiten: el patrón es "gana la primera que aplica".

| Alternative / Alternativa | Why not / Por qué no |
|---|---|
| Strategy per kind of cancellation / Strategy por tipo de cancelación | The rules mix who cancels, status, plan and time; one strategy per case multiplies classes. / Las reglas mezclan quién cancela, estado, plan y tiempo; una strategy por caso multiplica clases. |
| One big `if`/`switch` / Un `if`/`switch` grande | Precedence is hidden and each new rule edits the same method. / La precedencia queda oculta y cada regla nueva toca el mismo método. |
| Constants in code / Constantes en el código | The tiers belong to the tenant (`CancellationPolicy`), not to the code. / Los tramos son del tenant (`CancellationPolicy`), no del código. |

**EN:** What would change it: a rule that must combine with another (accumulate) instead of competing would need the pricing pipeline style. **ES:** Qué lo cambiaría: una regla que deba combinarse con otra (acumular) en vez de competir pediría el estilo pipeline del precio.

### Cancellation decisions / Decisiones de cancelación

| Topic / Tema | Decision / Decisión |
|---|---|
| Base / Base | The refund is a rate over the booking total (VAT included), banker's rounding applied once. / El reembolso es un porcentaje sobre el total de la reserva (con IVA), redondeo bancario una vez. |
| Boundaries / Límites | Literal: more than 24 h = 100%; from 2 h up to 24 h (both included) = 50%; under 2 h = 0%. / Literal: más de 24 h = 100%; de 2 h a 24 h (ambos incluidos) = 50%; menos de 2 h = 0%. |
| Dedicado (BR-32) | 100% up to its free hours (4 h); closer than that the normal tiers apply. / 100% hasta sus horas gratis (4 h); más cerca rigen los tramos normales. |
| Block (BR-31) | Rolling 30-day window; 3rd no-show blocks 7 days; reception unblocks with a reason on record and the counted no-shows are cleared. / Ventana móvil de 30 días; el 3.er no-show bloquea 7 días; recepción levanta con motivo registrado y se limpian los no-shows contados. |
| API | `initiator` (Member or Operator) and `operatorReason` in the cancel body until identity arrives (step 10); `GET .../refund-preview` quotes without cancelling. / `initiator` (Member u Operator) y `operatorReason` en el cuerpo del cancel hasta que llegue la identidad (paso 10); `GET .../refund-preview` cotiza sin cancelar. |
