# Testing strategy / Estrategia de pruebas

Status: current

**EN:** What is tested at each level, how to run it and what is deliberately not tested (step 7, v0.7, UC-40 to UC-44, NFR-16 to NFR-18).
**ES:** Qué se prueba en cada nivel, cómo correrlo y qué no se prueba a propósito (paso 7, v0.7).

## Levels / Niveles

| Level / Nivel | Project / Proyecto | What it proves / Qué demuestra | Real infra |
|---|---|---|---|
| Unit / Unitario | `tests/Faro.Domain.Tests` | Every BR-xx rule, pricing, refunds, state changes. Fake clock, no I/O. / Cada regla BR-xx, precios, reembolsos. Reloj falso, sin I/O. | No |
| Architecture / Arquitectura | `tests/Faro.Architecture.Tests` | Domain has no dependency on Api, EF Core, web, Redis or SQL; production code does not reference tests. / Domain sin dependencias de Api, EF, web, Redis ni SQL; producción no referencia pruebas. | No |
| Integration / Integración | `tests/Faro.Api.Tests` | Whole API in memory (`WebApplicationFactory`) over real SQL Server and Redis: contracts, tenant isolation, 50-way concurrency, cache. / API entera en memoria sobre SQL Server y Redis reales. | Yes: Testcontainers |
| Front unit / Unitario front | `src/Faro.Web` (Vitest) | Components, interceptors, formatting (FE-01 to FE-07). | No |
| End to end / Punta a punta | `src/Faro.Web/e2e` (Playwright) | UC-20 to UC-23 against the real API, a11y (axe), contract. | Yes |
| Mutation / Mutación | Stryker.NET on `Faro.Domain` | Whether the unit tests catch changed code. / Si las pruebas unitarias detectan código alterado. | No |

## Where integration tests get SQL and Redis / De dónde sale la infraestructura

`TestInfra` picks, in order: `FARO_TEST_SQL` (+ `FARO_TEST_REDIS`) if set → throwaway Testcontainers (`mssql/server:2022`, `redis:7`) if Docker answers → local SQL Server (Windows login) and Redis on 127.0.0.1. `FARO_TEST_NO_DOCKER=1` forces the local one. One container pair per run; each test class gets its own database, dropped on dispose. / Orden: variables de entorno → contenedores efímeros si hay Docker → SQL y Redis locales.

## Commands / Comandos

```
dotnet test                                   # everything / todo
dotnet test --project tests/Faro.Domain.Tests # unit only / solo unitarias
pwsh tools/check-coverage.ps1                 # NFR-03: fails under 80% in Faro.Domain
cd tests/Faro.Domain.Tests && dotnet dotnet-stryker   # mutation testing (slow, manual / lento, manual)
```

## CI gates / Compuertas de CI

A pull request is red if: build has warnings, any test fails (including architecture), line coverage of `Faro.Domain` is under 80%, EF model has pending changes, the generated client is stale, or front tests fail. A PR that breaks a business rule fails in the unit tests with no manual review (UC-40). / Un PR que rompe una regla falla en las unitarias sin revisión manual.

## Mutation testing: policy / Política de mutación

Stryker is **manual, not a PR gate** (slow: ~500 mutants). Run it when a domain rule changes and before closing a step. Survivors are analysed by a human, not auto-fixed: each is either a missing test (add it) or an equivalent mutant (note it below). / Manual, no bloquea PRs. Los sobrevivientes los analiza una persona.

### Stryker log / Bitácora de Stryker

See the entry for 2026-12-09 at the end of this file. / Ver al final.

## Not tested on purpose / Qué no se prueba

- Records and DTOs with no logic, EF migrations' generated code, `Program.cs` wiring beyond what integration tests exercise. / Records sin lógica, código generado de migraciones.
- Private methods (test behaviour, not implementation). / Métodos privados.
- External HTTP APIs: none yet. WireMock is practised in `dotnet-labs` (stage1-testing) and enters Faro with the payment gateway (v0.9). / Sin APIs externas todavía.
- Coverage % is a floor, not a goal: a rule without an assertion does not count even if its line is covered. / El % es un piso, no una meta.

## Not applied from the roadmap / No aplicado del roadmap (premise 14)

- TDD "tests before code in one module": the step-2 to step-6 domain tests exist, but no new domain module was added in v0.7 to write test-first. The kata is done in `dotnet-labs` (Gilded Rose). Next new domain rule (v0.8/v0.9) is written test-first. / No hubo módulo de dominio nuevo; el kata está en labs; la próxima regla nueva se escribe test-first.

## Stryker log, 2026-12-09 / Bitácora de Stryker

`dotnet dotnet-stryker` (v5.2, runner `mtp`: with the default `vstest` every mutant shows as Survived because xunit.v3 tests do not run; do not trust that report) on `Faro.Domain`: 486 mutants tested in 31 s, 332 killed, 1 timeout, **153 survived, score 64.9%**. Per file (survived): BookingScheduler 58, PriceCalculator 24, Refund 22, Booking 13, PromoCode 7, Plan 6, Space 6, Tenant 6, Location 4, Member 3, OpeningHours 3, TimeInterval 1. By kind: statement 76, string 56 (mostly exception messages and unasserted side statements), equality/boundary 12, others 9. The 12 boundary and 9 logic survivors are the real gaps; they are for Patricio to analyse (roadmap: «los mutantes que sobreviven los analizás vos»): add a test or mark as equivalent here. No threshold gate yet (`break: 0`). / 153 sobrevivientes, puntaje 64,9%; los 12 de borde y 9 de lógica son los huecos reales, para analizar a mano. Sin compuerta todavía.
