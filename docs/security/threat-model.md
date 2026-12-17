# Threat model, whole system (STRIDE) / Modelo de amenazas, sistema completo

Status: current

**EN:** Step 21, 2026-12-17. Extends `docs/threat-model.md` (browser → API → data → messaging, step 10) with the parts added since: the static front host, faro-ai and its LLM provider, pgvector, the registry and the pipeline. What we protect: bookings and invoices per tenant, member identity, the assistant's grounding documents, and the supply chain of what runs. Who attacks: an anonymous internet user, a signed-in member of another tenant, a malicious or compromised dependency, a prompt injected into an AI answer, someone with a leaked CI token. A cell says the control and where it is proven.
**ES:** Paso 21, 2026-12-17. Amplía `docs/threat-model.md` con lo agregado desde entonces: el host estático del front, faro-ai y su proveedor de LLM, pgvector, el registry y el pipeline. Qué se protege: reservas y facturas por tenant, identidad de los miembros, los documentos del asistente y la cadena de suministro de lo que corre. Quién ataca: usuario anónimo de internet, miembro de otro tenant, dependencia maliciosa, prompt inyectado en una respuesta de IA, quien tenga un token de CI filtrado.

| Component / Componente | S Spoofing | T Tampering | R Repudiation | I Info disclosure | D Denial of service | E Elevation |
|---|---|---|---|---|---|---|
| **Front** (Angular on nginx) | Login only through Keycloak (PKCE); no credentials in the app | Strict CSP (no inline script), signed image; proof F-01 | Errors go to the trace (FE-22) | Token only to the API URL (FE-12); no-referrer; no secrets in the bundle | Static files; rate limit is on the API | XSS is the path to the token: CSP + Angular escaping + `csp-proof.mjs` |
| **API** | JWT signature, issuer, audience, RS256/ES256 only (P02, P03) | Records with fixed fields (P09); parametrised EF (P10, P11) | Correlation id, audit of who/role/reason | Tenant isolation (P04, P05, P06); Problem Details with no stack (P13); headers (P16) | Rate limit per subject (P17), 256 KB body (P12), timeouts | Policies per endpoint, fallback deny (P07, P08) |
| **Billing service** | Service key, constant-time compare | Idempotent consumers, versioned messages, Pact contract | Outbox/inbox trace | Not reachable without the key | Resilience handler, dead-letter | Only the API calls it |
| **faro-ai** (Python) | Called only by the API with the service key | Tool calls validated; a booking needs the person to approve it (UC-135, UC-137) | Agent threads stored; decisions logged | Per-tenant retrieval filter; prompts without secrets | Token and step limits | Agent cannot book without approval; prompt injection tests (UC-139) |
| **LLM provider** | Key from secret store, never in repo | Output treated as untrusted text, never executed | End-to-end trace API → faro-ai → model (UC-140) | Only the question and retrieved snippets leave; synthetic data | Budget and timeout | A model answer cannot grant permissions |
| **Data** (SQL Server, Redis, pgvector) | Credentials per environment, not in repo (gitleaks) | EF migrations reviewed; unique index prevents double booking | Audit data on each booking and cancellation (who, role, reason) | Global tenant filter; Redis keys carry the tenant | Connection pools, indexes (postmortem 2026-12-14) | Credentials per service; the compose `sa` user is for local development only (see residual risks) |
| **Service Bus** | Connection string / managed identity | Message versioning and validation | Dead-letter keeps evidence | Ids, not personal data | Retry limits, dead-letter | Send/Receive roles split (`servicebus.bicep`) |
| **Identity** (Keycloak, Entra ID) | Brute force: Keycloak brute-force protection in the realm; detection in `kql/bruteforce.kql` (lab) | Realm config as code | Sign-in logs | Dev realm has a password-grant client: local only | Provider limits | Roles as claims; no platform role yet (BR-60, residual) |
| **Pipeline and registry** | OIDC token of the workflow, no stored secret; keyless signing | PR + review + CI; actionlint; pinned tool versions; signed images + SBOM | Signature identity in the transparency log | Secrets masked; gitleaks on history | Runner is self-hosted on one PC (single point, TD) | Workflow `permissions:` minimal per job; prod needs Patricio's approval |

## Residual risks and decisions / Riesgos residuales y decisiones

| Risk | Decision | Next |
|---|---|---|
| CSP `connect-src` named any https origin | Closed: exact origins per environment (`csp.conf`, Helm ConfigMap `web-csp`) | TD-47 closed |
| Unsigned or unproven image reaching a deploy | `verify` job in `cd.yml` checks signature, SBOM and build provenance before any deploy; no admission policy in the cluster | TD-48 closed |
| Local compose runs SQL Server as `sa`; the Bicep design (written, never deployed) uses Entra-only auth and managed identities | Dev only, accepted | none needed |
| Self-hosted runner can see deploy secrets of dev and prod | Dedicated PC runner, approvals for prod | Ephemeral runner (step 22) |
| Platform role missing (BR-60) | Accepted since step 10 | Real PSP RFC and platform role |
