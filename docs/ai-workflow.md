# How I work with AI in Faro / Cómo trabajo con IA en Faro

Status: current

**EN:** Cross-cutting method; it works the same with Claude Code, Copilot or Cursor.
**ES:** Método transversal; sirve igual con Claude Code, Copilot o Cursor.

1. **Spec first / Spec primero.** The agent gets the release section (BR-xx rules, UC-xx use cases). If something is not in the spec, ask and log it as an open decision (OD-xx). / Se le pasa al agente la sección del release (reglas BR-xx, casos UC-xx). Si algo no está en la spec, se pregunta y se anota como decisión abierta (OD-xx).
2. **Plan.** The agent proposes the plan before touching code; fix it before implementing. / El agente propone el plan antes de tocar código; se corrige antes de implementar.
3. **Small changes / Cambios chicos.** One topic at a time, one commit per topic, one branch and pull request per change. / Un tema por vez, un commit por tema, una rama y un pull request por cambio.
4. **Tests before accepting / Tests antes de aceptar.** Green `dotnet test`; expected values are computed by hand, not copied from the code's output. / `dotnet test` en verde; los valores esperados se calculan a mano, no se copian de la salida del código.
5. **Human review of every diff / Revisión humana de cada diff.** Nothing is merged without being read and understood. / Nada se mergea sin leerlo y entenderlo.
6. **No secrets or real data in a prompt / Nunca secretos ni datos reales en un prompt.** Placeholders for credentials; synthetic data only. See `docs/access.md`. / Placeholders para credenciales; solo datos sintéticos. Ver `docs/access.md`.
7. **Skills for repetitive work / Skills para trabajo repetitivo.** When a pattern repeats, turn it into a skill in `.claude/skills/` and list it in `docs/skills.md`. / Cuando un patrón se repite, se convierte en un skill en `.claude/skills/` y se lista en `docs/skills.md`.

## Log / Registro

- Architecture decisions / Decisiones de arquitectura: `docs/adr/`.
- Assumptions and spec gaps / Supuestos y huecos de la spec: `docs/domain-notes.md`.
