# Cómo trabajo con IA en Faro

Método transversal: sirve igual con Claude Code, Copilot o Cursor.

1. **Spec primero.** Se le pasa al agente la sección del release (reglas BR-xx, casos UC-xx). Si algo no está en la spec, se pregunta y se anota como decisión abierta (OD-xx).
2. **Plan.** El agente propone el plan antes de tocar código; se corrige antes de implementar.
3. **Cambios chicos.** Un tema por vez, un commit por tema.
4. **Tests antes de aceptar.** `dotnet test` en verde; los casos esperados se calculan a mano, no se copian de la salida del código.
5. **Revisión humana de cada diff.** Nada se mergea sin leerlo y entenderlo.
6. **Nunca secretos ni datos reales en un prompt.** Placeholders para credenciales; solo datos sintéticos.

## Registro

- Decisiones de arquitectura: `docs/adr/`.
- Supuestos y huecos de la spec: `docs/domain-notes.md`.
