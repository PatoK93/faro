# ADR-010: Message versioning and HTTP resilience / Versionado de mensajes y resiliencia HTTP

Status: current

Date / Fecha: 2026-12-10 · Step / Paso: 9 (v0.9) · Spec: UC-64, UC-65 · NFR-22

## Context / Contexto

**EN:** Two services deploy separately, so a message sent by a new version can reach an old consumer. And the API calls Billing over HTTP, which can be slow or down.
**ES:** Dos servicios se despliegan por separado, así que un mensaje enviado por una versión nueva puede llegar a un consumidor viejo. Y la API llama a Facturación por HTTP, que puede estar lento o caído.

## Decision / Decisión

**EN:** Every message travels in an envelope with `Type` and `Version`. Handlers register a min and max version; anything outside goes to dead-letter as poison (never retried). Changes inside a version are additive only (new optional fields); a breaking change is a new version and both run side by side until the old one drains. The API's `BillingClient` uses the standard resilience handler (`Microsoft.Extensions.Http.Resilience`): total timeout, retry with exponential backoff, circuit breaker; failures become `BillingUnavailableException`, mapped to 503 with `Retry-After` and Problem Details.
**ES:** Todo mensaje viaja en un sobre con `Type` y `Version`. Los manejadores registran versión mínima y máxima; lo que cae afuera va a dead-letter como veneno (nunca se reintenta). Los cambios dentro de una versión son solo aditivos (campos opcionales nuevos); un cambio incompatible es una versión nueva y ambas conviven hasta que la vieja se vacía. El `BillingClient` de la API usa el manejador estándar de resiliencia (`Microsoft.Extensions.Http.Resilience`): timeout total, reintento con espera exponencial, corte de circuito; las fallas pasan a `BillingUnavailableException`, mapeada a 503 con `Retry-After` y Problem Details.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Schema registry / Registro de esquemas | Overkill for two services in one repo. / Excesivo para dos servicios en un repo. |
| Hand-written retry loops / Reintentos a mano | Easy to get wrong (no jitter, no breaker). The library is Microsoft's and free. / Fáciles de hacer mal (sin jitter ni corte). La biblioteca es de Microsoft y gratuita. |
| No versioning, deploy together / Sin versionado, desplegar juntos | Defeats the reason to have two services. / Anula la razón de tener dos servicios. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** A third consumer owned by another team: then contract tests (consumer-driven) and a registry become worth it.
**ES:** Un tercer consumidor de otro equipo: ahí valen la pena las pruebas de contrato (dirigidas por el consumidor) y un registro.

## Best argument against / Mejor argumento en contra

**EN:** "A circuit breaker on one call to one service is ceremony." Answer: the test shows the difference: with Billing down, once the circuit opens the next calls never reach Billing; without the breaker every request would wait out its retries.
**ES:** «Un corte de circuito para una llamada a un servicio es ceremonia». Respuesta: la prueba muestra la diferencia: con Facturación caída, una vez abierto el circuito las llamadas siguientes no llegan a Facturación; sin el corte cada pedido esperaría sus reintentos.

## Consequences / Consecuencias

**EN:** The resilience test needs the test clock to advance because Polly measures time through the app's `TimeProvider`.
**ES:** La prueba de resiliencia necesita que el reloj de prueba avance porque Polly mide el tiempo con el `TimeProvider` de la app.
