# Faro: guía para Claude Code / Claude Code guide

Status: current

@AGENTS.md

**ES:** Las premisas obligatorias están en `AGENTS.md` (importado arriba): leerlas y cumplirlas en TODA sesión. Este archivo solo agrega lo propio de Claude Code.
**EN:** The mandatory premises live in `AGENTS.md` (imported above): read and follow them in EVERY session. This file only adds what is specific to Claude Code.

## Específico de Claude Code / Claude Code specific

- Skills del proyecto / Project skills: `.claude/skills/` (lista / list: `docs/skills.md`).
- Subagentes del proyecto / Project subagents: `.claude/agents/` (ej. / e.g. `faro-spec-reviewer`).
- Si el estilo de salida lo permite, explicar el porqué de cada cambio (Patricio está aprendiendo el roadmap). / If the output style allows, explain the why of each change (Patricio is learning the roadmap).
- **Sin Python en esta PC / No Python on this PC.** Orden de Patricio (2026-12-13): no ejecutar Python (`python`, `pip`, `pipx`, scripts con heredoc de Python) desde las herramientas de Claude; usar Node, bash o PowerShell. Motivo: BSOD `PAGE_FAULT_IN_NONPAGED_AREA` en `bindflt.sys` coincidente con el arranque de Python (reportes públicos anthropics/claude-code #111038 y #94454); sospecha por correlación, no confirmada. / Order: do not run Python from Claude's tools; use Node, bash or PowerShell. Reason: bindflt.sys BSODs coinciding with Python launches; suspected by correlation, not confirmed.
