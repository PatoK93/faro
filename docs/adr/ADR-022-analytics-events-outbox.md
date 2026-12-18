# ADR-022: Analytics events through the outbox, ELT in a separate project / Eventos de analytics por el outbox, ELT en un proyecto aparte

Status: current

**Context / Contexto.** EN: Roadmap step 24 asks for an analytics pipeline fed by Faro's booking events (job postings: SQL 57 %, Python 58 %, pipelines 58 %, dbt 16 %, Airflow 16 %). It is Python, SQL and dbt, so it does not belong in the .NET solution. ES: El paso 24 pide un pipeline de analytics alimentado por los eventos de reservas de Faro. Es Python, SQL y dbt, no va en la solución .NET.

**Decision / Decisión (Patricio, 2026-12-18).**
1. **EN:** New repository `faro-analytics` (folder `D:\faro-analytics`, GitHub repo of its own), PostgreSQL warehouse, Airflow, dbt, Metabase. **ES:** Repo propio.
2. **EN:** Faro publishes **one event type `BookingStatusChanged` v1 for the five statuses** (Confirmed, CheckedIn, Cancelled, Expired, NoShow) on a new queue `analytics.events`, written to the outbox **in the same transaction** as the change (ADR-008 pattern). One status-change event, not one event per status: the consumer rebuilds the current state with a window function and keeps the full history in `fact_booking_event`. (Mine, to review.) **ES:** Un solo tipo de evento para los cinco estados.
3. **EN:** Not CDC for this (Debezium is a lab, `stage4-data/cdc`): CDC would leak table shape and could not say why a row changed; the outbox lets Faro decide what is public and version it. **ES:** CDC queda como lab.
4. **EN:** **ELT**: Airflow copies messages untouched into `raw.booking_events` (idempotent by message id); dbt transforms inside the warehouse (silver, gold). See `faro-analytics/docs/elt-vs-etl.md`. **ES:** ELT.
5. **EN:** Events carry ids, business values and catalog names, no personal data (NFR-100). Dimensions are built from the same events, so a location or space with no bookings does not exist for analytics yet (TD-62). **ES:** Sin datos personales.
6. **EN:** Python only in containers (the project's own image: Airflow 3.4.1 with dbt in its own virtualenv); Metabase on port 3100 because 3000 is Faro's Grafana. Versions pinned 2026-12-18: PostgreSQL 19, dbt-core 1.12.8, dbt-postgres 1.11.0, Metabase v0.66.1.2, azure-servicebus 7.15.0. **ES:** Python solo en contenedores.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: Power BI (needs an account and Windows; Metabase is the free equivalent the roadmap allows); Spark and Databricks inside the pipeline (volume does not justify them; Spark is a lab and Databricks Free Edition is Patricio's decision, see `stage4-data/NOTES.md`); Snowflake, BigQuery, Fabric and Data Factory are concept notes (premise 17). ES: Power BI, Spark y Databricks en el pipeline, y los servicios de nube: solo notas o lab.

**Consequences / Consecuencias.** EN: two repositories to keep in step: a change of the event contract touches `AnalyticsEvents.cs`, `docs/analytics-events.md`, `faro-analytics/docs/data-contract.yaml` and the dbt staging model. The queue's TTL is 1 h in the emulator (its maximum): events not drained within an hour go to the dead-letter queue (TD-63). ES: dos repos que mantener alineados.
