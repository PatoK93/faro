#!/usr/bin/env bash
# Front end-to-end run against the whole system in containers, ready to use: fresh stack, fake model (no Ollama), rate limit raised, random per-run secrets, brought down at the end.
# Corrida e2e del front contra todo el sistema en contenedores, lista para usar: stack nuevo, modelo falso (sin Ollama), límite de tasa alto, secretos aleatorios por corrida, se baja al terminar.
# Usage / Uso: tools/e2e-containers.sh [angular|react]   (default angular; react runs the shared Angular specs and the React ones against web-react, step 23 / por defecto angular; react corre los specs compartidos y los propios contra web-react, paso 23). Docker running, node 24 on PATH / Docker corriendo, node 24.
# The two fronts book the same slots, so each run needs its own fresh stack. / Los dos fronts reservan las mismas franjas: cada corrida necesita su stack nuevo.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT/deploy/compose"
# Relative env file: works the same with Git Bash on Windows and on Linux. / Archivo relativo: igual en Git Bash de Windows y en Linux.
trap 'cd "$ROOT/deploy/compose" && { docker compose --env-file .env.e2e down -v >/dev/null 2>&1 || true; rm -f .env.e2e; }' EXIT
# The EULAs of SQL Server and the Service Bus emulator were accepted by the project owner (2026-12-10). / El dueño del proyecto aceptó los EULA (2026-12-10).
{
  echo "SQL_PASSWORD=Aa1-$(openssl rand -hex 16)"; echo "KC_ADMIN_PASSWORD=$(openssl rand -hex 16)"; echo "SERVICE_KEY=$(openssl rand -hex 32)"
  echo "ACCEPT_EULA=Y"; echo "AI_PROVIDER=Fake"; echo "RATE_LIMIT_PERMIT=100000"
} > .env.e2e
docker compose --env-file .env.e2e up -d --build
for _ in $(seq 1 90); do
  curl -sf http://localhost:5080/health/ready >/dev/null && curl -sf http://localhost:4200/healthz >/dev/null && curl -sf http://localhost:4300/healthz >/dev/null && curl -sf http://localhost:5100/health/ready >/dev/null && curl -sf http://localhost:8180/realms/faro/.well-known/openid-configuration >/dev/null && curl -sf http://localhost:5090/health/live >/dev/null && ready=1 && break
  sleep 5
done
[ "${ready:-}" = 1 ] || { docker compose --env-file .env.e2e logs --tail=50; exit 1; }
case "${1:-angular}" in
  react) cd "$ROOT/src/Faro.Web" && FARO_E2E_CONTAINERS=1 npm run e2e:react ;;
  *) cd "$ROOT/src/Faro.Web" && FARO_E2E_CONTAINERS=1 npm run e2e:node24 ;;
esac
