# Testing strategy / Estrategia de pruebas

Status: current

**EN:** What is tested at each level, how to run it and what is deliberately not tested (step 7, v0.7, UC-40 to UC-44, NFR-16 to NFR-18).
**ES:** Qué se prueba en cada nivel, cómo correrlo y qué no se prueba a propósito (paso 7, v0.7).

## Levels / Niveles

| Level / Nivel | Project / Proyecto | What it proves / Qué demuestra | Real infra |
|---|---|---|---|
| Unit / Unitario | `tests/Faro.Domain.Tests` | Every BR-xx rule of every module (Tenants, Bookings), pricing, refunds, state changes. Fake clock, no I/O. / Cada regla BR-xx, precios, reembolsos. Reloj falso, sin I/O. | No |
| Architecture / Arquitectura | `tests/Faro.Architecture.Tests` | Every `Domain` namespace has no dependency on Api, EF Core, web, Redis, SQL, MediatR or `Faro.Mediation`, nor on its own `Application`; each module references only what the map in `Modules.cs` allows (UC-53); Billing and Notifications see Bookings only through its contract; production code does not reference tests. / Cada namespace `Domain` sin dependencias de Api, EF, web, Redis, SQL ni MediatR, ni de su `Application`; cada módulo referencia solo lo que permite `Modules.cs` (UC-53); Facturación y Notificaciones ven Reservas solo por su contrato; producción no referencia pruebas. | No |
| Integration / Integración | `tests/Faro.Api.Tests` | Whole API in memory (`WebApplicationFactory`) over real SQL Server and Redis: contracts (the OpenAPI must equal the committed snapshot, NFR-19), tenant isolation, 50-way concurrency, cache, module events (UC-52). / API entera en memoria sobre SQL Server y Redis reales. | Yes: Testcontainers |
| Front unit / Unitario front | `src/Faro.Web` (Vitest) | Components, interceptors, formatting (FE-01 to FE-07). | No |
| End to end / Punta a punta | `src/Faro.Web/e2e` (Playwright) | UC-20 to UC-23 against the real API, a11y (axe), contract. | Yes |
| Mutation / Mutación | Stryker.NET on the domain of `Faro.Bookings` and `Faro.Tenants` (two configs) | Whether the unit tests catch changed code. / Si las pruebas unitarias detectan código alterado. | No |

## Where integration tests get SQL and Redis / De dónde sale la infraestructura

`TestInfra` picks, in order: `FARO_TEST_SQL` (+ `FARO_TEST_REDIS`) if set → throwaway Testcontainers (`mssql/server:2022`, `redis:7`) if Docker answers → local SQL Server (Windows login) and Redis on 127.0.0.1. `FARO_TEST_NO_DOCKER=1` forces the local one. One container pair per run; each test class gets its own database, dropped on dispose. / Orden: variables de entorno → contenedores efímeros si hay Docker → SQL y Redis locales.

## Commands / Comandos

```
dotnet test                                   # everything / todo
dotnet test --project tests/Faro.Domain.Tests # unit only / solo unitarias
pwsh tools/check-coverage.ps1                 # NFR-03/NFR-20: fails under 80% in the domain of all modules
cd tests/Faro.Domain.Tests && dotnet dotnet-stryker   # Bookings; add -f stryker-tenants.json for Tenants (slow, manual / lento, manual)
```

## CI gates / Compuertas de CI

A pull request is red if: build has warnings, any test fails (including architecture), line coverage of the domain of all modules is under 80%, EF model has pending changes, the generated client is stale, or front tests fail. A PR that breaks a business rule fails in the unit tests with no manual review (UC-40). / Un PR que rompe una regla falla en las unitarias sin revisión manual.

## Mutation testing: policy / Política de mutación

Stryker is **manual, not a PR gate** (slow: ~500 mutants). Run it when a domain rule changes and before closing a step. Survivors are analysed by a human, not auto-fixed: each is either a missing test (add it) or an equivalent mutant (note it below). / Manual, no bloquea PRs. Los sobrevivientes los analiza una persona.

