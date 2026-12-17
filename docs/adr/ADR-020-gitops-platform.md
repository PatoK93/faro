# ADR-020: GitOps with Argo CD beside the existing pipeline, and platform checks as code / GitOps con Argo CD junto al pipeline existente, y controles de plataforma como código

Status: current

Date / Fecha: 2026-12-17. Step / Paso: 22 (v0.22). Spec: UC-175 to UC-182, NFR-89 to NFR-93. Debt / Deuda: TD-50 to TD-56.

## Context / Contexto

**EN:** Step 22 asks for Faro deployed with Argo CD, SLO and budget, runbooks and a post-mortem, a Terraform module with Checkov, cost per tenant, and policies as code. Steps 11 to 16 already gave Helm, a delivery cluster with `cd.yml`, two SLOs, a post-mortem and Terraform modules. Patricio chose (2026-12-17): extend, do not replace.
**ES:** El paso 22 pide Faro con Argo CD, SLO y presupuesto, runbooks y post-mortem, Terraform con Checkov, costo por tenant y políticas como código. Los pasos 11 a 16 ya dieron Helm, el clúster de entrega, dos SLO, un post-mortem y módulos de Terraform. Patricio eligió ampliar, no reemplazar.

## Decisions / Decisiones

| # | Decision / Decisión | Why / Por qué |
|---|---|---|
| 1 | Argo CD v3.6.7 in `faro-delivery`, managing a third namespace `faro-gitops` (own dependencies, same chart, `env/gitops.yaml`). `faro-dev` and `faro-prod` stay on `cd.yml` + Helm. | Complements, replaces nothing (premise 20 a/b). Moving dev and prod would replace the step 13 pipeline: decided by the owner 2026-12-17: they stay on cd.yml (TD-52 closed). |
| 2 | Argo CD watches `main` of the public GitHub repo; the Secret and two ConfigMaps are created once by `up.ps1`, never in Git. | Git is the only way in for everything that is not a secret; secrets need a store plus operator (TD-51). |
| 3 | Kustomize for the platform guardrails (quota, default limits) with a dev and a prod overlay; Helm for the app. | Two tools each doing what it is good at; the roadmap asks for Helm advanced and Kustomize. |
| 4 | SLOs of step 14 kept. Added: error-budget panels, budget policy, on-call, a runbook per alert (linked from the alert annotation), and a game day. | Complements step 14 (decision of Patricio). |
| 5 | Terraform: remote state in S3 (Floci) with native lock file (`use_lockfile`), drift with `plan -detailed-exitcode`, Checkov in CI. **The local state volume of step 16 is replaced** by the bucket. | Asked by Patricio; `backend "s3" {}` is empty on purpose, so CI keeps `init -backend=false`. |
| 6 | Checkov OSS has no severity levels: the gate is "any failed check", and each skip lives next to its resource with a reason (18 skips, TD-55). Trivy (HIGH and CRITICAL) from step 16 stays. | Checkov findings are not graded without a paid key; reasons make the debt visible. |
| 7 | Policy as code with OPA/conftest on the rendered chart, with its own tests; an exception is an annotation with a reason. The first run found a real gap (an init container without a memory limit), fixed in the chart. | Kyverno or Gatekeeper would enforce it in the cluster; admission control was declined in step 21 (Patricio), so the check is in CI. |
| 8 | Cost per tenant: a script over cost pools and allocation keys, synthetic usage (TD-53). | Real per-tenant usage does not exist yet; metrics carry no tenant on purpose. |

## Roadmap content not applied / Contenido del roadmap no aplicado

- **EN:** Flux, Ansible, Pulumi and service mesh: concept only (`dotnet-labs/stage4-devops/NOTES.md`), as the roadmap says. External Secrets, Key Vault: Vault dev mode in the lab only; no Azure (premise 17). Landing zone and Azure Policy: written and tested offline, not deployed. The roadmap's "labs/stage4-devops/" is `stage4-devops/` at the lab repo root, like the other stage 4 labs.
- **EN:** An `Application` per environment with an ApplicationSet was not used: one environment is managed, so a plain Application is simpler.

## Consequences / Consecuencias

**EN:** A merge to `main` changes `faro-gitops` with no pipeline run, while `cd.yml` still deploys dev and prod: two deploy paths exist by decision (TD-52 closed 2026-12-17). Terraform commands need the state bucket first (`ecs-demo.ps1` and `state-drift.ps1` create it).
**ES:** Un merge a `main` cambia `faro-gitops` sin pipeline, mientras `cd.yml` sigue desplegando dev y prod: hay dos caminos por decisión de Patricio (TD-52 cerrada).
