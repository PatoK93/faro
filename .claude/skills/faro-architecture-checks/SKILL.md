---
name: faro-architecture-checks
description: Run Faro's step 25 checks locally - gateway (YARP) and Polly tests, Hangfire job tests, the MCP agent tests, the Aspire AppHost build, the container end-to-end through the gateway, and the stage4-architecture lab. Use before closing a change that touches src/Faro.Gateway, services/faro-agent, src/Faro.AppHost, the Hangfire jobs or the Redis cache pipeline. / Correr los controles del paso 25 en local.
---

# Faro architecture checks / Controles de arquitectura

Needs Docker (SQL Server and Redis come from Testcontainers) and Node 24 for the end-to-end. `-p:OutputPath=...` is the AVG workaround (TD-46); keep it inside the repo (`D:/Faro/artifacts/...`, git-ignored) so tests that look for the repo root still find it. / Necesita Docker y Node 24; el `OutputPath` es el rodeo de AVG.

1. **Gateway:** `dotnet test --project tests/Faro.Gateway.Tests -p:OutputPath=D:/Faro/artifacts/gw/` - forwards status, body, token and trace unchanged; 503 problem+json, circuit opens and closes (NFR-105, NFR-106).
2. **Agent:** `dotnet test --project tests/Faro.Agent.Tests -p:OutputPath=D:/Faro/artifacts/agent/` - reads free, never books without a yes, a conversation belongs to its token, another replica answers an approval through Redis (NFR-108). It also runs the same flow against a real local Ollama model when one answers (`FARO_TEST_OLLAMA_MODEL`, default `gemma4:12b`).
3. **API (Hangfire and Redis):** `dotnet test --project tests/Faro.Api.Tests -p:OutputPath=D:/Faro/artifacts/api/ --filter-class "Faro.Api.Tests.JobsTests" --filter-class "Faro.Api.Tests.RedisResilienceTests" --filter-class "Faro.Api.Tests.ApiTests"` (NFR-106, NFR-107). A change to the API contract also needs the snapshot test (`Front_openapi_snapshot_matches_the_api_contract`).
4. **AppHost:** `dotnet build src/Faro.AppHost` (NFR-110). To look at it: `dotnet run --project src/Faro.AppHost` (Docker running; opens the Aspire dashboard). It is development only (ADR-025).
5. **Front through the gateway (NFR-109):** `bash tools/e2e-containers.sh angular` and then `react` (a fresh stack each; the gateway holds port 5080). Bring down after (premise 19).
6. **Lab:** `dotnet test --solution D:\dotnet-labs\stage4-architecture\stage4-architecture.slnx` - event sourcing and strangler; the one-cent difference is the intended decimal rule (TD-70 decided).
6b. **Chart and policy:** `helm lint deploy/helm/faro -f deploy/helm/faro/env/<dev|prod|gitops>.yaml --set secrets.existingSecret=x` and `powershell -File deploy/policy/check.ps1` (the gateway is in the chart, TD-66); a real check is `tools/delivery/build-images.ps1` + `deploy.ps1 -Env dev` on the delivery cluster, with `FARO_KUBE_VIA_DOCKER=1` if AVG breaks kubectl TLS.
7. **Compose:** `ACCEPT_EULA=Y SQL_PASSWORD=x SERVICE_KEY=x KC_ADMIN_PASSWORD=x docker compose -f deploy/compose/compose.yaml config -q`.
