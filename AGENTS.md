# Faro: instrucciones para agentes / Agent instructions

Status: current

**ES:** Fuente única de premisas para CUALQUIER modelo o herramienta (Claude Code, modelos locales con Ollama/LM Studio, Cursor, Copilot, etc.). Leer completo al iniciar. Es corto a propósito.
**EN:** Single source of premises for ANY model or tool (Claude Code, local models via Ollama/LM Studio, Cursor, Copilot, etc.). Read fully at start. It is short on purpose.

Proyecto / Project: Faro, plataforma SaaS multi-tenant para coworking, .NET 10. Dominio ficticio, datos sintéticos. / Multi-tenant coworking SaaS on .NET 10. Fictional domain, synthetic data. Dueño / Owner: Patricio.

## Premisas obligatorias / Mandatory premises

1. **Bilingüe / Bilingual.** Docs, specs, ADRs, README y comentarios de código en inglés Y español (inglés primero). Identificadores, commits y ramas en inglés. / Docs, specs, ADRs, README and code comments in English AND Spanish (English first). Identifiers, commits and branches in English.
2. **Spec = código / Spec = code.** Si difieren, ajustar un lado, avisar a Patricio y anotar en `docs/domain-notes.md` o en la bitácora de la spec. / If they differ, fix one side, tell Patricio, log it in `docs/domain-notes.md` or the spec log.
3. **Accesos / Access.** Leer `access.local.md` (ignorado por git; plantilla `docs/access.template.md`; guía `docs/access.md`). Preferir login de CLI y `dotnet user-secrets`. Nunca secretos en repo, chat ni commits. / Read `access.local.md` (git-ignored). Prefer CLI login and `dotnet user-secrets`. Never secrets in repo, chat or commits.
4. **Ramas / Branching.** Nada directo a `main`: rama `feature/ fix/ bug/ chore/ docs/`, Pull Request, CI verde, revisión de Patricio. No mergear sin que Patricio lo pida. / Nothing straight to `main`: branch, PR, green CI, Patricio's review. Do not merge unless Patricio asks.
5. **Skills y agentes / Skills and agents.** Trabajo repetitivo → playbook en `.claude/skills/<nombre>/SKILL.md` (lista en `docs/skills.md`); agentes en `.claude/agents/`. Son markdown plano: si tu herramienta no soporta skills/agentes, leelos como instrucciones y seguilos. Proponer uno nuevo al ver un patrón por segunda vez. / Repetitive work → playbook in `.claude/skills/` (list in `docs/skills.md`); agents in `.claude/agents/`. They are plain markdown: if your tool has no skills/agents support, read them as instructions and follow them. Propose a new one on the second occurrence of a pattern.
6. **Marcar lo viejo, leer menos / Tag stale, read less.** Docs con `Status: current|superseded → <ruta>|archived`; código obsoleto con `[Obsolete]` + `DEPRECATED(<paso> → <reemplazo>)`. Leer primero solo este archivo y `docs/INDEX.md`; no leer `docs/archive/` ni lo `superseded`/`archived` salvo pedido. / Docs carry `Status:`; obsolete code carries `[Obsolete]` + `DEPRECATED(...)`. Read only this file and `docs/INDEX.md` first; skip `docs/archive/` and `superseded`/`archived` unless asked.
7. **Spec y roadmap privados / Private spec and roadmap.** En `private/` (ignorada por git, nunca se sube): `faro-spec.txt`, `roadmap.txt`, `SYNC.md`, `GAPS.md` (temas que el roadmap no cubre, dividido en plan original y complementarios, se actualiza con él / topics the roadmap does not cover, split into original plan and complementary, updated with it), `PUESTOS.md` (puestos a buscar / job titles to search). Leer por secciones (grep). Cada cambio se aplica siempre a los tres (artifact, `.txt` y PDF de `private/`) y a lo que dependa de él en el repo, anotando fecha y revisión en `SYNC.md`. / In `private/` (git-ignored): read by section (grep). Apply every change to all three (artifact, `.txt` and PDF in `private/`) and to whatever depends on it in the repo, noting date and revision in `SYNC.md`.
8. **Cierre de paso / Step close.** Cuando Patricio da un paso por cerrado, o se entregan los labs o el código de Faro de ese paso, en el mismo cambio: actualizar `private/GAPS.md` (tildar lo visto, agregar lo que quedó sin cobertura), el roadmap (artifact, `.txt`, PDF), "Paso actual" de este archivo y correr `faro-stale-sweep`. / When Patricio closes a step, or that step's labs or Faro code are delivered, in the same change: update `private/GAPS.md` (tick what was seen, add what stayed uncovered), the roadmap (artifact, `.txt`, PDF), "Current step" in this file and run `faro-stale-sweep`.
9. **Bootstrap al día / Bootstrap up to date.** Al avanzar de paso o al aparecer una herramienta, integración, MCP, skill, conector o archivo de la máquina nuevo, cambiado o retirado, actualizar en el mismo cambio la skill `faro-bootstrap`, `docs/bootstrap.md`, `private/BOOTSTRAP.md` y `private/machine-config/`, para que una cuenta o PC nueva se levante con una sola orden. / On every step advance, and whenever a tool, integration, MCP, skill, connector or machine-level file is added, changed or removed, update in the same change the `faro-bootstrap` skill, `docs/bootstrap.md`, `private/BOOTSTRAP.md` and `private/machine-config/`, so a new account or PC comes up with one command.
10. **Spec, sync y poda / Spec, sync and pruning.** Si falta spec para el paso pedido, crearla antes del código. Aplicar el roadmap en Faro, o en labs u otro proyecto, y mantener ambos sincronizados. Podar lo obsoleto de los archivos que se toquen (mínimo contexto y tokens). / If a step has no spec, create it before code. Apply the roadmap in Faro, or in labs/another project, and keep both in sync. Prune stale content from files you touch (minimal context and tokens).
11. **Ciclo por paso / Step cycle.** En cada paso, hacer todo lo necesario y cerrar el hilo diciendo que no falta nada y que el paso concluyó; el siguiente empieza solo cuando Patricio lo ordena. / Do everything the step needs and close the thread stating nothing is left and the step is concluded; the next one starts only when Patricio orders it.
12. **Spec con back y front / Spec covers back and front.** Cada release de la spec (`private/faro-spec.txt`, artifact y PDF) lleva siempre las dos partes: back (BR, UC, NFR [back]) y front (UC de pantalla, FE-xx, NFR [front]); si una no cambia, lo dice explícitamente. No se implementa ni se cierra un paso con una parte sin escribir; cada FE/NFR [front] tiene prueba (unitaria o de punta a punta). / Every spec release always has both parts: back (BR, UC, NFR [back]) and front (screen UC, FE-xx, NFR [front]); if one does not change it says so explicitly. No step is implemented or closed with a missing part; every FE/NFR [front] has a test (unit or end to end).
13. **Flujo completo verificado antes de cambiar / Full flow verified before changes.** Todo cambio que pueda afectar el flujo front + API + SQL + Redis se prueba antes de cerrar: tests de dominio y API, unitarios del front, Playwright, y revisar lo que quedó en SQL (sin doble reserva, migraciones) y en Redis (claves y versión). Si el cambio no toca ese flujo (docs, CI, etc.), no se prueba: ahorrar recursos y tokens. / Any change that can affect the front + API + SQL + Redis flow is tested before closing: domain and API tests, front unit tests, Playwright, and a check of what landed in SQL and Redis. If the change does not touch that flow, do not test it.
14. **Versiones más actuales, conceptos del roadmap / Latest versions, roadmap concepts.** Todo lo que se haga en Faro, labs u otro proyecto usa las versiones más actuales de las tecnologías a la fecha (verificar la versión estable vigente antes de fijarla), pero aplicando lo que el roadmap enseña a nivel de concepto. Si algo visto en el roadmap no se aplica porque quedó viejo, cambió o la versión nueva lo reemplaza, decirlo explícitamente (en el cambio, el ADR o la nota del paso) en vez de omitirlo en silencio. / Everything built in Faro, labs or other projects uses the latest current versions of each technology (check the current stable version before pinning it), applying what the roadmap teaches at the concept level. If something seen in the roadmap is not applied because it is outdated, changed or replaced by the newer version, say so explicitly (in the change, the ADR or the step note) instead of silently skipping it.

