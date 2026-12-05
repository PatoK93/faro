# Faro: guía para Claude Code / Claude Code guide

Proyecto / Project: plataforma SaaS multi-tenant para coworking, en .NET 10. Dominio ficticio, datos sintéticos. / Multi-tenant coworking SaaS on .NET 10. Fictional domain, synthetic data.

## Premisas obligatorias / Mandatory premises

Leer y respetar en TODA sesión, antes de tocar nada. / Read and follow in EVERY session, before changing anything.

1. **Documentación bilingüe (inglés y español).** Código (comentarios XML/de intención), specs, ADRs, README y demás docs llevan ambos idiomas, inglés primero. Identificadores, commits y nombres de ramas, en inglés. /
   **Bilingual documentation (English and Spanish).** Code (XML/intent comments), specs, ADRs, README and other docs carry both languages, English first. Identifiers, commits and branch names in English.
2. **Spec y código siempre consistentes.** Si la spec dice una cosa y el código hace otra (o al revés), se ajusta uno u otro, se avisa a Patricio y se anota en la bitácora de la spec / `docs/domain-notes.md`. Nunca dejar la discrepancia abierta. /
   **Spec and code always consistent.** If the spec says one thing and the code does another (or vice versa), fix one side, tell Patricio, and log it in the spec decision log / `docs/domain-notes.md`. Never leave a mismatch open.
3. **Accesos a herramientas** (GitHub, Azure, AWS, etc.): se leen de `access.local.md` en la raíz (ignorado por git; plantilla en `docs/access.template.md`). Preferir siempre el login de cada CLI (`gh auth login`, `az login`) y `dotnet user-secrets`; ver `docs/access.md`. Nunca commitear ni repetir secretos en chat, y avisar para rotar si se pega uno real. /
   **Tool access** (GitHub, Azure, AWS, etc.): read from `access.local.md` at the root (git-ignored; template in `docs/access.template.md`). Always prefer each CLI's login (`gh auth login`, `az login`) and `dotnet user-secrets`; see `docs/access.md`. Never commit or echo secrets in chat; ask for rotation if a real one is pasted.
4. **Branching obligatorio.** Si la spec/roadmap no dice otra cosa: nada va directo a `main`. Una rama por cambio (`feature/…`, `fix/…`, `bug/…`, `chore/…`, `docs/…`), Pull Request, CI en verde y revisión de Patricio antes del merge. Claude no mergea. /
   **Mandatory branching.** Unless the spec/roadmap says otherwise: nothing goes straight to `main`. One branch per change (`feature/…`, `fix/…`, `bug/…`, `chore/…`, `docs/…`), Pull Request, green CI and Patricio's review before merge. Claude does not merge.
5. **Skills para trabajo repetitivo.** A medida que avancemos, buscar patrones que se repitan y convertirlos en skills en `.claude/skills/`, listados en `docs/skills.md` (versionados en el repo). Antes de repetir una tarea, revisar si ya hay un skill y usarlo; proponer uno nuevo al ver el patrón por segunda vez. /
   **Skills for repetitive work.** As we progress, look for repeating patterns and turn them into skills in `.claude/skills/`, listed in `docs/skills.md` (versioned in the repo). Before repeating a task, check whether a skill exists and use it; propose a new one when a pattern shows up a second time.