### Stryker log / Bitácora de Stryker

See the entry for 2026-12-09 at the end of this file. / Ver al final.

**EN (step 16):** `SqsBrokerTests` repeats the Service Bus guarantees against Amazon SQS emulated by Floci (redelivery, dead-letter after the maximum, poison message, replay, and the payment saga that survives killing Billing after the charge). Opt-in like the Service Bus ones: `FARO_TEST_REAL_BROKER=1` starts its own Floci container, `FARO_TEST_SQS=<url>` uses a running one; each run creates queues with its own prefix. The Bedrock provider is tested with a stub client in `services/ai/tests/test_providers.py`; Terraform is checked by `fmt`, `validate` and a Trivy gate in CI and applied on Floci by hand (runbook section 8). **ES:** `SqsBrokerTests` repite las garantías de Service Bus contra SQS emulado por Floci; Bedrock con cliente falso; Terraform con `fmt`, `validate` y Trivy en CI.

## Gaps step 7 (v0.29): Respawn, builders, AutoFixture / Paso 7 de gaps: Respawn, builders, AutoFixture

**EN:** (1) **Respawn** (`ApiFactory.ResetAsync`, class fixture `SharedApi`): one API and one database serve all tests of a class and Respawn empties the tables between tests (foreign-key order, `__EFMigrationsHistory` kept). Row-level security (UC-222) hides rows from a raw connection, so the reset raises the cross-tenant mark in its own connection first. Used by `PricingApiTests` and `BookingFeedReadModelTests` (the first now starts 1 API instead of 5); the other classes keep a database per factory because they need their own clock, broker or cache. (2) **Test Data Builder** `BookingBuilder` (domain tests): valid defaults, a test names only what it cares about. (3) **AutoFixture** is practised in the lab only (`dotnet-labs/step-7-testing/Data.Tests`): Faro builds data from rules (a builder cannot produce an invalid booking by accident), and random data would need a customization per rule. WireMock stays in the lab: Faro talks to Billing with Pact (UC-161) and to Keycloak/faro-ai with real containers or fakes. Coverlet and Stryker were already in (above). **ES:** (1) **Respawn**: una API y una base sirven a todos los tests de una clase y Respawn vacía las tablas entre tests; como la seguridad por fila oculta filas a una conexión cruda, el reinicio levanta antes la marca entre tenants. (2) **Builder** `BookingBuilder` en las pruebas de dominio. (3) **AutoFixture** solo en el lab: Faro arma datos desde las reglas. WireMock queda en el lab: Faro usa Pact con Facturación.

## Not tested on purpose / Qué no se prueba

- Records and DTOs with no logic, EF migrations' generated code, `Program.cs` wiring beyond what integration tests exercise. / Records sin lógica, código generado de migraciones.
- Private methods (test behaviour, not implementation). / Métodos privados.
- External HTTP APIs: none yet. WireMock is practised in `dotnet-labs` (stage1-testing) and enters Faro with the payment gateway (v0.9). / Sin APIs externas todavía.
- Coverage % is a floor, not a goal: a rule without an assertion does not count even if its line is covered. / El % es un piso, no una meta.

## Not applied from the roadmap / No aplicado del roadmap (premise 14)

- TDD "tests before code in one module": the step-2 to step-6 domain tests exist, but no new domain module was added in v0.7 to write test-first. The kata is done in `dotnet-labs` (Gilded Rose). Next new domain rule (v0.8/v0.9) is written test-first. / No hubo módulo de dominio nuevo; el kata está en labs; la próxima regla nueva se escribe test-first.

## Stryker log, 2026-12-09 / Bitácora de Stryker

