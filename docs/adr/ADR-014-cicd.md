# ADR-014: CI/CD end to end on GitHub Actions, mirrored in Azure Pipelines / CI/CD de punta a punta en GitHub Actions, replicado en Azure Pipelines

Status: current

Date / Fecha: 2026-12-13. Step / Paso: 13 (v0.13). Spec: UC-100 to UC-107, NFR-44 to NFR-50, FE-19, FE-20. How to run it: `docs/delivery.md`.

## Context / Contexto

**EN:** The roadmap's step 13 teaches CI/CD with Azure DevOps. Azure DevOps is **discarded** by Patricio's order of 2026-12-13: it has a free tier (5 users, one self-hosted agent), but no organization is created, to rule out any billing risk; and the Azure subscription has no credit (ADR-013), so nothing runs on Azure. The concepts (pipeline as code, artifacts, approvals, rollout strategies, rollback, DORA) are the same in GitHub Actions and Azure Pipelines; only the YAML differs.
**ES:** No hay proyecto de Azure DevOps ni crédito en Azure. Los conceptos son los mismos en GitHub Actions y Azure Pipelines; solo cambia el YAML.

## Decisions / Decisiones

1. **EN:** GitHub Actions is the pipeline that runs for real (CI on pull requests, CD on a green `main`); `azure-pipelines.yml` mirrors it with the same stages and the same `tools/delivery` scripts, validated against its schema and never run. All logic lives in the scripts, so both pipelines stay thin (NFR-48).
2. **EN:** Build once, deploy the same images to dev and prod: version `VERSION.<run number>`, images in GHCR, no rebuild per environment (UC-101). The three images are scanned with Trivy (fixable high or critical fails) before they are published.
3. **EN:** The deployment target is a local kind cluster with namespaces `faro-dev` and `faro-prod`, reached by a self-hosted runner on the owner's machine (free, premise 16). In the cloud the dependencies would be managed services; here they are charts in the cluster.
4. **EN:** Migrations run in the pipeline as EF migration bundles before the app, and must be backward compatible (expand/contract), which is what makes the app rollback safe. The database is never rolled back.
5. **EN:** Deploy uses `helm --atomic`, then a smoke test; a failing smoke triggers `rollback.ps1`. `/version` is public by design so the smoke test can read the running version; it returns only the version string (added to the public list of the security test).
6. **EN:** The web image is the same in dev and prod and reads its configuration at runtime from `/config.json` (FE-19). The footer shows the version (FE-20).
7. **EN:** Rollout strategy: rolling update (Helm) is implemented. Blue-green and canary are **not implemented**: with one local node and no traffic router (service mesh or ingress with weights) they would only be simulated.
8. **EN:** DORA metrics are read from the real `cd.yml` runs by `dora.ps1`; no metrics platform.

## Not applied or not verified / No aplicado o no verificado

- **EN: Spec and code differ (premise 2), pending a decision:** NFR-44 says the artifact is "promoted by digest". The scripts promote by version tag; `cd.yml` records the digests in the run summary but does not deploy by them. Either the spec says "by version, digests recorded" or the deploy pins the digest.
- **EN: Verified (2026-12-13):** `cd.yml` ran on GitHub with real `dev` and `prod` environments, the reviewer on `prod` and the self-hosted runner; `dora.ps1` ran on real runs. **Not verified:** a forced failing production deploy (rollback was tested by hand and is covered by `--atomic` + smoke) and Azure Pipelines (never run, discarded). The schema check of `azure-pipelines.yml` is `tools/delivery/validate-pipeline.js` (Node, run in `ci.yml`). Self-hosted runner on a public repo: see `docs/delivery.md`.
- **EN: Roadmap content not applied:** the roadmap's videos are about Azure DevOps (about two years old); the concepts were applied in GitHub Actions and mirrored, not the Azure DevOps UI. Canary and blue-green: see decision 7.
- **ES:** Diferencia spec/código pendiente de decisión (NFR-44, digest vs versión). Verificado (2026-12-13): `cd.yml` corrió en GitHub con environments, reviewer y runner propio; `dora.ps1` con runs reales. No verificado: una falla forzada en prod (rollback probado a mano, cubierto por `--atomic` + smoke); Azure Pipelines nunca se corrió. No aplicado: la interfaz de Azure DevOps de los videos y canary/blue-green reales (sin enrutador de tráfico).

## Update / Actualización (2026-12-20, gaps step 13)

- **EN:** Decision 7 stands for Faro (rolling update), but canary and blue-green were practiced for real with Argo Rollouts in `dotnet-labs/step-13-delivery`: a canary with an automatic analysis, a forced failing release that the analysis aborts and rolls back by itself, and a blue-green with manual promotion and rollback. Quality gate: SonarQube local (`tools/quality/sonar.ps1`), no SonarCloud. NuGet audit on every restore and Dependabot over every ecosystem. Feature flag targeting per tenant (UC-231). See `docs/delivery.md`.
- **ES:** La decisión 7 sigue para Faro, pero canary y blue-green se practicaron con Argo Rollouts en el lab (análisis automático, falla forzada con vuelta atrás sola, blue-green con promoción manual). Gate de calidad: SonarQube local, sin SonarCloud. Auditoría de NuGet en cada restore y Dependabot en todos los ecosistemas. Targeting del feature flag por tenant (UC-231).
