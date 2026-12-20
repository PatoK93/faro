# AI-generated tests: how we review them / Pruebas generadas con IA: cómo las revisamos

Status: current

**EN:** Step 20, UC-166. A model writes tests fast and wrongly: they pass without proving anything. Rules: (1) the model gets the code and the rule (BR-xx), never real data; (2) every generated test is read by a person before it is kept; (3) a test is only worth keeping if it can fail: prove it with mutation testing (Stryker) or by breaking the code on purpose; (4) delete what duplicates an existing test or asserts the implementation instead of the rule.
**ES:** Paso 20, UC-166. Un modelo escribe pruebas rápido y a veces mal: pasan sin probar nada. Reglas: (1) el modelo recibe código y regla (BR-xx), nunca datos reales; (2) una persona lee cada prueba antes de conservarla; (3) solo vale si puede fallar: se prueba con mutación (Stryker) o rompiendo el código a propósito; (4) se borra lo que repite otra prueba o afirma la implementación y no la regla.

## Log: `MutationSurvivorTests.cs` (2026-12-17)

| What the model generated / Qué generó | Verdict / Veredicto | Why / Por qué |
|---|---|---|
| Null-guard tests for every public method of `BookingScheduler`, pricing steps and refund rules | Kept | Stryker showed 35 removed `ThrowIfNull` surviving: real gap |
| Cross-tenant tests (`EnsureSameTenant`) for confirm, refund quote and no-show | Kept | 6 survivors; BR-40 had tests only for create |
| Lead-time boundaries in `FreeSlots` (exactly 15 min, exactly 60 days) | Kept | Boundary `>=` vs `>` survived |
| Pricing: net/VAT split, peak and covered slot counts, discount tie | Kept | Counter and sum mutants survived |
| Refund: no-show and free-cancellation boundary | Kept | `NoShowRule` and `>=` boundary survived |
| First draft used `Desk` (a flex desk) for 1 h bookings | Rejected, fixed | The model forgot BR-03 (flex desks 4 h or 8 h): 4 tests failed on first run |
| Asserting each exception message string (56 survivors) | Rejected | Pins wording, not behaviour; judged not worth it (TD-45) |
| Mutant `IncludedHoursRemaining > 0` to `>= 0` | Not testable | Equivalent mutant: zero slots covered either way |

Result / Resultado: Stryker 70,75 % → 82,25 % with 12 tests (`docs/testing-strategy.md`).

**See also / Ver también:** `docs/ai-review-checklist.md` and `docs/ai-review-exercises/` (review of AI-written code, weekly hidden-bug exercise; gaps step 15B). / lista de revisión de código escrito por IA y ejercicios de bug escondido.
