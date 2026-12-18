---
name: faro-analytics-checks
description: Run the whole analytics chain of Faro (step 24) locally - the Faro event tests, then faro-analytics lint, unit tests, dbt build with its data-quality tests, and the one-command run with or without Faro. Use before closing a change that touches the booking events, analytics.events, or the faro-analytics project. / Correr la cadena de analytics de Faro (paso 24) en local.
---

# Faro analytics checks / Controles de analytics

Python, dbt and sqlfluff run only in containers, never on the PC (CLAUDE.md). Needs Docker and Node 24. On Windows, run Git Bash commands with `MSYS_NO_PATHCONV=1` when a container path starts with `/`. / Python, dbt y sqlfluff corren solo en contenedores.

1. **Producer (Faro):** `dotnet test tests/Faro.Api.Tests --filter "FullyQualifiedName~AnalyticsEventsTests|FullyQualifiedName~PaymentSagaTests" -p:OutputPath=D:/tmp/faro-apitests/` (the `OutputPath` is the AVG workaround, TD-46). The event has exactly the 18 contract fields and survives a broker outage. / El evento tiene exactamente los 18 campos y sobrevive a una caída del broker.
2. **Consumer lint and unit tests:** in `D:\faro-analytics`: `docker compose --profile tools run --rm tools bash -c "ruff check . && ruff format --check . && python -m pytest -q"`, then `... bash -c "sqlfluff() { /home/airflow/dbt-venv/bin/sqlfluff \"\$@\"; }; sqlfluff lint dbt/models dbt/tests"`.
3. **Quality tests:** `./run.ps1` (sample events): bronze load, `dbt build` (9 models, 34 tests), Metabase dashboard with both questions returning rows. `./run.ps1 -BreakData` proves a broken value stops the build (UC-196). Running it twice must insert 0 new rows (NFR-101).
4. **The real chain:** `./run.ps1 -WithFaro` starts Faro's Compose (generated `deploy/compose/.env.analytics`), makes real bookings, drains `analytics.events` and builds. After a change to `tools/servicebus/Config.json` recreate the emulator: `docker compose --env-file .env.analytics up -d --force-recreate servicebus` (a bind-mounted file edited in place is not re-read). Check in SQL: `select Type, count(*), sum(case when PublishedAt is null then 1 else 0 end) from bookings.Outbox group by Type` (nothing pending).
5. **Contract change:** edit together `src/Faro.Bookings.Contracts/AnalyticsEvents.cs`, `docs/analytics-events.md`, `faro-analytics/docs/data-contract.yaml`, `stg_booking_events.sql` and the test field list; a breaking change is a new message version. / Cambiar juntos los cuatro lugares; un cambio incompatible es una versión nueva.
6. **Down (premise 19):** `./run.ps1 -Down` (also stops Faro's stack and deletes `.env.analytics`). Images are kept. / Bajar al terminar; las imágenes quedan.