6. **Marcar lo viejo y leer menos.** Todo doc lleva una línea `Status:` (`current`, `superseded → <ruta> (desde <paso/fecha>)` o `archived`); en código, lo obsoleto lleva `[Obsolete]` y un comentario `DEPRECATED(<paso> → <reemplazo>)`. Al iniciar una sesión leer solo `CLAUDE.md` y `docs/INDEX.md`; abrir únicamente lo `current` que haga falta. No leer `docs/archive/` ni lo marcado `superseded`/`archived` salvo que Patricio lo pida o haga falta para entender un cambio. Al cerrar un paso del roadmap, barrer y marcar lo que quedó viejo (skill `faro-stale-sweep`); mantener los archivos chicos y partir los grandes. /
   **Tag stale content and read less.** Every doc carries a `Status:` line (`current`, `superseded → <path> (since <step/date>)` or `archived`); in code, obsolete items carry `[Obsolete]` and a `DEPRECATED(<step> → <replacement>)` comment. At session start read only `CLAUDE.md` and `docs/INDEX.md`; open only the `current` files that are needed. Do not read `docs/archive/` or anything marked `superseded`/`archived` unless Patricio asks or it is needed to understand a change. When closing a roadmap step, sweep and tag what became stale (skill `faro-stale-sweep`); keep files small and split big ones.
7. **Spec y roadmap locales, privados y al día.** Copias en `private/` (ignorada por git, nunca se sube): `private/faro-spec.txt` y `private/roadmap.txt` (leer estas, por secciones), con PDFs de respaldo y `private/SYNC.md` (artifacts, fechas, cómo sincronizar). Cada cambio de spec o roadmap se aplica en la copia local y en su artifact en el mismo cambio, anotando la fecha en `private/SYNC.md`; si no se puede editar el artifact, avisar a Patricio. /
   **Private, local, up-to-date spec and roadmap.** Copies live in `private/` (git-ignored, never pushed): `private/faro-spec.txt` and `private/roadmap.txt` (read these, by section), with PDF snapshots and `private/SYNC.md` (artifacts, dates, how to sync). Every spec or roadmap change is applied to the local copy and its artifact in the same change, with the date noted in `private/SYNC.md`; if the artifact cannot be edited, tell Patricio.

## Dónde está la fuente de verdad / Sources of truth

- Spec: `private/faro-spec.txt` (BR-xx, UC-xx, NFR-xx, OD-xx). Original: `D:\Pato\Estudios` + artifact (ver / see `private/SYNC.md`).
- Roadmap: `private/roadmap.txt` (leer por secciones / read by section). No construir con conocimientos de pasos que Patricio todavía no hizo. / Do not build with knowledge from roadmap steps not yet done.
- Paso actual / Current step: **2 terminado** (biblioteca de dominio). Próximo: paso 3 (precios y cancelación).

## Método de trabajo / Working method

1. Spec primero; no inventar reglas. Lo ambiguo va a `docs/domain-notes.md` y se pregunta. / Spec first; do not invent rules. Ambiguities go to `docs/domain-notes.md` and are asked.
2. Plan antes de código, cambios chicos, un tema por commit. / Plan before code, small changes, one topic per commit.
3. `dotnet test` en verde antes de aceptar. / Green `dotnet test` before accepting.
4. Cada diff lo revisa una persona; decisiones de arquitectura en `docs/adr/`. / A human reviews every diff; architecture decisions in `docs/adr/`.
5. Nunca secretos ni datos reales en prompts, código ni commits. / Never secrets or real data in prompts, code or commits.

## Convenciones técnicas / Technical conventions

- Warnings como errores; analizadores `latest-all`; no silenciar reglas sin justificar en `.editorconfig`. / Warnings as errors; `latest-all` analyzers; no silenced rules without justification in `.editorconfig`.
- `Faro.Domain` es puro: sin base de datos, web ni nube. / `Faro.Domain` stays pure: no database, web or cloud.
- Violación de regla de negocio: `DomainException` con `DomainErrorCode` estable e id de regla (BR-xx). / Business rule violation: `DomainException` with stable `DomainErrorCode` and rule id (BR-xx).
- Tiempo siempre por `TimeProvider`; UTC en almacenamiento, zona de la sede para horarios (OD-01). / Time always through `TimeProvider`; UTC storage, location time zone for opening hours (OD-01).
- Ids públicos: GUID aleatorio (BR-41). / Public ids: random GUID (BR-41).

## Comandos / Commands

```
dotnet build
dotnet test
```
