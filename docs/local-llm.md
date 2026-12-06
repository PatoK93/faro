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

## Setup on this machine / Setup en esta máquina

**EN:** Hardware: RTX 3060 12 GB VRAM, 32 GB RAM. Models: `gemma4:12b` (Ollama, ~8 GB), `gemma-4-E4B-it` Q4_K_M (LM Studio). Ollama user env vars: `OLLAMA_CONTEXT_LENGTH=32768`, `OLLAMA_FLASH_ATTENTION=1`, `OLLAMA_KV_CACHE_TYPE=q8_0` (restart Ollama to apply; check with `ollama ps`).
**ES:** Hardware: RTX 3060 12 GB VRAM, 32 GB RAM. Modelos: `gemma4:12b` (Ollama, ~8 GB), `gemma-4-E4B-it` Q4_K_M (LM Studio). Variables de usuario de Ollama: las de arriba (reiniciar Ollama para aplicarlas; verificar con `ollama ps`).

## Try a local model from Claude Code / Probar un modelo local desde Claude Code

```powershell
.\tools\claude-local.ps1
.\tools\claude-local.ps1 -Backend lmstudio -Model <identifier from lms ls>
```

**EN:** Opens a new Claude Code session on the local model; env vars are restored on exit, so a plain `claude` goes back to the cloud. A running session cannot switch models between cloud and local: exit and relaunch.
**ES:** Abre una sesión nueva de Claude Code con el modelo local; las variables se restauran al salir, así `claude` a secas vuelve a la nube. Una sesión abierta no puede cambiar entre nube y local: salir y relanzar.
