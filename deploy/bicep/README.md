# Faro on Azure with Bicep / Faro en Azure con Bicep

Status: current

**EN:** Infrastructure as code for step 12. **Nothing here has been deployed**: the subscription is pay-as-you-go with no credit, so premise 16 (bare minimum paid resources) applies. What is verified: it compiles, passes the linter, and the local equivalent runs on Microsoft's emulators. See `docs/adr/ADR-013-azure-iac.md` and `docs/costs.md`.
**ES:** Infraestructura como código del paso 12. **Nada de esto se desplegó**: la suscripción es de pago por uso sin crédito, así que rige la premisa 16. Lo verificado: compila, pasa el linter y el equivalente local corre con los emuladores de Microsoft.

| File / Archivo | What / Qué |
|---|---|
| `main.bicep` | Resource group scope; derives names, wires the modules. / Alcance de grupo de recursos; deriva nombres y conecta módulos. |
| `modules/identity.bicep` | One user-assigned managed identity (API + Billing). / Una identidad administrada. |
| `modules/registry.bicep` | Container Registry Basic + AcrPull for the identity. |
| `modules/sql.bicep` | Azure SQL, Entra-only auth, free offer with auto-pause, databases Faro and FaroBilling. |
| `modules/servicebus.bicep` | Service Bus Basic, queues `billing.commands` and `bookings.replies`, Sender + Receiver roles, no keys. |
| `modules/keyvault.bicep` | Key Vault with RBAC, Secrets User role. |
| `modules/appconfig.bicep` | App Configuration + the `availability-cache` feature flag, Data Reader role. |
| `modules/containerapps.bicep` | Environment, Redis container, Billing (scale to zero on the queue), API (1 to 3 replicas). |
| `modules/staticwebapp.bicep` | The Angular front on Static Web Apps Free. |
| `params/dev.bicepparam` | Placeholders only. / Solo marcadores. |

## Validate (free) / Validar (gratis)

```powershell
pwsh tools/azure/validate.ps1                                  # build + linter
pwsh tools/azure/validate.ps1 -WhatIf -SqlAdminLogin <you> -SqlAdminObjectId <guid>   # empty group, what-if, group deleted
```

## Deploy (costs money, not run) / Desplegar (cuesta, no se corrió)

```powershell
az group create -n rg-faro-dev -l eastus2
az deployment group create -g rg-faro-dev -f deploy/bicep/main.bicep -p deploy/bicep/params/dev.bicepparam -p deployApps=false ...   # 1. everything except the apps
# 2. push the three images to the registry (az acr login; docker push)   3. run tools/azure/grant-sql.sql on both databases   4. migrations as a job (dotnet ef migrations bundle)
az deployment group create ... -p deployApps=true imageTag=<tag>                                                                   # 5. the apps
```

## Destroy / Destruir

```powershell
az group delete -n rg-faro-dev --yes
az keyvault purge --name <vault>          # soft delete keeps the name for 7 days; purge frees it / el borrado lógico guarda el nombre 7 días; purge lo libera
az appconfig purge --name <store> --yes
```
