# Reviewing AI-written code: checklist / Revisar código escrito por IA: lista

Status: current

**EN:** Step 15B (gaps). Every diff a model writes in `services/ai` (or any async Python) is read with this list before it is kept. One failed item blocks the diff. The weekly exercise at the end trains the eye: see `docs/ai-review-exercises/`.
**ES:** Paso 15B (gaps). Cada diff que escribe un modelo en `services/ai` (o cualquier Python async) se lee con esta lista antes de conservarlo. Un ítem fallido bloquea el diff. El ejercicio semanal del final entrena el ojo.

| # | Check / Control | EN: what to look for | ES: qué mirar |
|---|---|---|---|
| 1 | No blocking in async / Sin bloqueos | `time.sleep`, `requests`, sync DB or file calls, CPU loops inside `async def` freeze every request | Llamadas sync dentro de `async def` congelan todas las requests |
| 2 | Complete types / Tipos completos | `mypy` strict passes with no `Any` leaking in, no bare `dict`, no `# type: ignore` without a reason | `mypy` estricto sin `Any` filtrado |
| 3 | Provider errors / Errores del proveedor | Timeouts, 429, 5xx and empty replies are caught at one place (`MODEL_ERRORS`) and become 503, never a stack trace or a hang | Timeout, 429, 5xx y respuestas vacías se atrapan en un lugar y salen como 503 |
| 4 | Timeouts and budgets / Tiempos y topes | Every outbound call has a timeout; token budget and tool rounds are bounded | Toda llamada saliente con timeout; presupuesto y rondas acotados |
| 5 | Tenant never from the model / El tenant nunca del modelo | The tenant comes from the caller, is fixed inside tools; no tool argument chooses it (BR-61) | El tenant viene del llamador y queda fijo dentro de las herramientas |
| 6 | Model output is data / La salida del modelo es dato | Parsed tolerantly, every citation checked against what was retrieved, no `eval`, no SQL or shell built from it | Parseo tolerante, citas validadas, nada ejecutable |
| 7 | Secrets and PII / Secretos y datos personales | No key in code, logs or prompts; `safety.redact` before logging | Sin claves en código, logs ni prompts |
| 8 | Tests that can fail / Pruebas que pueden fallar | The test would fail if the line under test were deleted (mutation check by hand); no assertion on the mock itself | La prueba fallaría si se borra la línea probada |
| 9 | Resources closed / Recursos cerrados | Clients, pools and streams closed on every path (`async with`, lifespan closers) | Clientes, pools y streams cerrados en todos los caminos |
| 10 | Bilingual and tagged / Bilingüe y marcado | Docstrings and docs in English and Spanish; stale code tagged `DEPRECATED(...)` | Docstrings y docs en inglés y español |

**Weekly exercise / Ejercicio semanal:** Claude (or any model) plants one bug in a copy of a small function of `services/ai`; you review it with this list **without running it**, write down which item caught it, then run the test that exposes it. Keep the score in `docs/ai-review-exercises/README.md`. / Un modelo planta un bug en una copia de una función chica; lo revisás con esta lista **sin correrlo**, anotás qué ítem lo atrapó y después corrés la prueba que lo expone.
