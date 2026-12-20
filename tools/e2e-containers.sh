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
# E2E_PW_ARGS passes options to Playwright, e.g. --retries=2 on a PC where Docker networking drops connections at random. / E2E_PW_ARGS pasa opciones a Playwright, p. ej. --retries=2 en una PC donde la red de Docker corta conexiones al azar.
# E2E_COMPOSE_ARGS lets a run skip what a busy port blocks, e.g. --scale agent=0 when another cluster holds 5110. / E2E_COMPOSE_ARGS deja saltear lo que bloquea un puerto ocupado.
docker compose --env-file .env.e2e up -d --build ${E2E_COMPOSE_ARGS:-}
for _ in $(seq 1 90); do
  curl -sf http://localhost:5080/health/ready >/dev/null && curl -sf http://localhost:4200/healthz >/dev/null && curl -sf http://localhost:4300/healthz >/dev/null && curl -sf http://localhost:5100/health/ready >/dev/null && curl -sf http://localhost:8180/realms/faro/.well-known/openid-configuration >/dev/null && curl -sf http://localhost:5090/health/live >/dev/null && ready=1 && break
  sleep 5
done
# Keycloak answers its discovery document long before its first login page (with its CSS and JS) is ready for a browser: the first tests timed out on it. Warm up the same page the front asks for (PKCE is enforced, so the request carries a challenge) and its assets.
# Keycloak responde el documento de descubrimiento mucho antes de que su primera página de login (con CSS y JS) esté lista para un navegador: los primeros tests vencían ahí. Se calienta la misma página que pide el front (PKCE es obligatorio, por eso lleva challenge) y sus recursos.
KC=http://localhost:8180
login="$KC/realms/faro/protocol/openid-connect/auth?client_id=faro-web&response_type=code&scope=openid&redirect_uri=http://localhost:4200/&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256"
for _ in $(seq 1 24); do
  page=$(curl -sfL "$login") && echo "$page" | grep -q 'id="username"' && {
    for r in $(echo "$page" | grep -oE '(href|src)="[^"]+\.(css|js)[^"]*"' | cut -d'"' -f2 | sed 's/&amp;/\&/g'); do curl -s -o /dev/null "$KC$r"; done
    break
  }
  sleep 5
done
[ "${ready:-}" = 1 ] || { docker compose --env-file .env.e2e logs --tail=50; exit 1; }
# On a failure, keep the containers' logs in e2e-failure-logs.txt (git-ignored) before the trap brings the stack down. / Si falla, guardar los logs de los contenedores en e2e-failure-logs.txt (ignorado por git) antes de bajar el stack.
status=0
case "${1:-angular}" in
  react) (cd "$ROOT/src/Faro.Web" && FARO_E2E_CONTAINERS=1 npm run e2e:react -- ${E2E_PW_ARGS:-}) || status=$? ;;
  *) (cd "$ROOT/src/Faro.Web" && FARO_E2E_CONTAINERS=1 npm run e2e:node24 -- ${E2E_PW_ARGS:-}) || status=$? ;;
esac
if [ "$status" != 0 ]; then (cd "$ROOT/deploy/compose" && docker compose --env-file .env.e2e logs --no-color --tail=400 api web web-react gateway keycloak > "$ROOT/e2e-failure-logs.txt" 2>&1) || true; fi
exit "$status"
