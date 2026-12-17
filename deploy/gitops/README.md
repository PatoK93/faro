# GitOps with Argo CD / GitOps con Argo CD

Status: current

**EN:** Step 22 (UC-175, UC-176, ADR-020). Argo CD runs in the delivery kind cluster (`faro-delivery`) next to `faro-dev` and `faro-prod`, which `cd.yml` keeps managing with Helm (nothing replaced). It watches this repository and keeps the namespace `faro-gitops` equal to Git: `apps/faro.yaml` (the Helm chart with `deploy/helm/faro/env/gitops.yaml`) and `apps/faro-platform.yaml` (Kustomize: quota and default limits). Sync is automatic, with prune (what leaves Git leaves the cluster) and self-heal (a manual edit is reverted).
**ES:** Argo CD corre en el clúster de entrega, junto a `faro-dev` y `faro-prod` (que `cd.yml` sigue manejando con Helm: no se reemplazó nada). Vigila este repo y deja el namespace `faro-gitops` igual a Git, con sync automático, prune y self-heal.

```powershell
pwsh deploy/gitops/up.ps1            # installs Argo CD v3.6.7, creates the Secret once, applies the two Applications (-Branch <name> to follow a branch)
docker exec faro-delivery-control-plane kubectl -n argocd get applications
pwsh deploy/gitops/down.ps1          # removes the Applications, Argo CD and the namespaces (images stay; premise 19)
```

## What is in Git and what is not / Qué está en Git y qué no

| In Git (the cluster follows it) | By hand, once (`up.ps1`) |
|---|---|
| Chart, values per environment, Kustomize overlays, the Applications | The Secret `faro-env-secrets` (random, only in the cluster), the two ConfigMaps from `tools/` (Keycloak realm, Service Bus config), the Argo CD install |

**EN:** The Secret never goes to Git. The production answer is a secret store plus an operator (External Secrets with Key Vault or Vault, see `dotnet-labs/stage4-devops/secrets/`); not installed here (TD-51).
**ES:** El Secret nunca va a Git. Lo real sería un almacén de secretos con un operador; no se instaló (TD-51).

## The proof / La prueba

1. **A change in Git reaches the cluster.** Change `api.replicas` in `deploy/helm/faro/env/gitops.yaml`, merge: Argo CD shows `OutOfSync` and then `Synced`; `kubectl -n faro-gitops get deploy api` shows the new count with nobody running `helm` or `kubectl`.
2. **Drift is reverted.** `kubectl -n faro-gitops scale deploy api --replicas=3` by hand: Argo CD returns it to the value in Git within seconds.
3. **Prune.** Remove a resource from the chart, merge: it leaves the cluster.

Results of the run are in `docs/ops/gitops-proof.md`. / Los resultados de la corrida están ahí.

## Roadmap content not applied / Contenido del roadmap no aplicado

- **EN:** Flux is not installed: one GitOps tool is enough (concept in `dotnet-labs/stage4-devops/NOTES.md`). `faro-dev` and `faro-prod` stay on `cd.yml` + Helm: moving them to Argo CD would replace the step 13 pipeline (premise 20, option c); decision left to the owner (TD-52).
- **EN:** The overlay `platform/overlays/prod` builds in CI but is not applied (no production cluster).