## Fuentes de verdad / Sources of truth

- Spec: `private/faro-spec.txt` (BR-xx, UC-xx, NFR-xx, OD-xx). Roadmap: `private/roadmap.txt`. No construir con conocimientos de pasos que Patricio no hizo. / Do not build with knowledge from steps Patricio has not done.
- Paso actual / Current step: **6 entregado el 2026-12-09** (v0.6: SQL Server, EF Core, Redis; ADR-002; `docs/queries.md`); el paso 7 empieza cuando Patricio lo ordene. / **Step 6 delivered 2026-12-09** (v0.6); step 7 starts when Patricio orders it. 5B y 5 cerrados el 2026-12-09 y 2026-12-08. Labs 1 a 4 en `dotnet-labs`. / 5B and 5 closed. Labs 1 to 4 in `dotnet-labs`.

## Método / Method

Spec primero, sin inventar reglas (lo ambiguo va a `docs/domain-notes.md` y se pregunta). Plan antes de código. Cambios chicos, un tema por commit. `dotnet build` y `dotnet test` en verde. Una persona revisa cada diff. Decisiones de arquitectura en `docs/adr/`. Nunca datos reales en prompts. / Spec first, no invented rules (ambiguities go to `docs/domain-notes.md` and are asked). Plan before code. Small changes, one topic per commit. Green build and tests. A human reviews every diff. Architecture decisions in `docs/adr/`. Never real data in prompts.

## Convenciones técnicas / Technical conventions

- Warnings como errores, analizadores `latest-all`; no silenciar reglas sin justificar en `.editorconfig`. / Warnings as errors, `latest-all` analyzers; no silenced rules without justification.
- `Faro.Domain` puro: sin base de datos, web ni nube. / pure: no database, web or cloud.
- Regla de negocio violada: `DomainException` con `DomainErrorCode` estable e id de regla (BR-xx). / Violated rule: `DomainException` with stable `DomainErrorCode` and rule id.
- Tiempo por `TimeProvider`; UTC al almacenar, zona de la sede para horarios (OD-01). / Time via `TimeProvider`; UTC storage, location time zone for opening hours.
- Ids públicos: GUID aleatorio (BR-41). / Public ids: random GUID.

## Comandos / Commands

```
# Needs SQL Server (Windows login) and optionally Memurai/Redis on localhost; see docs/queries.md and ADR-002
dotnet build
dotnet test
cd src/Faro.Web && npm test -- --watch=false && npm run e2e:node24   # front (Node 24 for Playwright, see ADR-001)
```

## Herramientas / Tools

Cuenta o PC nueva / New account or PC: `docs/bootstrap.md` (skill `faro-bootstrap`). Claude Code: ver `CLAUDE.md`. Modelos locales: ver `docs/local-llm.md`. / Claude Code: see `CLAUDE.md`. Local models: see `docs/local-llm.md`.
