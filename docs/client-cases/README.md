# Client cases / Casos de cliente (step 18, Forward)

Status: current

**EN:** Three simulated client cases, the AI playing the client. Patricio runs the calls and records them in English; Claude prepares everything else. Facts about "the client" are fictional and synthetic.
**ES:** Tres casos de cliente simulados, con la IA de cliente. Patricio hace las llamadas y las graba en inglés; Claude prepara el resto. Todo lo del «cliente» es ficticio y sintético.

| Case / Caso | File / Archivo | Spec | Patricio does / Hace Patricio |
|---|---|---|---|
| 1 Discovery | `case-1-discovery.md` | UC-155 | 30-min call in English + record; one-pager in his words / llamada y grabación |
| 2 Prototype in 3 days | `case-2-prototype.md` | UC-156 | Run lab `dotnet-labs/step-18-client-bridge`; 5-min demo in English / demo |
| 3 Delivery and operations | `case-3-operations.md` | UC-157 | 15-min training; provoke the failure and write the postmortem / capacitación |

## One-pager template / Plantilla de alcance (UC-154)

| Section / Sección | Answer / Respuesta |
|---|---|
| Problem (what hurts today, in the client's words) / Problema | |
| User (who, how many, how often) / Usuario | |
| What the client asked vs what they need / Pedido vs necesidad | |
| In scope (what we deliver, by when) / Alcance | |
| Out of scope (and the alternative offered) / Afuera y alternativa | |
| Measure of success (a number the client already tracks) / Cómo se mide | |
| Risks and assumptions / Riesgos y supuestos | |
| Confirmed in writing by / Confirmado por escrito | name, date |

## Hard client script for the AI / Guion del cliente-IA difícil

**EN:** Prompt: «You are the operations manager of a mid-size coworking chain. You are ambiguous, in a hurry, with a legacy system and one impossible request. Answer only what you are asked. Do not volunteer the impact; give it only if asked twice. Mention the legacy system only if asked how bookings are managed today. Ask for something impossible (live in 3 days with payments and a mobile app). Switch to speaking about the stack if the engineer does. Fictional data only.»
**ES:** Prompt equivalente en español si se practica antes en español. Nunca pegar datos reales de clientes.

## Evaluation (repeat until four yeses) / Evaluación (repetir hasta cuatro sí)

At the end ask the AI: «Evaluate the engineer, yes/no with evidence from the transcript». / Al final pedirle a la IA la evaluación con evidencia de la transcripción.

1. Did they ask about the impact (cost, time, how it is measured)? / ¿Preguntó por el impacto?
2. Did they confirm the scope in writing? / ¿Confirmó el alcance por escrito?
3. Did they say no with an alternative? / ¿Dijo que no con una alternativa?
4. Did they speak in the client's terms, not the stack's? / ¿Habló en términos del cliente y no del stack?

Skill: `.claude/skills/faro-client-case/SKILL.md` (UC-158).

## Done when / Hecho cuando

**EN:** a 30-min discovery in English where the client-AI summarizes correctly what will and will not be delivered, and the case-2 prototype delivered in 3 days. Both are Patricio's practice; this folder gives the material.
**ES:** discovery de 30 min en inglés donde el cliente-IA resume bien qué se entrega y qué no, y prototipo del caso 2 en 3 días: práctica de Patricio con este material.

**Gaps step 18 (v0.32):** `technical-discovery.md`, `postmortem-client-language.md`, `confidentiality.md` and the RFC template `docs/rfc/rfc-template.md`. / Discovery técnico, post-mortem en lenguaje del cliente, confidencialidad y plantilla de RFC.
