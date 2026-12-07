---
name: faro-change-flow
description: Standard flow for any change in Faro - branch, bilingual docs check, build and test, commit, push and pull request (never merge without Patricio's order). Use for every code or docs change in this repo. / Flujo estándar para cualquier cambio en Faro - rama, chequeo de docs bilingües, build y test, commit, push y pull request (nunca mergear sin orden de Patricio).
---

# Faro change flow / Flujo de cambio

1. Start from an up-to-date `main`: `git checkout main` and `git pull`. / Partir de `main` actualizado.
2. Create a branch `feature/…`, `fix/…`, `bug/…`, `chore/…` or `docs/…` (English, kebab-case). / Crear la rama.
3. Make small changes; one topic per commit. / Cambios chicos; un tema por commit.
4. Check premises in `AGENTS.md`: new comments and docs are bilingual (English first, then Spanish); spec and code agree; if a tool, MCP, integration or step changed, `faro-bootstrap` and `docs/bootstrap.md` are updated too (premise 8); if the spec or roadmap changed, artifact, `private/*.txt` and `private/*.pdf` are updated together and the repo docs that mention them are in sync (premise 7). / Chequear premisas: docs bilingües y spec consistente con código. Si cambió una herramienta, MCP, integración o paso, actualizar `faro-bootstrap` y `docs/bootstrap.md` (premisa 8); si cambió la spec o el roadmap, artifact, `private/*.txt` y `private/*.pdf` se actualizan juntos y los docs del repo que los mencionan quedan al día (premisa 7).
5. Run `dotnet build -c Release` and `dotnet test`; both must be green. / Ambos en verde.
6. Commit with the attribution line required by the session, push with `-u`. / Commit y push.
7. Open a PR with `gh pr create` (English + Spanish description). / Abrir PR bilingüe.
8. Wait for CI. Merge ONLY when Patricio says so (`gh pr merge --squash --delete-branch`), then return to `main` and pull. / Mergear solo si Patricio lo pide.