`dotnet dotnet-stryker` (v5.2, runner `mtp`: with the default `vstest` every mutant shows as Survived because xunit.v3 tests do not run; do not trust that report) on `Faro.Domain` (the single domain project of v0.7; since v0.8 the configs target `Faro.Bookings` and `Faro.Tenants` and have not been re-run yet): 486 mutants tested in 31 s, 332 killed, 1 timeout, **153 survived, score 64.9%**. Per file (survived): BookingScheduler 58, PriceCalculator 24, Refund 22, Booking 13, PromoCode 7, Plan 6, Space 6, Tenant 6, Location 4, Member 3, OpeningHours 3, TimeInterval 1. By kind: statement 76, string 56 (mostly exception messages and unasserted side statements), equality/boundary 12, others 9. The 12 boundary and 9 logic survivors are the real gaps; they are for Patricio to analyse (roadmap: «los mutantes que sobreviven los analizás vos»): add a test or mark as equivalent here. No threshold gate yet (`break: 0`). / 153 sobrevivientes, puntaje 64,9%; los 12 de borde y 9 de lógica son los huecos reales, para analizar a mano. Sin compuerta todavía.

## Stryker log, 2026-12-10 (step 9) / Bitácora de Stryker, paso 9

**EN:** `dotnet stryker` on `Faro.Bookings` (121 tests, runner `mtp`): 397 mutants tested, 281 killed, 115 survived, score 70.5% (below the 75% "low" mark; `break` is 0 so it does not fail). Survivors are almost all in code that existed before step 9 (exception message strings and rule statements in `BookingScheduler`, `Refund`, `PriceCalculator`; not analysed one by one in this step). In the new payment code one survivor was a real gap: removing the `Require(Status == Pending)` check in `EnsureCanConfirm` was not caught, so `Asking_for_payment_on_a_booking_that_is_not_pending_fails` was added. Billing's domain (`Invoice`) is not in the Stryker config. The Billing consumer and the saga handlers are covered by integration tests, not by mutation.
**ES:** `dotnet stryker` sobre `Faro.Bookings` (121 pruebas): 397 mutantes probados, 281 muertos, 115 sobrevivientes, puntaje 70,5 % (bajo la marca «low» de 75 %; `break` es 0, no falla). Casi todos los sobrevivientes están en código anterior al paso 9 (textos de excepciones y sentencias de reglas en `BookingScheduler`, `Refund`, `PriceCalculator`; no se analizaron uno a uno en este paso). En el código nuevo de pago un sobreviviente era un hueco real: quitar la verificación `Require(Status == Pending)` de `EnsureCanConfirm` no se detectaba, así que se agregó `Asking_for_payment_on_a_booking_that_is_not_pending_fails`. El dominio de Facturación (`Invoice`) no está en la config de Stryker. El consumidor de Facturación y los manejadores de la saga se cubren con pruebas de integración, no con mutación.

## Stryker log, 2026-12-17 (step 20) / Bitácora de Stryker, paso 20

**EN:** `dotnet dotnet-stryker --configuration Release` on `Faro.Bookings` (`Debug` cannot be used on this PC while the antivirus blocks creating `Faro.Api.Tests.exe` in `bin/Debug`). Before: 397 mutants, 282 killed, 114 survived, score **70.75%**. Survivors read one by one: 35 removed `ArgumentNullException.ThrowIfNull`, 8 missing `EnsureSameTenant`/`EnsureTenantActive`/`EnsureBookable` calls, 3 lead-time boundaries, 4 pricing (peak and covered counters, discount tie, net/VAT sums) and 3 refund rules (no-show, free-cancellation boundary): all real gaps, killed by `tests/Faro.Domain.Tests/MutationSurvivorTests.cs` (12 tests). After: 328 killed, 68 survived, score **82.25%**; gate `break: 80` (UC-162, NFR-82), so a drop below 80 fails the run. The 68 left are almost all exception-message strings (`""` instead of the text), judged not worth asserting message by message; plus equivalent mutants: `IncludedHoursRemaining > 0` to `>= 0` (zero available slots covers nothing), `local < last` to `<= last` in `FreeSlots` (the extra midnight slot is never open), `?? new PriceCalculator()` (same default). Stryker stays manual, not a PR gate (slow).
**ES:** Antes 70,75 %; tras leer los sobrevivientes uno a uno (guardas de nulo, aislamiento por tenant, bordes de anticipación, precios y reembolsos) y agregar 12 pruebas: **82,25 %**, compuerta `break: 80`. Los 68 que quedan son casi todos textos de excepción y mutantes equivalentes.

