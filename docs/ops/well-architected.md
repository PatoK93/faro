# Well-Architected review of Faro / Revisión Well-Architected de Faro

Status: current

**EN:** Step 22 (UC-182). Faro read against the pillars of the [Azure Well-Architected Framework](https://learn.microsoft.com/en-us/azure/well-architected/) and the [AWS Well-Architected Framework](https://docs.aws.amazon.com/wellarchitected/latest/framework/welcome.html). A read-through with evidence from the repo, not a formal review (no workload assessment tool was run). Neither framework was fetched today: the pillars are the ones both name; check their pages for changes (the roadmap warns that the Azure one moves).
**ES:** Faro leído contra los pilares de los dos marcos. Es una lectura con evidencia del repo, no una revisión formal.

| Pillar / Pilar (Azure · AWS) | Where Faro is / Dónde está | Evidence / Evidencia | Gap / Brecha |
|---|---|---|---|
| Reliability / Fiabilidad · Reliability | Health checks, retries, outbox, dead-letter, 2 SLO with burn-rate alerts, runbooks, game day | `docs/observability.md`, `docs/ops/runbooks.md`, post-mortem 2026-12-17 | One database, no multi-AZ (cost, premise 16); symptom alert `faro-api-failing` done (TD-50) |
| Security / Seguridad · Security | Threat model, SAST/SCA/secrets/DAST, signed images with SBOM, Checkov and OPA gates, least privilege roles | `docs/security/`, `security.yml`, `deploy/policy/`, `deploy/terraform` | Secrets in the cluster are plain Kubernetes Secrets (TD-51, accepted: no real store); no WAF |
| Cost Optimization / Costos · Cost Optimization | Scale to zero for Billing, free offers, tenant showback | `docs/costs.md`, `docs/ops/costs-per-tenant.md` | Usage is synthetic (TD-53, accepted); no budget alert (no account) |
| Operational Excellence / Excelencia operativa · Operational Excellence | CI/CD, IaC, GitOps, runbooks, post-mortems, ADRs | `.github/workflows/`, `deploy/gitops/`, `docs/adr/` | `faro-dev` and `faro-prod` are not on GitOps yet (TD-52, decided: stays on cd.yml) |
| Performance Efficiency / Eficiencia de rendimiento · Performance Efficiency | k6 with thresholds, SLO-2 p95 < 300 ms, HPA, measured resource values | `perf/`, `deploy/helm/faro` | No capacity model beyond the 100x RFC (step 17) |
| (AWS only) Sustainability / Sostenibilidad | Right-sized requests, scale to zero | Helm values | Not measured |

## Top three to do next / Las tres siguientes

1. **EN:** Nothing pending from step 22: symptom alert done (TD-50); secrets operator, real per-tenant usage and Checkov skips wait for a real cloud account (TD-51, TD-53, TD-55, accepted); dev and prod stay on cd.yml (TD-52, decided). **ES:** Nada pendiente del paso 22; lo que depende de una nube real queda aceptado.
