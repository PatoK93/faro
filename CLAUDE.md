# Faro: guía para Claude Code / Claude Code guide

Status: current

@AGENTS.md

**ES:** Las premisas obligatorias están en `AGENTS.md` (importado arriba): leerlas y cumplirlas en TODA sesión. Este archivo solo agrega lo propio de Claude Code.
**EN:** The mandatory premises live in `AGENTS.md` (imported above): read and follow them in EVERY session. This file only adds what is specific to Claude Code.

## Específico de Claude Code / Claude Code specific

- **Guardián de premisas obligatorio / Mandatory premise guard (premisa 25).** Hook `tools/hooks/premise-guard.mjs` (en `~/.claude/settings.json`) y agente `.claude/agents/faro-premise-auditor.md`: correr el auditor después de la última edición y antes de commit, PR, merge o cierre; invocar con Skill las skills que correspondan. Sin excepciones. / Run the auditor after the last edit and before commit, PR, merge or close; invoke the matching skills with the Skill tool. No exceptions.

- Skills del proyecto / Project skills: `.claude/skills/` (lista / list: `docs/skills.md`).
- Subagentes del proyecto / Project subagents: `.claude/agents/` (ej. / e.g. `faro-spec-reviewer`).
- Si el estilo de salida lo permite, explicar el porqué de cada cambio (Patricio está aprendiendo el roadmap). / If the output style allows, explain the why of each change (Patricio is learning the roadmap).
- **Sin Python en esta PC / No Python on this PC.** Orden de Patricio (2026-12-13): no ejecutar Python (`python`, `pip`, `pipx`, scripts con heredoc de Python) desde las herramientas de Claude; usar Node, bash o PowerShell. Motivo: BSOD `PAGE_FAULT_IN_NONPAGED_AREA` en `bindflt.sys` coincidente con el arranque de Python (reportes públicos anthropics/claude-code #111038 y #94454); sospecha por correlación, no confirmada. / Order: do not run Python from Claude's tools; use Node, bash or PowerShell. Reason: bindflt.sys BSODs coinciding with Python launches; suspected by correlation, not confirmed.
- **Antivirus y Windows: excepción mínima / AV and Windows: minimal exception.** Orden de Patricio (2026-12-13): si el antivirus (AVG) o Windows afectan una herramienta del proyecto, agregar la excepción más angosta necesaria (que la herramienta confíe en el certificado raíz del antivirus, o excluir ese proceso, carpeta o dominio); nunca apagar la protección ni la verificación de TLS. Es un cambio de seguridad: decirle a Patricio el ítem exacto y aplicarlo solo con su OK. / Order: if the antivirus or Windows interferes with a project tool, add the narrowest exception needed (trust the antivirus root certificate, or exclude that process, folder or domain); never turn protection or TLS verification off. It is a security change: tell Patricio the exact item and apply it only with his OK.
