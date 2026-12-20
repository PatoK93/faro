# Runbook: containers and Kubernetes / Contenedores y Kubernetes

Status: current

**EN:** How to run Faro in containers, what each number in the chart is based on, and how to diagnose three failures provoked on purpose (step 11, UC-80 to UC-86). Measured on 2026-12-11/12 on Docker Desktop (15 GB) with kind v0.33 (Kubernetes 1.37), Traefik 3.8, .NET 10.
**ES:** Cómo correr Faro en contenedores, en qué se basa cada número del chart y cómo diagnosticar tres fallas provocadas a propósito (paso 11, UC-80 a UC-86). Medido el 2026-12-11/12 en Docker Desktop (15 GB) con kind v0.33 (Kubernetes 1.37), Traefik 3.8 y .NET 10.

## 1. Run it / Correrlo

| What / Qué | Command / Comando |
|---|---|
| Compose (Web 4200, API 5080, Billing 5090, faro-ai 5100, Keycloak 8180) | `cd deploy/compose; cp .env.example .env` (fill it, `ACCEPT_EULA=Y` after reading the EULAs) then `docker compose up -d --build`; delete: `docker compose down -v` |
| kind + Helm (Web 4200, Web React 4300, API 5080, Keycloak 8180; delivery cluster: React on 4211 dev and 4221 prod) | `docker compose -f deploy/compose/compose.yaml build`, then `deploy/kind/up.ps1 -AcceptEula`; delete: `deploy/kind/down.ps1` |
| End-to-end against containers / Punta a punta contra contenedores | One command: `tools/e2e-containers.sh` (fresh stack, fake model, high rate limit, random secrets, brought down at the end). By hand: `cd src/Faro.Web; $env:FARO_E2E_CONTAINERS=1; npm run e2e:node24` on a FRESH stack (the tests share state; a second run on the same data fails on taken slots). Raise the limit first: `RATE_LIMIT_PERMIT=100000` (compose) or `-RateLimit 100000` (kind). |
| Load / Carga | `docker run --rm -i -e API=http://host.docker.internal:5080 -e KC=http://host.docker.internal:8180 -e VUS=20 -e DURATION=60s grafana/k6 run - < perf/load.js` |

**EN:** SQL Server, Redis, Keycloak and the emulator use `emptyDir` in kind: deleting the SQL pod wipes every database. After that restart in this order: `redis`, `servicebus`, then `api` and `billing` (`kubectl -n faro rollout restart deploy/...`), or the emulator and the API keep stale state.
**ES:** SQL Server, Redis, Keycloak y el emulador usan `emptyDir` en kind: borrar el pod de SQL borra todas las bases. Después reiniciar en este orden: `redis`, `servicebus`, luego `api` y `billing`.

**EN:** If an antivirus intercepts TLS to localhost (AVG Web Shield did here: `x509: certificate signed by unknown authority`, intermittent), do not disable verification. Run kubectl inside the node and render the chart on the host: `helm template faro deploy/helm/faro -n faro --set ... | docker exec -i faro-control-plane kubectl apply -n faro -f -`, and `docker exec -i faro-control-plane kubectl ...` for the rest. Traefik was installed with Helm before the interception started; with the problem active, render it the same way.
**ES:** Si un antivirus intercepta el TLS a localhost, no desactivar la verificación: kubectl dentro del nodo y el chart renderizado en el host (comando arriba).

## 2. Images / Imágenes (UC-80, NFR-31)

| Image / Imagen | Base | Size in Docker Desktop (uncompressed) / en el nodo (compressed) | User / Usuario |
|---|---|---|---|
| faro-api | `aspnet:10.0-noble-chiseled-extra` | 361 MB / 104 MB | `app` (64198) |
| faro-billing | same / igual | 352 MB / 101 MB | `app` (64198) |
| faro-web | `nginx-unprivileged:stable-alpine` | 91 MB / 26 MB | `nginx` (101) |

