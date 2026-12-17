---
name: faro-security-scan
description: Run Faro's security checks on a local copy (ZAP baseline and API scan, 17 attack checks, CSP proof) and read the result. Use before closing a step that touches the API, the front headers, images or the pipeline. / Correr los controles de seguridad de Faro sobre una copia local (ZAP, 17 pruebas de ataque, prueba de CSP) y leer el resultado.
---

# Faro security scan / Escaneo de seguridad de Faro

Only against your own local copy. / Solo contra tu copia local.

1. `cd deploy/compose; docker compose up -d --build api web` (needs `.env`, see `.env.example`); wait for `/health/ready` on 5080 and `/healthz` on 4200. / Levantar el sistema.
2. `tools/security/dast.sh zap-out`: ZAP baseline of the front and API scan. An alert not accepted in `.zap/web.tsv` or `.zap/api.tsv` fails: fix it, or accept it with a written reason. / Una alerta no aceptada falla: corregir o aceptar con motivo escrito.
3. `node tools/security/pentest.mjs`: 17 authenticated attack checks. Wait 10 s between runs (rate-limit window, the script retries once). / 17 pruebas de ataque.
4. Front headers or CSP changed: `npx -y node@24 tools/security/csp-proof.mjs http://localhost:4200` must say `blocked`, and `cd src/Faro.Web && npx -y node@24 node_modules/@playwright/test/cli.js test e2e/security-headers.spec.ts` must pass.
5. Record new findings in `docs/security/pentest-report.md` (ID, severity, found by, fix, proof). `docker compose down -v` when done (premise 19). / Registrar hallazgos y bajar los contenedores.
