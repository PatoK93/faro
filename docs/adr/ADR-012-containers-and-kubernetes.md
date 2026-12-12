# ADR-012: Containers and Kubernetes / Contenedores y Kubernetes

Status: current

Date / Fecha: 2026-12-11. Step / Paso: 11 (v0.11). Spec: UC-80 to UC-86, NFR-31 to NFR-36, FE-15, FE-16.

## Decisions / Decisiones

1. **EN:** One image per process (API, Billing, Web), multi-stage, minimal base, non-root. .NET on `aspnet:10.0-noble-chiseled-extra` (ICU and time zones are needed: SqlClient and OD-01), Web on `nginx-unprivileged`. **ES:** Una imagen por proceso, multi-stage, base mínima, sin root.
2. **EN:** The Web image is the same for compose and kind: URLs stay `localhost:4200/5080/8180` (kind publishes them with `extraPortMappings` and NodePorts). No runtime configuration in the front for now; a real deployment (step 12) rebuilds it with its own `environment.ts`. **ES:** La imagen Web es la misma en compose y kind; sin config en tiempo de ejecución por ahora.
3. **EN:** `/health/live` (process only) and `/health/ready` (database) in API and Billing; graceful shutdown with `Host:ShutdownSeconds` (25) below the pod grace period (40). **ES:** Salud y apagado ordenado.
4. **EN:** `Auth:MetadataAddress` is optional and separate from `Auth:Authority`: inside the cluster the API reads Keycloak at `http://keycloak:8080` while tokens carry the issuer the browser saw (`KC_HOSTNAME`). **ES:** La dirección de metadatos es opcional y aparte del emisor.
5. **EN:** Helm chart `deploy/helm/faro`; dependencies (SQL Server, Redis, Keycloak, Service Bus emulator) inside the same chart behind `deps.enabled`, for local use only. Secrets never in the chart: `--set` or `existingSecret`. **ES:** Chart con dependencias locales opcionales; secretos solo por parámetro.
6. **EN:** Ingress controller: **Traefik**. The roadmap teaches Ingress with ingress-nginx; the Kubernetes project announced its retirement for March 2026 (no more fixes). The Ingress concept and resource are unchanged; only the controller differs. Gateway API is the successor and stays for step 12 or later. Premise 14: said explicitly. **ES:** Traefik en vez de ingress-nginx (retirado en marzo de 2026); el concepto de Ingress no cambia.
7. **EN:** CPU requests from measurements, **no CPU limit**, memory limit 2x the measured peak (runbook section 3). **ES:** Requests medidos, sin límite de CPU, límite de memoria 2x el pico.
8. **EN:** kind (free, local) instead of AKS, as the roadmap and premise 16 say; nothing in the cloud was created. **ES:** kind en vez de AKS; nada se creó en la nube.

## Not applied / No aplicado

- **EN:** Dockerfiles do not publish with `dotnet publish /t:PublishContainer` (the SDK container build): the explicit Dockerfile is what the roadmap teaches (multi-stage, layers) and what most job postings ask. **ES:** Se usa Dockerfile explícito, no `PublishContainer`.
- **EN:** No `docker compose` healthchecks on the chiseled images (no shell, no curl): Kubernetes probes use `httpGet`; compose only waits for SQL Server and Redis. **ES:** Sin healthchecks de compose en las imágenes chiseled.
- **EN:** `sa` login in compose and chart: local throwaway only; step 12 uses managed identity. **ES:** Login `sa` solo local.