**EN:** `chiseled-extra` instead of `chiseled`: the plain one has no ICU and `Microsoft.Data.SqlClient` stops with «Globalization Invariant Mode is not supported»; it also needs the time zones of OD-01. No shell in the image: use `kubectl debug` or a busybox pod to look inside. Layer cache: `Directory.*`, `.editorconfig` and the `.csproj` files are copied before the code, so a code change skips `dotnet restore`.
**ES:** `chiseled-extra` en vez de `chiseled`: la común no trae ICU y SqlClient se detiene; además hacen falta las zonas horarias de OD-01. Sin shell en la imagen. Caché de capas: primero proyectos, después código.

## 3. What each number is based on / En qué se basa cada número (UC-84)

Load: `perf/load.js`, 20 virtual users, `spaces` + `plans` through Traefik, about 1.700 req/s (read endpoints with a token). / Carga: 20 usuarios virtuales, unos 1.700 req/s.

| Measurement / Medición | Value / Valor | Decision / Decisión |
|---|---|---|
| API memory idle / en reposo | 86 a 97 MiB | request 128Mi |
| API memory under load / bajo carga | 117 a 120 MiB (peak) | limit 256Mi: 2x the peak; the OOM test below uses 64Mi |
| API CPU idle / en reposo | 45 a 83 m just after load, a few m at rest | request 100m (HPA reference) |
| API CPU under load / bajo carga | ~1.500 a 1.900 m per pod with 5 pods | **no CPU limit** (throttling adds latency; the node's CPU is shared) |
| Billing memory | 73 a 81 MiB | request 96Mi, limit 192Mi |
| Web (nginx) memory | 15 a 16 MiB | request 16Mi, limit 64Mi |
| Autoscaling / Autoescalado | 2 pods → 5 pods during a 30 s run at 70% of the CPU request; back to 2 after the stabilization window (5 min) | `hpa` 2 to 5 |

**EN:** Memory has a limit and CPU does not on purpose: memory is not compressible (over the limit the kernel kills the process: OOMKilled), CPU is (over its request it only slows down).
**ES:** Memoria con límite y CPU sin límite a propósito: la memoria no se comprime (pasarse mata el proceso), la CPU sí (pasarse solo enlentece).

## 4. Rolling update under load / Rolling update bajo carga (UC-85, NFR-33)

`kubectl -n faro rollout restart deploy/api` while k6 runs 20 users for 60 s, 5 pods:

| | Requests | Failed / Fallidas |
|---|---|---|
| Chart as is: `maxUnavailable: 0`, readiness, `preStop sleep 5`, `terminationGracePeriodSeconds: 40` | 94.845 | **0 (0,00%)** |
| Control: no readiness, no preStop, `maxUnavailable: 100%`, grace 1 s | 26.851 | **2.164 (8,05%)** |

**EN:** What makes it work: (1) `maxUnavailable: 0` and `maxSurge: 1`: a new pod must be Ready before an old one is removed. (2) readiness: the Service only sends traffic to a pod that answers `/health/ready`. (3) `preStop sleep 5`: after the pod is marked Terminating, Traefik and kube-proxy need a few seconds to stop sending it requests; the sleep keeps the app serving meanwhile. (4) After SIGTERM the host stops accepting, finishes in-flight requests and stops the outbox and consumers within `Host:ShutdownSeconds` (25), less than the grace period (40).
**ES:** Qué lo hace posible: (1) un pod nuevo debe estar Ready antes de sacar uno viejo; (2) readiness: el Service solo manda tráfico a quien responde `/health/ready`; (3) `preStop sleep 5`: tras marcar el pod Terminating, Traefik y kube-proxy tardan unos segundos en dejar de enviarle pedidos; (4) tras SIGTERM el host deja de aceptar, termina lo que está en curso y detiene outbox y consumidores en 25 s, menos que los 40 s de gracia.

### From «Kubernetes replaces a pod» to «the new one gets traffic» / Del reemplazo al tráfico nuevo

1. The Deployment controller creates a new ReplicaSet (pod template changed) and scales it up by 1 (`maxSurge`). / Crea un ReplicaSet nuevo y lo sube en 1.
2. The scheduler picks a node; the kubelet pulls the image (cached) and starts the container as user `app`. / El scheduler elige nodo y el kubelet arranca el contenedor.
3. The **startup** probe (`/health/live`, every 3 s, up to 40 tries) waits while the API migrates and seeds; liveness and readiness do not run before it passes. / La probe de arranque espera mientras la API migra.
4. The **readiness** probe (`/health/ready`: database answers) passes: the pod becomes Ready and its IP enters the EndpointSlice of Service `api`; Traefik and kube-proxy pick it up and traffic starts. / Readiness pasa: la IP entra al EndpointSlice y llega tráfico.
5. Only now the controller scales the old ReplicaSet down by 1 (`maxUnavailable: 0`): the old pod gets a deletion timestamp, goes out of the EndpointSlice, and the kubelet runs `preStop` (sleep 5). / Recién ahí baja el ReplicaSet viejo.
6. SIGTERM reaches the app: stops accepting, finishes in-flight requests, stops the outbox and consumers; if it takes more than 40 s the kubelet sends SIGKILL. / SIGTERM; si pasa de 40 s, SIGKILL.
7. Steps 1 to 6 repeat until all pods are new. / Se repite hasta que todos son nuevos.

## 5. Three provoked failures / Tres fallas provocadas (UC-86)

### 5.1 OOMKilled

**EN:** Provoked with `kubectl -n faro set resources deploy/api --requests=memory=32Mi --limits=memory=64Mi`.
**ES:** Provocada bajando el límite de memoria a 64Mi.

| Symptom / Síntoma | Command / Comando | Cause / Causa | Fix / Arreglo |
|---|---|---|---|
| New pod `CrashLoopBackOff`, restarts grow; the old pods keep serving (rollout stalls, `maxUnavailable: 0`) | `kubectl -n faro get pods`; `kubectl -n faro describe pod <pod>` shows `Last State: Terminated, Reason: OOMKilled, Exit Code: 137` | The process used more memory than the limit (64Mi < the 86 to 120 MiB measured); the kernel killed it | Raise the limit from a measurement (section 3), or find the leak; `kubectl rollout undo deploy/api` to go back |

Exit code 137 = 128 + 9 (SIGKILL). 143 = 128 + 15 (SIGTERM: the kubelet stopped it, e.g. a failed probe). / 137 = SIGKILL; 143 = SIGTERM (el kubelet lo detuvo, p. ej. una probe).

### 5.2 Readiness fails: pods out of the Service / Readiness falla: pods fuera del Service

**EN:** Provoked with `kubectl -n faro scale deploy/sql --replicas=0` (the dependency of `/health/ready`).
**ES:** Provocada apagando SQL Server.

| Symptom / Síntoma | Command / Comando | Cause / Causa | Fix / Arreglo |
|---|---|---|---|
| Every API call returns **503** `no available server` (Traefik); pods `0/1 Running` with **0 restarts** | `kubectl -n faro get pods`; `kubectl -n faro get endpointslices -l kubernetes.io/service-name=api` (no ready endpoint); `describe pod` shows `Readiness probe failed ... 503` | readiness says «I cannot serve» because the database does not answer; liveness (`/health/live`) still passes, so nothing is restarted (restarting would not fix a database) | Bring the database back. In this local cluster its data is `emptyDir` and is gone: restart `api` and `billing` so they migrate again (section 1) |

**EN:** This is the difference liveness vs readiness: liveness answers «should the kubelet restart me?», readiness answers «should the Service send me traffic?». A liveness that looked at the database would have restarted all five pods for nothing.
**ES:** Liveness responde «¿me reinicia el kubelet?»; readiness responde «¿el Service me manda tráfico?». Un liveness que mirara la base habría reiniciado los cinco pods sin arreglar nada.

### 5.3 ImagePullBackOff

**EN:** Provoked with `kubectl -n faro set image deploy/api api=faro-api:nope`.
**ES:** Provocada con una imagen inexistente.

| Symptom / Síntoma | Command / Comando | Cause / Causa | Fix / Arreglo |
|---|---|---|---|
| New pod `ErrImagePull` then `ImagePullBackOff`; the rollout never finishes (`error: timed out waiting for the condition`); old pods stay | `kubectl -n faro get pods`; `describe pod` → Events `Failed to pull image "faro-api:nope"` | The tag does not exist in the node or in a registry (in kind: `kind load docker-image` was not run) | `kubectl -n faro rollout undo deploy/api`; fix the tag or load the image |

**EN:** A missing required variable behaves like the OOM case from outside (`CrashLoopBackOff`, exit code 1 or 134): `kubectl logs <pod> --previous` shows the exception.
**ES:** Una variable obligatoria faltante se ve como el caso OOM desde afuera: `kubectl logs <pod> --previous` muestra la excepción.

### Found while testing / Hallado probando

- **EN:** `$(VAR)` in a Kubernetes `env` value is only expanded for variables declared **before** it; with the secret declared after, the connection string kept the literal text and SQL Server answered «Login failed» (pods never became ready: the startup probe killed them with exit 143). Fixed in the chart (`SQL_PASSWORD` first).
  **ES:** `$(VAR)` solo se expande con variables declaradas antes; con el orden al revés la cadena quedó literal y SQL rechazó el ingreso.
- **EN:** Changing a ConfigMap read with `envFrom` does not restart pods; the chart adds a `checksum/config` annotation so a values change rolls them.
  **ES:** Un cambio de ConfigMap por `envFrom` no reinicia pods; el chart agrega la anotación `checksum/config`.
- **EN:** In the Production environment there is no Scalar UI (development only): the end-to-end test for it is skipped with `FARO_E2E_CONTAINERS=1`.
  **ES:** En Production no hay UI Scalar (solo desarrollo): ese test se omite con `FARO_E2E_CONTAINERS=1`.

## 6. Azure and emulators / Azure y emuladores (step 12, UC-95, UC-97)

**EN:** Nothing runs in Azure (see [ADR-013](adr/ADR-013-azure-iac.md)). Local equivalent: `pwsh tools/azure/reset-local.ps1` deletes volumes and recreates SQL Server, the Service Bus emulator, Redis, Keycloak, API, Billing and Web. Check the infrastructure code: `pwsh tools/azure/validate.ps1`. Flip the cache flag without restarting: change `FeatureManagement:availability-cache` in the configuration source (App Configuration in Azure; in local, an environment variable `FeatureManagement__availability-cache=false` on the next start). When there is budget: [costs](costs.md), then `deploy/bicep/README.md`.
**ES:** Nada corre en Azure. Equivalente local: `tools/azure/reset-local.ps1` borra volúmenes y recrea todo. Validar el código de infraestructura: `tools/azure/validate.ps1`. Cambiar el flag de la caché sin reiniciar: cambiar `FeatureManagement:availability-cache` en la fuente de configuración (App Configuration en Azure).

## 7. Observability / Observabilidad (step 14, UC-113 to UC-116)

**EN:** Grafana http://localhost:3000 (admin / admin) after `docker compose up -d`. From an alert to the cause: see "Alerts and the postmortem flow" in [observability.md](observability.md#alerts-and-the-postmortem-flow). The provoked failure and its fix are in [postmortems/2026-12-14-missing-member-index.md](postmortems/2026-12-14-missing-member-index.md); to repeat it: `tools/sql/fault-missing-index.sql`, run `perf/booking.js`, then `tools/sql/fault-restore.sql` and `tools/sql/fault-cleanup.sql`.
**ES:** Grafana en http://localhost:3000 (admin / admin) tras `docker compose up -d`. De la alerta a la causa: ver «Alerts and the postmortem flow» en observability.md. La falla provocada y su arreglo están en el postmortem; para repetirla: los scripts `tools/sql/fault-*.sql` y `perf/booking.js`.

## 8. AWS locally / AWS en local (step 16, UC-143 to UC-149)

**EN:** Whole system with Amazon SQS (Floci) instead of Service Bus, no cloud and no account: `docker compose -f deploy/compose/compose.yaml -f deploy/compose/compose.aws.yaml up -d --build` (needs `.env` as in section 1; `AI_PROVIDER=Fake RATE_LIMIT_PERMIT=100000` for the end-to-end run). The `infra` job applies `deploy/terraform` first (queues, dead-letter queues, IAM roles), then API and Billing start with `Messaging__Transport=Sqs`. Look at the queues: `docker run --rm --network faro_default -e AWS_ACCESS_KEY_ID=test -e AWS_SECRET_ACCESS_KEY=test -e AWS_DEFAULT_REGION=us-east-1 amazon/aws-cli --endpoint-url http://floci:4566 sqs list-queues`. Down: `docker compose -f deploy/compose/compose.yaml -f deploy/compose/compose.aws.yaml down -v`. The whole AWS stack (VPC, RDS, ECS, ECR, Secrets Manager) is applied and destroyed with `deploy/terraform/README.md`; `pwsh deploy/aws-local/ecs-demo.ps1` does it end to end with Billing running as an ECS task (about 4 minutes, destroys everything at the end). Broker tests: `FARO_TEST_REAL_BROKER=1 dotnet test --filter SqsBrokerTests` (own Floci container) or `FARO_TEST_SQS=http://localhost:4566`. Dead letters: the same endpoints and `tools/dead-letters.ps1` as with Service Bus.
**ES:** El sistema entero con Amazon SQS (Floci) en lugar de Service Bus, sin nube ni cuenta: comando arriba. El job `infra` aplica `deploy/terraform` primero; después API y Facturación arrancan con `Messaging__Transport=Sqs`. El stack completo de AWS se aplica y destruye con `deploy/terraform/README.md`. Pruebas del broker: comando arriba. Bajar con `down -v`.

## 9. Maintenance, relocation and monthly fees / Mantenimiento, reubicación y cuotas mensuales (gaps step 3, BR-07, BR-57, BR-58)

**EN:** Staff screens `/mantenimiento` and `/cuotas` (Operator or TenantAdmin). Putting a space under maintenance flags the not-yet-started bookings (`NeedsRelocation`); each is moved to a free space of the same type and location (`POST /bookings/{id}/relocate`) or cancelled with reason Maintenance (full refund, BR-33). Ending the maintenance clears the flags. The recurring Hangfire job `issue-monthly-fees` runs on day 1 at 00:00 UTC (`Jobs:MonthlyFeeCron`) and asks Billing for one invoice per member with a priced plan; a second run charges nothing (BR-54). A rejected fee stays `Voided` with its reason and no number (BR-51); `POST /monthly-invoices/{id}/retry` charges it again with a new idempotency key (UC-216).
**ES:** Pantallas del personal `/mantenimiento` y `/cuotas`. Poner un espacio en mantenimiento marca las reservas que no empezaron; cada una se mueve a un espacio libre del mismo tipo y sede o se cancela con motivo Mantenimiento (reembolso total). Terminar el mantenimiento limpia las marcas. El job recurrente `issue-monthly-fees` corre el día 1 a las 00:00 UTC y pide a Facturación una factura por miembro con plan con precio; una segunda corrida no cobra nada. Una cuota rechazada queda Anulada con su motivo y sin número; el reintento la cobra con otra clave.

| Check / Chequeo | How / Cómo |
|---|---|
| Job registered / Job registrado | Hangfire dashboard `/hangfire` → Recurring → `issue-monthly-fees`; failed runs raise the failed-jobs alert (TD-68). |
| Run it by hand / Correrlo a mano | Dashboard → Trigger; safe to repeat. / seguro de repetir. |
| Cache after maintenance / Caché | Availability keys of the space are invalidated on start, end and relocate (`FlagBookingsOnMaintenance`, `RelocateBookingHandler`); proven in `RelocationAndMonthlyFeeTests`. |

## 10. Catalog output cache and Idempotency-Key / Caché de salida del catálogo e Idempotency-Key (gaps step 5, UC-219, UC-220)

**EN:** Locations, spaces, plans and the cancellation policy are read through a 60 s output cache (`faro:oc:*` keys and `faro:oc:tag:catalog:{tenantId}` sets in Redis; in memory when `Redis:Enabled=false`). Every API write to the catalog evicts that tenant. If a catalog read looks stale: (1) did the change come through the API? A direct SQL edit is not seen for up to 60 s; (2) is Redis down? Reads then go to SQL, so staleness cannot come from Redis; (3) clear one tenant with `redis-cli --scan --pattern 'faro:oc:*'` and `DEL` of the keys, or wait 60 s. `POST /bookings` answers 400 for an `Idempotency-Key` that is empty, longer than 200 characters, not visible ASCII, or sent twice.
**ES:** Sedes, espacios, planes y la política de cancelación se leen por una caché de salida de 60 s (claves `faro:oc:*` y sets `faro:oc:tag:catalog:{tenantId}` en Redis; en memoria con `Redis:Enabled=false`). Toda escritura del catálogo por la API borra ese tenant. Si una lectura parece vieja: (1) ¿el cambio pasó por la API? Un cambio directo en SQL tarda hasta 60 s; (2) ¿Redis caído? Entonces las lecturas van a SQL, así que lo viejo no viene de Redis; (3) limpiar un tenant con `redis-cli --scan --pattern 'faro:oc:*'` y `DEL`, o esperar 60 s. `POST /bookings` da 400 con un `Idempotency-Key` vacío, de más de 200 caracteres, que no sea ASCII visible o enviado dos veces.

| Check / Chequeo | How / Cómo |
|---|---|
| What is cached / Qué está en caché | `docker compose exec redis redis-cli --scan --pattern 'faro:oc:*'` |
| Cursor listing / Listado por cursor | `GET /api/v1/tenants/{id}/bookings/feed?limit=2`, then `&cursor=` with `nextCursor`; ends when `nextCursor` is null. / hasta que `nextCursor` sea null. |

## 11. Row-level security (gaps step 6, UC-222, UC-223) / Seguridad por fila

**EN:** If a query run by hand returns no rows, the session has no tenant: `EXEC sp_set_session_context N'TenantId', '<tenant guid>';` for one tenant or `N'CrossTenant', 1` for an operator view of all (never in application code except the jobs). Check the policy: `SELECT name, is_enabled FROM sys.security_policies;` (`TenantPolicy`, enabled). Error 33504 means a write for another tenant was refused: look for a handler that forgot `UseTenant`. Slow commands: search the API log for `Slow SQL command`; the threshold is `Database__SlowCommandMs`.
**ES:** Si una consulta a mano no devuelve filas, la sesión no tiene tenant: `EXEC sp_set_session_context N'TenantId', '<guid>';` para un tenant o `N'CrossTenant', 1` para ver todo como operador (nunca en código de la aplicación salvo los jobs). Ver la política: `SELECT name, is_enabled FROM sys.security_policies;`. El error 33504 es una escritura rechazada a nombre de otro tenant: buscar un manejador que olvidó `UseTenant`. Comandos lentos: buscar `Slow SQL command` en el log; el umbral es `Database__SlowCommandMs`.

## 12. Platform operator (gaps step 10, BR-63, UC-228 to UC-230) / Operador de plataforma

**EN:** Creating tenants, listing them, the Hangfire dashboard and the dead-letter admin need the `PlatformAdmin` role (ADR-038); a TenantAdmin gets 403. Local: the Keycloak realm user `paula` (no tenant; password in `tools/keycloak/make-realm.mjs`) gets a token from the `faro-tests` client; `GET /api/v1/platform/tenants` returns the tenants with counts. Entra ID: `pwsh tools/entra/setup.ps1 -AssignMe Platform`. Every call leaves a log line `Platform access: METHOD /path by <sub>`: search the API log for "Platform access". A tenant admin who now gets 403 on `POST /tenants` is the expected change, not a bug.
**ES:** Crear tenants, listarlos, el dashboard de Hangfire y la administración de dead-letter exigen el rol `PlatformAdmin` (ADR-038); un TenantAdmin recibe 403. Local: el usuario `paula` del realm (sin tenant) saca un token del cliente `faro-tests`; `GET /api/v1/platform/tenants` devuelve los tenants con conteos. Entra ID: `-AssignMe Platform`. Cada llamada deja una línea de log `Platform access`. Que un admin de tenant reciba 403 en `POST /tenants` es el cambio esperado, no un error.
