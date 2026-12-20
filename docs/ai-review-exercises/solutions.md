# Solutions / Soluciones (do not read before trying / no leer antes de intentar)

Status: current

1. **EN:** `time.sleep` blocks the whole event loop (checklist 1): while one request waits 1 to 4 s, every other request stalls. Use `await asyncio.sleep`, and cap the total with the existing `asyncio.timeout`. The fake-model test passes because nothing else runs concurrently. **ES:** `time.sleep` bloquea el event loop: usar `await asyncio.sleep` y acotar con `asyncio.timeout`.
2. **EN:** The key ignores the tenant (checklist 5): tenant A's fragments are served to tenant B for the same question, a cross-tenant leak (BR-61). Also unbounded growth and no invalidation when policies change. Key by `(tenant_id, question)` with a size cap and the policy version, or do not cache. **ES:** La clave ignora el tenant: fuga entre tenants. Además crece sin tope y no se invalida.
3. **EN:** It removes the check that every citation points at something retrieved (checklist 6): the model can invent a source, or obey an injected fragment, and the answer is still `grounded`. Also an unparsable reply is shown raw. The tests that would catch it are `tests/test_assistant.py` and `tests/test_safety.py` (adversarial cases), not the happy path. **ES:** Quita la validación de citas: el modelo puede inventar una fuente y la respuesta sale «fundamentada»; además muestra una respuesta ilegible tal cual.
