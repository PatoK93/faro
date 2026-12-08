---
name: faro-stale-sweep
description: Sweep and tag stale docs and code in Faro when a roadmap step closes, so future sessions read less. Use at the end of each step or when a doc/code is replaced. / Barrer y marcar docs y código viejos en Faro al cerrar un paso del roadmap, para que las sesiones futuras lean menos.
---

# Faro stale sweep / Barrido de lo viejo

1. List docs and code touched or replaced in this step. / Listar docs y código tocados o reemplazados.
2. Docs: set `Status: superseded → <path> (since <step>)`; if only history remains, `git mv` to `docs/archive/` and set `Status: archived`. / Docs: marcar como reemplazado o archivar.
3. Code: add `[Obsolete]` and a `DEPRECATED(<step> → <replacement>)` comment (bilingual); remove dead code when no consumer remains. / Código: marcar o borrar lo muerto.
4. Split files that grew large into focused ones. / Partir archivos que crecieron.
5. Update `docs/INDEX.md` (status and summary per file). / Actualizar el índice.
6. Update `private/GAPS.md` (tick topics seen, add topics left uncovered), the roadmap (artifact, `.txt`, PDF) and "Paso actual" in `AGENTS.md` (premise 8). / Actualizar `private/GAPS.md`, el roadmap (artifact, `.txt`, PDF) y "Paso actual" en `AGENTS.md` (premisa 8).
7. Run `dotnet build` and `dotnet test`; open a PR via `faro-change-flow`. / Build, tests y PR.
