# PROP-001: Technical proposal, Cowork Norte modernization / Propuesta técnica, modernización de Cowork Norte

Status: current

**EN:** Example proposal for a fictional client (synthetic data, step 25, UC-207). It shows the shape Patricio defends in a pre-sales call: problem, options, estimate as a range, assumptions, risks and what to cut if the budget is smaller.
**ES:** Propuesta de ejemplo para un cliente ficticio (datos sintéticos, paso 25, UC-207). Muestra la forma que Patricio defiende en una preventa: problema, opciones, estimación en rango, supuestos, riesgos y qué recortar si el presupuesto es menor.

## 1. Problem / Problema

**EN:** Cowork Norte runs 6 locations on a 2014 ASP.NET Web Forms app (.NET Framework 4.8, one SQL Server, no tests). Releases take a weekend, double bookings happen about twice a month, and nobody dares to touch the pricing code. They want online booking for members within 6 months.
**ES:** Cowork Norte opera 6 sedes con una app Web Forms de 2014 (.NET Framework 4.8, un SQL Server, sin tests). Cada release lleva un fin de semana, hay doble reserva unas dos veces al mes y nadie se anima a tocar los precios. Quieren reserva en línea para miembros en 6 meses.

## 2. Options and trade-offs / Opciones y trade-offs

| Option / Opción | What / Qué | Cost of being wrong / Costo de equivocarse |
|---|---|---|
| A. Rewrite / Reescribir | New system, switch on a date. / Sistema nuevo, corte en una fecha. | Highest: 9 to 12 months with no value delivered, and the old rules are only in the old code. / Máximo: 9 a 12 meses sin valor entregado; las reglas viejas solo están en el código viejo. |
| **B. Strangler (recommended) / Strangler (recomendada)** | Put a gateway (YARP) in front; move one capability at a time (availability, then booking, then pricing) to .NET 10 behind the same URLs; the old app shrinks. / Gateway (YARP) adelante; mover una capacidad por vez (disponibilidad, reserva, precios) a .NET 10 bajo las mismas URL; la app vieja se achica. | Medium: each slice is reversible by a route change. / Medio: cada tajada se revierte cambiando una ruta. |
| C. Patch only / Solo parchear | Fix double booking in place. / Arreglar la doble reserva en el lugar. | Low now, high later: the 6-month goal is not met. / Bajo hoy, alto después: no se cumple la meta de 6 meses. |

**EN:** B because the double booking is the pain that pays for the project, and it is fixed in slice 2 with a unique constraint and a transaction, not by rewriting everything. See `dotnet-labs/labs/stage4-architecture/strangler` for the technique and `docs/adr/ADR-023-gateway-yarp-resilience.md` for the gateway.
**ES:** B porque la doble reserva es el dolor que justifica el proyecto, y se arregla en la tajada 2 con una restricción única y una transacción, sin reescribir todo.

## 3. Plan and estimate / Plan y estimación

Estimate in ideal days for one senior and one mid developer; range = optimistic to pessimistic (three-point, `(o + 4m + p) / 6` for the expected value). / Estimación en días ideales para un senior y un semi senior; rango = optimista a pesimista.

| Slice / Tajada | Content / Contenido | Days / Días (o-m-p) | Expected / Esperado |
|---|---|---|---|
| 0. Safety net / Red de seguridad | Characterization tests over the old app, gateway in front, CI, staging. / Tests de caracterización, gateway adelante, CI, staging. | 8-12-20 | 13 |
| 1. Availability (read) / Disponibilidad (lectura) | New read endpoint, same URL, compared against the old one for 2 weeks. / Endpoint nuevo, misma URL, comparado 2 semanas. | 6-10-16 | 10 |
| 2. Booking (write) / Reserva (escritura) | Booking with no double booking, idempotency, outbox. / Reserva sin doble reserva, idempotencia, outbox. | 12-18-30 | 19 |
| 3. Pricing / Precios | Pricing rules as tested domain code. / Reglas de precio como dominio probado. | 8-14-26 | 15 |
| 4. Member front / Front de miembros | Online booking screen. / Pantalla de reserva en línea. | 10-15-24 | 16 |
| 5. Cut-over and retire / Corte y retiro | Move traffic, retire Web Forms pages. / Mover tráfico, retirar páginas Web Forms. | 5-8-14 | 9 |
| **Total** | | **49-77-130** | **~82 days / días** |

**EN:** About 82 ideal days expected, 49 to 130 as the honest range. With two people and a 70% focus factor that is about 4.5 to 5 months. Anything below 60 days is not an estimate of this scope, it is a wish.
**ES:** Unos 82 días ideales esperados, de 49 a 130 como rango honesto. Con dos personas y 70% de foco son unos 4,5 a 5 meses.

## 4. Assumptions / Supuestos

1. **EN:** The pricing rules can be recovered from code and two people who know them (2 half-days per week). **ES:** las reglas de precio se recuperan del código y de dos personas que las conocen.
2. **EN:** One staging environment and read access to a copy of production data with personal data masked. **ES:** un staging y una copia de producción con datos personales enmascarados.
3. **EN:** Authentication stays as is until slice 4; then Keycloak or the client's identity provider. **ES:** la autenticación no cambia hasta la tajada 4.
4. **EN:** The client names one decision maker who answers within 2 working days. **ES:** el cliente nombra a quien decide y responde en 2 días hábiles.

## 5. Risks / Riesgos

| Risk / Riesgo | Likelihood / Prob. | Impact / Impacto | Answer / Respuesta |
|---|---|---|---|
| Hidden rules in Web Forms code-behind / Reglas ocultas en el code-behind | High / Alta | High / Alto | Characterization tests first (slice 0); compare old and new for 2 weeks (slice 1). / Tests de caracterización primero; comparar viejo y nuevo 2 semanas. |
| Slice 3 grows (pricing is the worst part) / La tajada 3 crece | Medium / Media | High / Alto | Time-box with a review at day 10; the pessimistic number is already in the range. / Tope de tiempo con revisión al día 10. |
| Decision maker unavailable / Decisor ausente | Medium / Media | Medium / Medio | Weekly 30-minute demo; decisions logged as ADR. / Demo semanal de 30 minutos; decisiones en ADR. |
| Data migration of old bookings / Migración de reservas viejas | Low / Baja | Medium / Medio | Old and new share the database until slice 5. / Comparten base hasta la tajada 5. |

## 6. Negotiating scope / Negociar el alcance

**EN:** If the budget is 30% lower, cut in this order, and say so in writing: (1) slice 4 becomes a plain form without the calendar view (-5 days), (2) slice 5 retires only the booking pages (-3 days), (3) pricing stays in the old app behind the gateway for now (-15 days, slice 3 moves to phase 2). Do **not** cut slice 0 or the double-booking fix: they are why the client is paying. Offer the cut instead of a lower number: "the same plan for the same quality, with this out".
**ES:** Si el presupuesto es 30% menor, recortar en este orden y decirlo por escrito: (1) la tajada 4 sin vista de calendario, (2) la 5 retira solo las páginas de reserva, (3) los precios se quedan en la app vieja detrás del gateway. **No** recortar la tajada 0 ni el arreglo de la doble reserva. Ofrecer el recorte, no un número menor.

## 7. Next step / Próximo paso

**EN:** A paid 2-week discovery (slice 0 plus a measured baseline: double bookings per month, release time) so the 82 days become a number both sides can check.
**ES:** Un descubrimiento pago de 2 semanas (tajada 0 y una línea de base medida) para que los 82 días sean un número que ambos puedan verificar.
