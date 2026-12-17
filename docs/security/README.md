# Security / Seguridad (step 21)

Status: current

**EN:** Applied security for Faro. `threat-model.md` is the STRIDE model of the whole system (it extends `docs/threat-model.md`, the API view of step 10, which stays). `pentest-report.md` is the own attack on a local copy, with findings and fixes. `supply-chain.md` covers the SBOM, image signing, SLSA and Zero Trust. Controls run in `.github/workflows/security.yml` (SAST, SCA, secrets, DAST, SBOM) and `cd.yml` (SBOM and signature per image). Attack only your own systems.
**ES:** Seguridad aplicada de Faro. `threat-model.md` es el modelo STRIDE del sistema completo (amplía `docs/threat-model.md`, la vista de la API del paso 10, que se mantiene). `pentest-report.md` es el ataque propio a una copia local, con hallazgos y correcciones. `supply-chain.md` trata SBOM, firma de imágenes, SLSA y Zero Trust. Los controles corren en `security.yml` (SAST, SCA, secretos, DAST, SBOM) y `cd.yml` (SBOM y firma por imagen).

| Control | Tool / Herramienta | Stops the merge when / Frena el merge cuando | Where |
|---|---|---|---|
| SAST | CodeQL (`security-extended`) | a query alert appears / aparece una alerta | `security.yml` job `codeql` |
| SCA | `dotnet list package --vulnerable`, `npm audit`, Dependabot | high or critical / alta o crítica | job `dependencies`, `.github/dependabot.yml` |
| Secrets / Secretos | gitleaks, full history | any finding not allow-listed | job `secrets`, `.gitleaks.toml` |
| DAST | OWASP ZAP (front baseline, API scan) | an alert not accepted in `.zap/*.tsv` | job `dast`, `tools/security/dast.sh` |
| Attack checks / Ataques | `tools/security/pentest.mjs` (17 checks) | any check fails | job `dast` |
| Images / Imágenes | Trivy | high or critical with a fix | `cd.yml` |
| SBOM and signature / SBOM y firma | Syft (CycloneDX), Cosign keyless | not signed: not published / sin firma no se publica | `cd.yml`, `security.yml` job `sbom` |
| Policy as code | Azure Policy (Bicep) | does not compile | `deploy/bicep/policy.bicep`, job `bicep` of `ci.yml` |

## OWASP ASVS checklist (level 1, API and web) / Lista de control

| ASVS chapter | Status | Evidence / Evidencia |
|---|---|---|
| V1 Architecture | met / cumple | `docs/security/threat-model.md`, ADR-011 |
| V2 Authentication | met | OIDC code + PKCE, `SecurityTests`, `tools/security/pentest.mjs` P01 to P03 |
| V3 Session management | met | token in `sessionStorage`, short life, renewal once (FE-12, FE-14) |
| V4 Access control | met | tenant claim + policies, P04 to P08, `docs/owasp-api-top10.md` API1, API5 |
| V5 Validation, encoding | met | fixed-field records, parametrised EF queries, P09 to P11, P13 |
| V7 Errors and logging | met | Problem Details without stack, correlation id, P13 |
| V8 Data protection | partial | no personal data beyond need; encryption at rest is the platform's (the CSP is per environment, TD-47 closed; none for rest) |
| V9 Communications | partial | HSTS outside Development; no TLS inside local compose (dev only) |
| V10 Malicious code / V14 Config | met | no secrets in repo (gitleaks), signed images, SBOM, headers (ZAP clean) |
| V13 API | met | OpenAPI contract snapshot, rate limit (P17), body limit (P12) |
