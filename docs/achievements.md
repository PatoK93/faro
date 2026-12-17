# Achievements with numbers / Logros con números

Status: current

**EN:** Raw material for CVs, LinkedIn and interviews (roadmap step 19). Every number comes from this repo, with where to check it. Nothing here is rounded up: when a number is weak or missing, it says so. CV versions and applications are Patricio's.
**ES:** Material para CV, LinkedIn y entrevistas (paso 19). Cada número sale de este repo, con dónde verificarlo. Nada está redondeado a favor: si un número es flojo o falta, se dice. Las versiones de CV y las postulaciones son de Patricio.

## Step 15C: AI evaluation, cost, latency / IA: evaluación, costo, latencia

| Claim / Afirmación | Number / Número | Verify / Verificar |
|---|---|---|
| Labeled evaluation cases / Casos etiquetados | 40 (answerable, unanswerable, injection, cross-tenant, poisoned documents, tool use, 4 agent cases) | `services/ai/tests/evals/cases.json` |
| Pass rate, real model, last recording / Aprobación con modelo real | 38/40 (95%), 2026-12-16, `gemma4:12b` | `docs/ai.md` (Evaluation), `tests/evals/recorded.json` |
| Threshold that stops the merge / Umbral que frena el merge | 85% | `docs/ai.md`; `test_the_recording_is_fresh` |
| What changed because of the evals / Qué cambió por las evals | First real run 77.5% and the gate failed the build; 95% after fixing a dataset bug, the judge context and a prompt rule | `docs/ai.md`, failures 10 to 13 |
| LLM judge validity / Validez del juez | 87.5% agreement with 24 human labels (21/24); minimum 85%; a judge with a planted bug must fall under it | `judge_labels.json` |
| Latency per question, local model / Latencia | p50 11 s, p95 25 s, mean 13.7 s (RTX 3060 12 GB) | `docs/ai.md` |
| Tokens per question / Tokens | about 555 in and 576 out, thinking tokens included | `docs/ai.md` |
| Cost per query / Costo por consulta | 0 with the local model. At Haiku 5.5 list price (unverified against the vendor page) about 0.00035 USD | `docs/ai.md` (Cost) |
| Defenses / Defensas | Prompt injection table with a test per row; OWASP LLM Top 10 checklist | `docs/ai.md` |
| Agent / Agente | Human approval before booking; approving twice books once; at most 3 model calls per run; hourly token budget per tenant | `docs/ai.md` (Booking agent) |

**Weak points, say them first / Puntos flojos, decirlos primero:** the p95 of 25 s is far from the design target of 8 s (`docs/system-design-ai.md`, NFR-61 is about isolation from bookings, not speed); the numbers come from a local 12B model, not a paid API (no live call, premise 16); 2 cases fail for real (TD-34); 4 cases are judged only in the recording (TD-32).

## Step 18: client work / Trabajo con clientes

| Claim / Afirmación | Number / Número | Verify / Verificar |
|---|---|---|
| Integration type / Tipo de integración | Legacy CSV over SFTP, port and adapter, bad row rejected alone, changed columns keep yesterday's data | lab `dotnet-labs/step-18-client-bridge` |
| Tests in the lab / Pruebas | 7 (the SFTP one against a local container) | lab tests |
| RAG over client documents / RAG sobre documentos del cliente | Reuses `faro-ai`, no new service | `docs/client-cases/case-2-prototype.md` |
| **Prototype time / Tiempo de prototipo** | **Missing**: the 3-day plan is not a measurement. Patricio's real run fills it | TD-42 |
| **Demo result / Resultado de la demo** | **Missing**: needs the real 5-minute demo in English | TD-42 |

**EN:** Do not write "prototype in 3 days" on a CV until Patricio has timed it for real. **ES:** No poner «prototipo en 3 días» en un CV hasta medirlo de verdad.

## Earlier steps, still valid / Pasos anteriores

| Claim | Number | Verify |
|---|---|---|
| Double booking prevented under concurrency / Sin doble reserva | tested with concurrency | ADR-002, `docs/queries.md` |
| Domain coverage gate / Cobertura del dominio | 80% minimum in every module | `tools/check-coverage.ps1`, NFR-03 |
| Delivery metrics / Métricas de entrega | DORA, CI/CD with approval and Trivy gate | `docs/delivery.md` |

**EN:** Rows above this line were not re-measured for step 19; open the linked file before quoting them. **ES:** No se volvieron a medir en el paso 19.
