# Post-mortem in the client's language / Post-mortem en el lenguaje del cliente

Status: current

**EN:** Step 18 (gaps). The internal post-mortem (`docs/postmortems/`) names components and queues. The client does not care about those: it cares about **what it felt, how long, whether it can happen again, and what you do**. Write the client version after the internal one, never instead of it, and never with blame, logs or other clients' data (`confidentiality.md`).
**ES:** Paso 18 (gaps). El post-mortem interno nombra componentes y colas; al cliente le importa qué sintió, cuánto duró, si puede repetirse y qué hacés. Se escribe después del interno, nunca en su lugar, y sin culpas, logs ni datos de otros clientes.

## Template / Plantilla (1 page)

1. **What happened / Qué pasó** (2 sentences, no jargon): "From 14:05 to 14:40 members could not complete payments for bookings." / «De 14:05 a 14:40 los miembros no pudieron pagar reservas.»
2. **Who was affected / A quién afectó:** number or share of your users, what they could still do. / cuántos y qué sí podían hacer.
3. **Why, in plain words / Por qué:** one cause, one analogy at most. "A payment partner was slow and our system waited too long." / una causa, a lo sumo una analogía.
4. **What we did right away / Qué hicimos:** time to notice, time to fix. / tiempo en detectar y en resolver.
5. **What changes so it does not repeat / Qué cambia:** 2 to 3 actions, each with owner and date. / 2 a 3 acciones con responsable y fecha.
6. **What we need from you / Qué necesitamos de ustedes:** often nothing; say so. / a menudo nada; decirlo.
7. **Impact on commitments / Impacto en lo acordado:** the SLA or credit, if any, stated plainly. / el SLA o crédito, dicho claro.

## Rules / Reglas

**EN:** Send within 3 business days; the first message (during the incident) states what is known, what is not, and when the next update comes. Own the failure ("we"), not "the vendor" or a person. Do not promise "never again": promise the actions. Numbers must match the internal post-mortem.
**ES:** Enviar en 3 días hábiles; el primer mensaje (durante el incidente) dice qué se sabe, qué no y cuándo llega la próxima novedad. Asumir la falla («nosotros»). No prometer «nunca más», prometer acciones. Los números coinciden con el interno.
