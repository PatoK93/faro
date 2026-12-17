---
name: faro-ops-checks
description: Run Faro's step 22 platform checks locally (Helm lint per environment, Kustomize build, OPA policies, Checkov on Terraform, cost-per-tenant report, remote state and drift on Floci) and read the result. Use before closing a step that touches deploy/, Terraform, the chart or the alerts. / Correr los controles de plataforma del paso 22 en local y leer el resultado.
---

# Faro ops checks / Controles de plataforma de Faro

All free and local; every check is also in CI (`ci.yml` jobs `terraform` and `gitops`). / Todo gratis y local; cada control también está en CI.

1. **Chart per environment:** `for e in dev prod gitops; do helm lint deploy/helm/faro -f deploy/helm/faro/env/$e.yaml --set secrets.existingSecret=x; done`.
2. **Kustomize:** `kubectl kustomize deploy/gitops/platform/overlays/dev` and `.../prod` build without error.
3. **Policy as code:** `pwsh deploy/policy/check.ps1` (renders the chart, runs conftest); `docker run --rm -v "$PWD/deploy/policy:/policy:ro" openpolicyagent/conftest:v0.68.0 verify --policy /policy` for the policy's own tests. A violation is fixed in the chart, or excepted with an annotation `faro.policy/allow-*: "<reason>"` (no reason, no exception). / Una violación se corrige o se exceptúa con motivo.
4. **Terraform:** `docker run --rm -v "$PWD/deploy/terraform:/tf:ro" bridgecrew/checkov:3.4.15 -d /tf --framework terraform --compact --quiet`. A new finding is fixed or skipped next to the resource with `#checkov:skip=ID:reason`.
5. **Remote state and drift (needs Docker, 2 min):** `pwsh deploy/aws-local/state-drift.ps1`.
6. **Costs:** `node --test "tools/finops/*.test.js"` and `node tools/finops/cost-per-tenant.js > docs/ops/costs-per-tenant.md` (CI fails if the file is stale).
7. **Alerts and dashboard are generated:** after touching them run `node deploy/observability/gen-alerts.js` and `gen-dashboard.js` from `deploy/observability`.
8. **Argo CD (only if the step changes what it deploys):** `pwsh deploy/gitops/up.ps1 -Branch <branch>`, check `kubectl -n argocd get applications` through `docker exec faro-delivery-control-plane`, then `pwsh deploy/gitops/down.ps1` (premise 19).
