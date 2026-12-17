# Faro: deuda técnica y puntos abiertos / Technical debt and open items

Status: current

**EN:** Single register of debt accumulated across steps. Add a row whenever a step leaves something unverified, deferred or decided "good enough"; the end-of-project sweep (and each step close, premise 8) walks this file. Do not duplicate ADR text: link it. Columns: ID, step, item, why it is debt, how to close it, status (`open` / `done <date>` / `dropped <reason>`).
**ES:** Registro único de la deuda acumulada por paso. Agregar una fila cuando un paso deja algo sin verificar, diferido o resuelto "alcanza así"; el barrido final del proyecto (y cada cierre de paso, premisa 8) recorre este archivo. No copiar el texto de los ADR: enlazarlo.

## Abiertos / Open

| ID | Paso / Step | Ítem / Item | Por qué es deuda / Why | Cómo cerrarlo / How to close | Estado |
|----|----|----|----|----|----|
| TD-01 | 14 | Índice `(MemberId, Start)` en reservas | La postmortem muestra que sin los índices de miembro/reportes la consulta lee 5x más (87 mil lecturas lógicas); falta un índice que cubra el caso | Migración + test; repetir flujo completo (premisa 13). `docs/postmortems/2026-12-14-missing-member-index.md` | open |
| TD-02 | 14 | Span de EF para el tiempo de lectura | El span de SQL termina en `ExecuteReader`; un scan leído después queda como hueco de ~75-90 ms sin span | Interceptor de comandos de EF que mida hasta el cierre del reader | open |
| TD-03 | 14 | Alerta de lock-wait | La falla provocada fue lentitud por bloqueos (todos los pedidos del mismo miembro) y ninguna alerta los mira | Métrica de espera de locks + regla en `deploy/observability/gen-alerts.js` | open |
| TD-04 | 14 | Verificar uso de índices antes de borrar uno | El borrado de índices "redundantes" causó la falla | Chequeo de uso (DMV) en revisión de migraciones | open |
| TD-05 | 14 | Application Insights y KQL reales; muestreo por cola; exemplars | Solo documentado/apagado (premisa 17) | Con presupuesto: workspace, exportador de Azure Monitor, `docs/costs.md` primero; crear-probar-destruir | open |
| TD-06 | 14 | Collector OTLP sin autenticación y navegador exportando directo | Solo aceptable en local | Pasar por el origen de la API o un gateway autenticado | open |
| TD-07 | 14 | `BookingsCreated` cuenta antes del commit | Un rollback cuenta mal; sirve para tasa, no para contabilidad | Contar tras el commit (o evento del outbox) | open |
| TD-08 | 14 | p95 interpolado (sin bucket de 300 ms) | El SLO-2 usa un valor interpolado | Vista con buckets explícitos en el histograma HTTP | open |
| TD-09 | 14 | `overrides` de npm para `@opentelemetry/api` | Versiones del ecosistema desfasadas | Quitar el override cuando SDK e instrumentaciones converjan | open |
| TD-10 | 14 | Formato CRLF/LF mezclado: `dotnet format --verify-no-changes` falla en todo el repo | Preexistente, no se aplica en CI | Normalizar con `.gitattributes`/`dotnet format` en un cambio aparte | open |
| TD-11 | 13 | NFR-44: la spec dice "por versión, digests registrados" y el deploy promueve por etiqueta | Decisión de Patricio (ADR-014), el despliegue por digest no existe | Fijar el digest en el deploy o dejar la spec como está | open |
| TD-12 | 13 | `.trivyignore` con excepciones que vencen el 2026-12-27 | Si vencen sin retirar, el escaneo falla o esconde CVEs | Retirarlas si hay imágenes base corregidas | open (vence 2026-12-27) |
| TD-13 | 13 | Sin probar: falla forzada en prod, canary y blue-green reales, SonarCloud, Azure Pipelines (descartado) | Ver ADR-014 | Con enrutador de tráfico / presupuesto | open |
| TD-14 | 12 | Bicep nunca desplegado; identidades administradas, Key Vault, App Configuration, KEDA, Azure SQL free y Static Web Apps sin probar | Premisa 17; compila pero un deploy real puede rechazar valores | `docs/costs.md` (presupuesto) y `deploy/bicep/README.md`; crear-probar-destruir | open |
| TD-15 | 12 | Migraciones en producción: `MigrateOnStartup=false`, paso manual | No automatizado | Paso de despliegue con identidad con permisos de esquema | open |
| TD-16 | 11 | Compose sin healthchecks en imágenes chiseled; `sa` solo local | Aceptado en local | Healthcheck por sidecar o probe externo si hace falta | open |
| TD-17 | 10 | Crear tenants y administrar dead-letter exige TenantAdmin de cualquier tenant (BR-60) | Falta un rol de plataforma | Rol de plataforma o scope aparte | open |
| TD-18 | 10 | Sin BFF con cookies; Entra ID por configuración sin probar | Ver ADR-011/013 | Decidir en paso de seguridad (21) | open |
| TD-19 | 7 | Stryker: 153 mutantes sobrevivientes sin analizar | Ver `docs/testing-strategy.md` | Analizarlos (lo hace Patricio) y reforzar tests | open |
| TD-20 | Todos | Videos y cobertura sin práctica listados en `private/GAPS.md` | No es deuda de código sino de aprendizaje | Seguir `private/GAPS.md` | open |
| TD-21 | 15 | Sin reingesta automática al cambiar una política | Alcance del paso | CERRADO el 2026-12-14: revisión por hash cada `Ai:ReindexMinutes` (5), con test; ADR-016 punto 10 | closed |
| TD-22 | 15 | Proveedor Anthropic registrado pero sin llamada real; comparación de costo entre proveedores sin correr | DESCARTADO por Patricio (2026-12-14): no hay clave ni free tier (premisa 16); OpenAI tampoco | No se hace. Si algún día hay clave, probar con tope de gasto | discarded |
| TD-23 | 15 | Evaluación con modelo real opt-in y tokens por consulta sin medir | Minutos y Ollama en el runner | CERRADO el 2026-12-14: tokens medidos (711 de entrada y 560 de salida por pregunta, `docs/ai.md`); la evaluación real queda manual por diseño (el CI usa el cliente determinista, sin Ollama en el runner) | closed |
| TD-25 | 15B | faro-ai no está en `deploy/bicep` (Azure Container Apps) | Premisa 17: Bicep se escribe y valida, nunca se despliega; los demás servicios ahí tampoco se verificaron | Al barrido final: agregarlo como los otros dos, o dejarlo fuera con motivo | open |
| TD-26 | 15B | La cadena completa API a faro-ai con Python real solo se prueba en Compose (e2e); los tests de la API usan un handler en lugar de faro-ai | Evitar un contenedor Python dentro de las pruebas de integración de .NET | Los e2e con `FARO_E2E_CONTAINERS=1` y `AI_PROVIDER=Fake` cubren la cadena (2026-12-15) | accepted |
| TD-27 | 15B | Streaming SSE de respuestas y lectura de notebooks no hechos | El front no lo necesita; el roadmap los nombra en el temario | Si el front pide streaming, agregar un endpoint SSE en faro-ai | open |
| TD-28 | 15B | Los gates de Trivy (`ci.yml` y `cd.yml`) omiten el directorio del paquete `anthropic` (`--skip-dirs`) | Un docstring de ejemplo del SDK (`{*****}`) se detecta como clave GCP en varios archivos: falso positivo; omitir de a un archivo no alcanza | Revisar al subir la versión del SDK o de Trivy; si se usa la API real de Anthropic (TD-22), reemplazar por una regla de secretos acotada | open |
| TD-29 | 15B | faro-ai se publica en ghcr pero queda apagado en el cluster (`ai.enabled: false` en dev y prod); el humo solo lo verifica si existe | Decisión de costo y recursos: el cluster kind es local y un modelo real no corre ahí; con Fake no aporta | Decidido por Patricio el 2026-12-15: se deja apagado. Reabrir si se quiere que el CD pruebe la cadena de IA (prender `ai.enabled` con Fake en dev y pgvector) | accepted |
| TD-30 | 15C | El tope de tokens por hora vive en memoria de cada réplica de faro-ai (con varias réplicas el tope real es el tope por réplica) | Una sola réplica en este proyecto; Redis ya existe pero faro-ai no lo usa | Si faro-ai escala a más de una réplica, mover el contador a Redis | open |
| TD-31 | 15C | La grabación de la corrida real (`tests/evals/recorded.json`) se regenera a mano, en local con Ollama, tras cualquier cambio de prompt, dataset o etiquetas; CI solo avisa que está vieja | CI no tiene modelo (premisa 16, sin gasto); el hash de entradas evita que un prompt peor pase sin evaluarse | Si hubiera un runner con GPU, correr la evaluación real en CI | accepted |
| TD-32 | 15C | 4 casos del dataset son `realOnly`: el modelo determinista extractivo repite el fragmento envenenado, así que solo se juzgan en la corrida real grabada | El doble determinista valida el pipeline, no la calidad del lenguaje | Sumar más casos con el modelo real al crecer el dataset | accepted |
| TD-33 | 15C | Sin Langfuse (solo OpenTelemetry), sin caché de prompts ni streaming; fine-tuning, vLLM y multimodal solo como concepto | Decisión de Patricio (trazas a Tempo/Grafana) y costo mínimo; el front no pide streaming | Reabrir si se necesita revisar trazas de modelos con una UI específica | accepted |
| TD-34 | 15C | Con `gemma4:12b`, los casos `tool-availability-nido` y `tool-fixed-tenant` fallan en la grabación real: tras llamar a la herramienta el modelo a veces responde «No lo sé» | El gate exige 85 % (pasa con 95 %); un modelo local de 12 B sigue mal las instrucciones de herramienta | Probar otro modelo o instrucciones más cortas; regrabar con `test_eval_real.py` | open |
| TD-24 | 15 | 2 e2e de booking-flow fallaban fuera de Compose: sin broker real la reserva no pasa a Confirmada. Verificado: fallan igual en main, no es del paso 15 | La suite completa necesita el stack de Compose (emulador de Service Bus) | Correr `FARO_E2E_CONTAINERS=1` contra Compose con `AI_PROVIDER=Fake`: 30 ok, 1 salteado (2026-12-14) | closed |
| TD-35 | 16 | AWS real nunca se usó: no se probó el cumplimiento de IAM, ni la llamada a Bedrock, ni los costos, ni las cuotas | DESCARTADO por Patricio (2026-12-16): no se usa AWS; todo corrió en Floci (premisas 16 y 17) | No se hace. Si algún día hubiera cuenta: presupuesto con alerta, `aws sso login`, `emulator_url` vacío, un ciclo crear-probar-destruir (`deploy/terraform/README.md`), y confirmar antes el id y la región del modelo de Bedrock | discarded |
| TD-36 | 16 | Red sin NAT: las tareas tienen IP pública, salida abierta a 443 y no hay VPC flow logs ni VPC endpoints (3 hallazgos de Trivy aceptados con comentario en el código) | Sin NAT Gateway porque cobra por hora (lo pide el roadmap) | En un entorno de pago: VPC endpoints (SQS, ECR, logs, Secrets Manager) o NAT, subredes privadas y flow logs | accepted |
| TD-37 | 16 | RDS se probó con PostgreSQL pero Facturación usa SQL Server (`sqlserver-ex` en AWS) | Floci no corre SQL Server: limitación del emulador | La tarea ECS de Facturación sí corre de verdad (imagen en el ECR emulado, cadena de conexión y clave desde Secrets Manager, consume SQS): `deploy/aws-local/ecs-demo.ps1`, 2026-12-16; el motor de RDS no se puede probar en local | accepted |
| TD-38 | 16 | `SqsTransport`: visibilidad fija de 30 s sin extender; un manejador más lento recibe el mensaje dos veces (lo absorbe el inbox) | Alcance del paso; los manejadores actuales tardan milisegundos | Si un manejador tarda más: extender con `ChangeMessageVisibility` mientras corre | accepted |
| TD-39 | 16 | Solo Compose usa SQS (`compose.aws.yaml`); el chart de Helm, kind y `cd.yml` siguen con Service Bus | El paso pide un contenedor que corra en las dos nubes, no un segundo pipeline | Si se quiere SQS en kind: Floci como Deployment y `Messaging__Transport=Sqs` en los values | accepted |
| TD-40 | 17 | Precios de modelos en `docs/system-design-ai.md` vienen de páginas de terceros y la carga es supuesto; sin prueba de carga | No hay modelo real ni cuenta (TD-22, TD-35) | Verificar en la lista oficial y medir tokens con un modelo real si Patricio lo habilita | open |
| TD-41 | 18 | Cuarto entregable (portar una pantalla de Faro a React con IA) no se hizo | Patricio: «no ahora» | Fin de semana con IA en un lab aparte cuando lo decida (lo piden Motum y Nimble Gravity) | open |
| TD-42 | 18 | Llamadas, grabaciones en inglés, demo de 5 min, capacitación y postmortem reales son de Patricio; `docs/client-cases/` solo trae el material | Práctica personal, no código | Patricio las hace y archiva `case-1-onepager.md` y el postmortem | open |
| TD-43 | 19 | El README sigue con «Current state: roadmap step 9» (viejo; v0.16 en realidad) | Reescribirlo cambia contenido existente y no es parte del paso: premisa 21, se pregunta | Hecho 2026-12-16 por orden de Patricio: README reescrito a estado actual | closed |

## Cerrados / Closed

(ninguno todavía / none yet)

## Cómo se usa / How it is used

1. Cierre de paso: agregar filas nuevas y revisar si el paso cerró alguna. / At step close: add new rows and check if the step closed any.
2. Antes de empezar un paso, mirar las filas del mismo tema por si conviene resolverlas junto. / Before a step, scan rows on the same topic.
3. Barrido final: recorrer todas las `open`, decidir con Patricio (hacer, descartar con motivo) y pasarlas a Cerrados. / Final sweep: walk every `open` row with Patricio.
