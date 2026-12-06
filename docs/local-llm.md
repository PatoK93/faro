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

## Agent clients installed / Clientes agénticos instalados

**EN:** Local models with access to the PC (files, terminal) need an agent client:
- **Claude Code:** `tools/claude-local.ps1` (tested with Ollama `gemma4:12b` and LM Studio `google/gemma-4-12b`: reads files with tools).
- **VS Code, Cline** (`saoudrizwan.claude-dev`): pick provider Ollama or LM Studio and the model in its settings; paste `AGENTS.md` into its rules. Not configurable from files.
- **VS Code, Continue** (`Continue.continue`): `~/.continue/config.yaml` has both models (Ollama `gemma4:12b`, LM Studio `google/gemma-4-12b`) with tool use and a rule to read `AGENTS.md`.
- **LM Studio chat:** MCP server `faro-filesystem` in `~/.lmstudio/mcp.json` (official filesystem server, allowed directory `D:\Faro` only). Enable it in the app's MCP section if it is off.

**ES:** Los modelos locales con acceso a la PC (archivos, terminal) necesitan un cliente agente:
- **Claude Code:** `tools/claude-local.ps1` (probado con Ollama `gemma4:12b` y LM Studio `google/gemma-4-12b`: lee archivos con herramientas).
- **VS Code, Cline:** elegir proveedor Ollama o LM Studio y el modelo en sus ajustes; pegar `AGENTS.md` en sus reglas. No se configura por archivo.
- **VS Code, Continue:** `~/.continue/config.yaml` tiene ambos modelos con herramientas y una regla para leer `AGENTS.md`.
- **Chat de LM Studio:** servidor MCP `faro-filesystem` en `~/.lmstudio/mcp.json` (servidor oficial de archivos, solo el directorio `D:\Faro`). Activarlo en la sección MCP de la app si está apagado.

## Models on this machine / Modelos en esta máquina

| Backend | Model / Modelo | Notes / Notas |
|---|---|---|
| Ollama | `gemma4:12b` (8 GB) | Context 32768 via user env vars. / Contexto 32768 por variables de usuario. |
| LM Studio | `google/gemma-4-12b` (7.56 GB) | Loaded with 32768 context, full GPU. / Cargado con 32768 de contexto, GPU completa. |
| LM Studio | `google/gemma-4-e4b` (6.33 GB) | Smaller, not loaded. / Más chico, sin cargar. |

**EN:** Only one 12B model fits in the 12 GB VRAM at a time: unload one backend's model before using the other (`ollama stop gemma4:12b`, `lms unload --all`). The raw API may return empty text with a tiny `max_tokens` because the model spends tokens on reasoning first.
**ES:** En los 12 GB de VRAM entra un solo modelo de 12B a la vez: descargar el de un backend antes de usar el otro. La API cruda puede devolver texto vacío con un `max_tokens` muy chico porque el modelo gasta tokens razonando primero.

## Parity with Claude Code / Paridad con Claude Code

**EN:** Same rules, playbooks, agents and MCP servers in every client, without duplicating content (single source: `AGENTS.md`, `.claude/skills/`, `.claude/agents/`).

| Piece / Pieza | Claude Code | Cline | Continue | LM Studio chat | Ollama app |
|---|---|---|---|---|---|
| Rules (`AGENTS.md`) | `CLAUDE.md` import | `.clinerules/00-faro.md` | `.continue/rules/00-faro.md` | paste in system prompt | n/a |
| Skills | `.claude/skills/` | `/faro-*.md` workflows | `/faro-*` prompts | paste file | n/a |
| Agent reviewer | `.claude/agents/` | `/faro-spec-reviewer.md` | `/faro-spec-reviewer` | paste file | n/a |
| MCP filesystem, git, playwright | n/a (own tools) | global Cline MCP settings | `.continue/mcpServers/faro-mcp.yaml` | `~/.lmstudio/mcp.json` | n/a |

**EN:** Not portable: the Claude app connectors (artifacts, Docs, Chrome, scheduled tasks, session tools) belong to the Claude account and only exist inside Claude Code. Playwright is the portable equivalent of the browser tools. GitHub access goes through `gh` in the terminal (no token in MCP files). Playwright downloads a browser on first use. The Cline and Continue file formats were written from their conventions and not verified in the UI yet: report anything that does not show up.

**ES:** Mismas reglas, playbooks, agentes y servidores MCP en cada cliente, sin duplicar contenido (fuente única: `AGENTS.md`, `.claude/skills/`, `.claude/agents/`).

**ES:** No portable: los conectores de la app de Claude (artifacts, Docs, Chrome, tareas programadas, herramientas de sesión) pertenecen a tu cuenta y solo existen dentro de Claude Code. Playwright es el equivalente portable de las herramientas de navegador. El acceso a GitHub va por `gh` en la terminal (sin tokens en archivos MCP). Playwright descarga un navegador al primer uso. Los formatos de Cline y Continue se escribieron según sus convenciones y todavía no se verificaron en la UI: avisar si algo no aparece.
