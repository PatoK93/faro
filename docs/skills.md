# Skills del proyecto / Project skills

Status: current

**EN:** Skills live in `.claude/skills/<name>/SKILL.md` and are versioned with the repo. When a task pattern repeats, create a skill and list it here. Check this list before repeating a task.

**ES:** Los skills viven en `.claude/skills/<nombre>/SKILL.md` y se versionan con el repo. Cuando un patrón de tarea se repite, crear un skill y listarlo acá. Revisar esta lista antes de repetir una tarea.

| Skill | Purpose / Propósito | Created / Creado |
|---|---|---|
| `faro-change-flow` | Branch, checks, tests, commit, PR; merge only on request. / Rama, chequeos, tests, commit, PR; merge solo si se pide. | 2026-12-05 |
| `faro-spec-code-sync` | Keep spec, code, tests and domain notes consistent per rule. / Mantener spec, código, tests y notas de dominio consistentes por regla. | 2026-12-05 |
| `faro-stale-sweep` | Tag/archive stale docs and code at step close; update `docs/INDEX.md`. / Marcar o archivar lo viejo al cerrar un paso; actualizar `docs/INDEX.md`. | 2026-12-05 |
| `faro-bootstrap` | Bring up the whole environment on a new account or PC. / Levantar todo el entorno en una cuenta o PC nueva. | 2026-12-06 |
| `faro-client-case` | Simulated hard client + 4-point evaluation (step 18). / Cliente-IA difícil y evaluación de cuatro puntos. | 2026-12-16 |

## Step 21 / Paso 21

- `faro-security-scan`: ZAP, the 17 attack checks and the CSP proof on a local copy / ZAP, las 17 pruebas de ataque y la prueba de CSP sobre una copia local.
- `faro-ops-checks`: step 22 platform checks (Helm, Kustomize, OPA, Checkov, costs, remote state and drift) / controles de plataforma del paso 22.

## Step 23 / Paso 23

- `faro-front-checks`: both fronts (Angular and React): clients up to date, unit tests, build and the end-to-end run of each on a fresh stack / los dos fronts: clientes al día, pruebas, build y e2e de cada uno en un stack nuevo.

## Step 24 / Paso 24

- `faro-analytics-checks`: the whole analytics chain: Faro event tests, then `faro-analytics` lint, unit tests, dbt build with its quality tests, and `run.ps1` (with or without Faro) / la cadena de analytics completa: pruebas del evento en Faro y los controles de `faro-analytics`.
- `faro-analyzer-checks`: step 26 checks: FARO001 analyzer tests, JSON source-generator equivalence, solution build with the rule on, and the step-26 lab with Native AOT in Docker / controles del paso 26: analizador FARO001, JSON generado, build con la regla activa y el lab con Native AOT en Docker.
- `faro-architecture-checks`: step 25 checks: gateway and Polly tests, Hangfire jobs, MCP agent, Aspire AppHost build, front end-to-end through the gateway and the `stage4-architecture` lab / controles del paso 25: gateway, Hangfire, agente MCP, AppHost de Aspire, e2e por el gateway y el lab.

## Gaps 13 to 15 tools / Herramientas de gaps 13 a 15

- `tools/quality/sonar.ps1`: SonarQube Community in a throwaway container, analysis with domain coverage, gate and measures, container removed (`-Keep` to browse) / SonarQube local descartable con gate y medidas.
- `deploy/observability/check-sampling.js [-exemplars]`: proves the collector's tail sampling (and the exemplars) against the running Compose stack / prueba el muestreo por cola y los exemplars.
- `dotnet-labs/step-13-delivery/run.sh`: Argo Rollouts canary, forced failure and blue-green in a throwaway kind cluster / canary, falla forzada y blue-green en un kind descartable.

## Agents / Agentes

- `faro-spec-reviewer` (read-only): spec, code, tests and docs consistency / consistencia entre spec, código, tests y docs.
- `faro-premise-auditor` (read-only, **mandatory**, premise 25): PASS/FAIL of premises 1 to 25 and of skill use, after the last edit and before commit, PR, merge or step close; the hook `tools/hooks/premise-guard.mjs` blocks until it ran / auditor obligatorio de las premisas 1 a 25 y del uso de skills; el hook bloquea hasta que corra.

## Candidates / Candidatos

- Add a new business rule end to end (code + test + note) / Agregar una regla de negocio de punta a punta (código + test + nota).
- Translate/add bilingual comments to changed files / Pasar a bilingüe los archivos cambiados.
