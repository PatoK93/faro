#!/usr/bin/env bash
# DAST with OWASP ZAP against a RUNNING local Faro (UC-168): baseline of the front and API scan from the OpenAPI document.
# Exit code is not 0 when an alert is not accepted in .zap/*.tsv. Only point it at your own system.
# DAST con OWASP ZAP contra un Faro LOCAL en marcha: baseline del front y escaneo de la API desde OpenAPI. Falla si hay una alerta no aceptada en .zap/*.tsv.
# Usage / Uso: tools/security/dast.sh [out-dir]   (WEB=http://localhost:4200 API=http://localhost:5080 override the targets)
set -uo pipefail
cd "$(dirname "$0")/../.."
OUT="${1:-zap-out}"; mkdir -p "$OUT"; chmod a+rwx "$OUT"   # the ZAP container runs as another user and must write its reports here / el contenedor de ZAP corre con otro usuario y escribe acá los informes
OUT_ABS="$(cd "$OUT" && pwd -W 2>/dev/null || pwd)"
ZAP_IMAGE="ghcr.io/zaproxy/zaproxy:2.17.1"
WEB="${WEB:-http://localhost:4200}"; API="${API:-http://localhost:5080}"
NET=(); HOST_FIX=
if [ "$(uname -s)" = "Linux" ]; then NET=(--network host); else HOST_FIX=host.docker.internal; fi   # Docker Desktop reaches the host by name / Docker Desktop alcanza al host por nombre
fix() { [ -n "$HOST_FIX" ] && echo "$1" | sed "s#localhost#$HOST_FIX#" || echo "$1"; }
export MSYS_NO_PATHCONV=1
run() { docker run --rm "${NET[@]}" -v "$OUT_ABS:/zap/wrk:rw" -v "$PWD/.zap:/zap/rules:ro" "$ZAP_IMAGE" "$@"; }
rc=0
run zap-baseline.py -t "$(fix "$WEB")" -c /zap/rules/web.tsv -J web.json -r web.html || rc=1
run zap-api-scan.py -t "$(fix "$API")/openapi/v1.json" -f openapi -O "$(fix "$API")" -c /zap/rules/api.tsv -J api.json -r api.html || rc=1
exit $rc
