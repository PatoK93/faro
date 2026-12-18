# RFC-002: Extract the pricing slice behind the gateway / Extraer la tajada de precios detrás del gateway

Status: current (example, step 25 / ejemplo, paso 25)

**EN:** An RFC asks for opinions before a decision; the decision then becomes an ADR. Comments by 2026-12-30.
**ES:** Un RFC pide opiniones antes de decidir; la decisión pasa a ser un ADR. Comentarios hasta el 2026-12-30.

## Summary / Resumen
**EN:** Move pricing out of the old app into `Faro.Pricing` (new module, same process as the API), reached by the same URLs through the gateway.
**ES:** Mover los precios de la app vieja a `Faro.Pricing` (módulo nuevo, mismo proceso que la API), con las mismas URL por el gateway.

## Options / Opciones
1. **EN:** New module in the modular monolith (ADR-003). Cheapest, one deploy, one transaction with booking. **ES:** módulo nuevo en el monolito modular.
2. **EN:** Separate service. Independent deploys, but a network call in the booking path and a second database to keep in step. **ES:** servicio aparte.
3. **EN:** Leave pricing in the old app and call it. No work now, the old app keeps living. **ES:** dejarlo y llamarlo.

## Proposal / Propuesta
**EN:** Option 1. Reversible: a route change in the gateway sends traffic back. We split it into a service only if two teams need to release it independently.
**ES:** Opción 1. Reversible por una ruta del gateway. Se separa en servicio solo si dos equipos necesitan publicarlo por separado.

## Open questions / Preguntas abiertas
- **EN:** Who owns the discount rules, product or finance? **ES:** ¿quién es dueño de los descuentos, producto o finanzas?
- **EN:** Is a 2-week side-by-side comparison enough to trust the new prices? **ES:** ¿alcanzan 2 semanas de comparación en paralelo?
