# ADR-004: Use cases through MediatR / Casos de uso con MediatR

Status: superseded → docs/adr/ADR-034-own-mediator.md (since gaps step 8, 2026-12-19)

Date / Fecha: 2026-12-10 · Step / Paso: 8 (v0.8) · Spec: UC-51

## Context / Contexto

**EN:** `FaroService` held every use case. We want one request and one handler per use case, endpoints that only translate HTTP, and a way for one module to tell another that something happened without calling it (ADR-005).
**ES:** `FaroService` concentraba todos los casos de uso. Queremos una solicitud y un manejador por caso de uso, endpoints que solo traduzcan HTTP y una forma de que un módulo avise a otro sin llamarlo (ADR-005).

## Decision / Decisión

**EN:** MediatR 15 (verified as the latest stable on 2026-12-10). Commands and queries are `IRequest<T>` records in each module's `Application/`; handlers are public sealed classes found by assembly scan; events are `INotification`. Endpoints build a request and call `ISender.Send`. No pipeline behaviors yet (validation stays in the HTTP layer and the domain). Licensing: since v13 MediatR is commercial software (Lucky Penny); a free community license exists for non-commercial and small use (check the current terms on the vendor site before relying on it). Faro is a personal learning project with no commercial use, so it is acceptable, and Patricio decided to use it. The license key, if one is requested, goes in user-secrets as `MediatR:LicenseKey` (the host reads it), never in the repo. Not verified: whether the unlicensed library logs a warning at startup; all tests pass without a key.
**ES:** MediatR 15 (verificada como última estable el 2026-12-10). Comandos y consultas son records `IRequest<T>` en `Application/` de cada módulo; los manejadores son clases públicas selladas halladas por escaneo; los eventos son `INotification`. Los endpoints arman la solicitud y llaman a `ISender.Send`. Sin comportamientos de pipeline por ahora (la validación sigue en la capa HTTP y el dominio). Licencia: desde v13 MediatR es software comercial (Lucky Penny); hay una licencia comunitaria gratuita para uso no comercial y chico (revisar los términos vigentes en el sitio del proveedor antes de depender de ella). Faro es un proyecto personal de aprendizaje sin uso comercial, así que es aceptable, y Patricio decidió usarlo. La clave, si la pide, va en user-secrets como `MediatR:LicenseKey` (la lee el anfitrión), nunca en el repo. No verificado: si la librería sin licencia registra una advertencia al arrancar; todos los tests pasan sin clave.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Own mediator (about 40 lines: a dictionary of handlers resolved from DI) / Mediador propio | Works and avoids the license, but we would own pipeline, notification fan-out and error semantics. Kept as the exit plan. / Sirve y evita la licencia, pero seríamos dueños del pipeline, el reparto de notificaciones y los errores. Queda como plan de salida. |
| Wolverine, Mediator (source generated), Immediate.Handlers / otras librerías | Fine, but MediatR is the one the roadmap and job offers name. / Bien, pero MediatR es la que nombran el roadmap y las ofertas. |
| Application services per module (a class with methods) / Servicios de aplicación por módulo | Simple, but the classes grow like `FaroService` did and events need another mechanism. / Simple, pero las clases crecen como `FaroService` y los eventos necesitan otro mecanismo. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** Any commercial use of Faro, or the license terms changing for non-commercial use: switch to the own mediator (the handlers do not change, only the `Send`/`Publish` wiring).
**ES:** Cualquier uso comercial de Faro, o un cambio en los términos para uso no comercial: pasar al mediador propio (los manejadores no cambian, solo el cableado de `Send`/`Publish`).

## Best argument against / Mejor argumento en contra

**EN:** "A mediator hides the call graph: from an endpoint you cannot jump to the code, and handlers become a service locator in disguise. With 30 handlers and no cross-cutting behavior, plain injected classes are more honest." Answer: true cost, accepted because events (ADR-005) need a dispatcher anyway and request/handler pairs keep each use case in one place; the architecture tests keep handlers inside their module.
**ES:** «Un mediador esconde el grafo de llamadas: desde un endpoint no se salta al código, y los manejadores son un service locator disfrazado. Con 30 manejadores y sin comportamiento transversal, clases inyectadas son más honestas». Respuesta: costo real, aceptado porque los eventos (ADR-005) necesitan un despachador igual y los pares solicitud/manejador dejan cada caso de uso en un lugar; los tests de arquitectura mantienen los manejadores dentro de su módulo.
