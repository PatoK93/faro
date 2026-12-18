# ADR-026: faro-agent with Microsoft Agent Framework, MCP client / faro-agent con Microsoft Agent Framework, cliente MCP

Status: current

**Context / Contexto.** EN: The roadmap asks for an agent with Semantic Kernel or Agent Framework that operates Faro through MCP. Faro already has an MCP server inside the API (ADR-018) and an approval flow in the Python assistant (steps 15B, 15C). ES: El roadmap pide un agente con Semantic Kernel o Agent Framework que opere Faro por MCP. Faro ya tiene el servidor MCP en la API (ADR-018).

**Decision / Decisión.**
1. **EN (Patricio, 2026-12-18):** Microsoft Agent Framework 1.29 (`Microsoft.Agents.AI`) over `Microsoft.Extensions.AI`. Semantic Kernel is being unified into it (the roadmap video says so), so starting on SK means starting on the API that is going away (premise 14: say it instead of skipping it). **ES:** Agent Framework; SK se está unificando en él.
2. **EN:** `services/faro-agent` is a **client** of the MCP server that already exists in `Faro.Api`; no second tool server. It reaches it through the gateway with the caller's bearer token untouched, so tenant and member are Faro's (BR-60, BR-61), never the model's. **ES:** cliente del MCP existente; el token viaja sin tocarse.
3. **EN:** Default deny: a tool runs free only if the server marks it read-only (`ReadOnlyHint`); anything else is wrapped in `ApprovalRequiredAIFunction` and waits for a person's yes on the exact arguments (NFR-108). A conversation belongs to the token that started it. **ES:** denegar por defecto.
4. **EN:** Model: local Ollama (`qwen3:8b`), free (premises 16 and 17); anything that is an `IChatClient` can replace it. Conversations (session and pending approvals) live in Redis for 10 minutes, so any replica continues them; with no Redis configured they live in memory (TD-67, closed). Tool results are declared data, not instructions, in the prompt. **ES:** modelo local; conversaciones en memoria.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: Azure OpenAI, Azure AI Foundry and Azure AI Search (Azure is out; faro-ai already does RAG with pgvector, ADR-017); evaluating models by cost, quality and latency stays in the 15C evals. ES: sin Azure OpenAI, Foundry ni AI Search.

**Consequences / Consecuencias.** EN: two agents now exist (Python in faro-ai, .NET here). The .NET one is the MCP client the roadmap asks for; the Python one keeps RAG and evals. ES: hay dos agentes; el de .NET es el cliente MCP.