## Step 20 (v0.20): testing in depth / Testing a fondo

**EN:** Pyramid (cheap and many at the bottom): domain unit tests (ms, hundreds) → API integration with real SQL/Redis (seconds, dozens) → contract (Pact, seconds, few) → E2E in a browser (tens of seconds each, few) → load (minutes, one). Each level fails for one reason; the E2E layer is kept small because it is the slowest and the most flake-prone.
**ES:** Pirámide: unitarias del dominio (muchas, ms) → integración de API con SQL/Redis reales → contrato (Pact) → E2E en navegador (pocas, lentas) → carga (una). Cada nivel falla por una razón; el E2E se mantiene chico porque es lo más lento y lo más inestable.

| What / Qué | Where / Dónde | Run / Correr | Gate / Compuerta |
|---|---|---|---|
| Playwright .NET (page objects, traces on failure, API, axe) UC-159, UC-164 | `tests/Faro.E2E` (skipped unless `FARO_E2E_DOTNET=1`) | `cd src/Faro.Web && FARO_E2E_DOTNET=1 npm run e2e:node24 -- dotnet-suite` (starts the whole system; `FARO_E2E_DOTNET_RUNS=20` repeats it) | CI `front` job |
| k6 thresholds UC-160 | `perf/` | `FARO_E2E_PERF=1 npm run e2e:node24 -- perf` | CI `front` job: k6 exit 99 fails the pipeline (NFR-80) |
| Pact Api ↔ Billing.Service UC-161 | `tests/Faro.Api.Tests/BillingContractTests.cs`, pact in `tests/Faro.Api.Tests/pacts/` | with `dotnet test` (real service over HTTP + SQL) | CI `build-and-test` (NFR-81); faro-ai has no contract: TD-44 |
| Stryker Bookings UC-162 | `tests/Faro.Domain.Tests/stryker-config.json` | `dotnet dotnet-stryker --configuration Release` | CI `mutation` job, `break: 80` (NFR-82) |
| Postman / Newman UC-165 | `tests/postman` | `FARO_E2E_NEWMAN=1 npm run e2e:node24 -- newman` | CI `front` job |
| Flaky, axe, Selenium/Cypress/Appium UC-163..165 | `dotnet-labs/stage4-testing` | see its README | lab |

**Pact found a real thing / Pact encontró algo real:** a draft invoice has `number` and `issuedAt` null; the first version of the contract pinned `number` as a string and the provider verification failed. The consumer does not need them, so the contract no longer pins them.
**Flaky found by repeating / La inestable apareció al repetir:** the .NET booking test passed once and failed on the second run against the same database (a strict-mode locator matched the cancelled row left by the first run). Fixed (`FirstRowFor`); the suite then passed 20 runs in a row (see closing note in AGENTS.md).
**Not applied / No se aplica:** Selenium, Cypress, Appium (concept only, in the lab); Pact with faro-ai (TD-44); `tools/k6` moved to `perf/` (decision of Patricio, 2026-12-17).
**Antivirus note:** on this PC build `tests/Faro.Api.Tests` to another folder (`-p:OutDir=...`) or in Release (TD-46).

**Faro.Tenants (2026-12-17):** `stryker-tenants.json` 45,95 % (51 killed, 39 survived; mostly constructor guards and window borders) → **81,08 %** (90 / 7) with `tests/Faro.Domain.Tests/TenantsMutationTests.cs` (5 tests); gate `break: 75`, also in the CI `mutation` job. / Tenants: 45,95 % → 81,08 %, compuerta 75.
