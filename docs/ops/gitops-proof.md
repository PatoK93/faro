# GitOps proof run / Corrida de prueba de GitOps

Status: current

**EN:** Run of 2026-12-17 on the delivery kind cluster (`faro-delivery`), Argo CD v3.6.7 following the branch `feature/step-22-devops-platform` of `PatoK93/faro` (UC-175, NFR-89). Local time of the PC (UTC-3). Nothing was applied by hand to `faro-gitops` except the one-time Secret and ConfigMaps of `up.ps1`.
**ES:** Corrida del 2026-12-17 en el clúster de entrega, con Argo CD siguiendo la rama del paso 22.

| # | What happened / Qué pasó | Result / Resultado |
|---|---|---|
| 1 | `up.ps1`: install Argo CD, create the Applications | `faro-gitops-platform` Synced and Healthy at once; `faro-gitops` (Helm chart with its own SQL, Redis, Keycloak, Service Bus, API, Billing, Web) Healthy in about 1 min |
| 2 | Argo CD reported `faro-gitops` **OutOfSync** while Healthy: Services `web` and `keycloak` | **A real finding.** `env/gitops.yaml` said `nodePort: 0` and the chart printed it; Kubernetes allocates a port, so live differed from Git forever. Argo CD makes this kind of silent difference visible; Helm would have hidden it |
| 3 | Fix in Git: the chart omits `nodePort` when it is 0 (`web.yaml`, `deps.yaml`); pushed 18:03:00 | Argo CD detected the commit and synced; `faro-gitops` **Synced / Healthy at 18:06:35** (3.5 min: the default poll is 3 min, a webhook would make it seconds). Nobody ran `helm` or `kubectl` |
| 4 | Drift: `kubectl scale deploy api --replicas=3` by hand at 18:06:42 | Reverted to 1 replica within **4 seconds** (self-heal); the two extra pods went to Terminating |
| 5 | Smoke from inside the cluster | Web `/healthz` 200, API `/health/ready` 200; quota `faro-quota` and limits `faro-defaults` from the Kustomize overlay present |
| 6 | `down.ps1` | Applications, Argo CD and the namespace removed; images and the cluster stay (premise 19) |

**EN:** Not demonstrated live: prune (a resource removed from Git leaving the cluster) and the front end-to-end test against this namespace (the web image is built for other origins, NFR-93). Prune is the same sync with `prune: true`, set in `apps/faro.yaml`. The web and API were only probed, not driven through a browser.
**ES:** No se mostró en vivo: prune ni el e2e del front contra este namespace.
