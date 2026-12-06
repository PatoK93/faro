# Local models (Ollama, LM Studio) / Modelos locales

Status: current

**ES:** Ollama y LM Studio solo corren modelos; no leen premisas solos. Hace falta un cliente/agente encima que cargue `AGENTS.md`.
**EN:** Ollama and LM Studio only run models; they do not read premises on their own. A client/agent on top must load `AGENTS.md`.

## Qué leen / What each reads

| Client / Cliente | How it gets the premises / Cómo recibe las premisas |
|---|---|
| Claude Code | `CLAUDE.md` imports `AGENTS.md`; skills and subagents load natively. / `CLAUDE.md` importa `AGENTS.md`; skills y subagentes nativos. |
| Claude Code with a local model endpoint / con endpoint local | Same as above. Ollama and LM Studio advertise compatible endpoints: verify the current setup in their docs before relying on it. / Igual. Verificar en la doc vigente antes de depender de esto. |
| Cursor, Copilot, opencode, Codex | Read `AGENTS.md` natively (verify per tool/version). / Leen `AGENTS.md` (verificar por herramienta y versión). |
| Aider | `aider --read AGENTS.md` |
| Continue, Cline, Open WebUI | Add `AGENTS.md` as a rule / system prompt / context file in the client settings. / Agregar `AGENTS.md` como regla, system prompt o archivo de contexto. |
| Plain chat | Paste `AGENTS.md` (and `docs/INDEX.md`) at the start. / Pegar `AGENTS.md` (y `docs/INDEX.md`) al inicio. |

## Skills y agentes / Skills and agents

**ES:** `.claude/skills/*/SKILL.md` y `.claude/agents/*.md` son markdown plano. Con un modelo local, pasale el archivo como instrucción ("seguí este playbook") cuando haga falta; no se cargan solos.
**EN:** `.claude/skills/*/SKILL.md` and `.claude/agents/*.md` are plain markdown. With a local model, give it the file as an instruction ("follow this playbook") when needed; they do not load by themselves.

## Consejos para modelos chicos / Tips for small models

- Contexto corto: no pegar `private/roadmap.txt` entero (3400 líneas); usar grep por sección. / Short context: never paste the whole roadmap; grep by section.
- Una tarea por vez, con el id de regla (BR-xx) a mano. / One task at a time, with the rule id at hand.
- Pedir un plan y revisarlo antes de dejar que edite. / Ask for a plan and review it before letting it edit.
- Verificar siempre con `dotnet build` y `dotnet test`; los modelos locales cometen más errores. / Always verify with build and tests; local models err more.
- Revisión con `.claude/agents/faro-spec-reviewer.md` pasada como prompt. / Review by passing `.claude/agents/faro-spec-reviewer.md` as a prompt.
