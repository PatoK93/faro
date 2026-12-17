<#
GitOps for Faro (step 22, UC-175): Argo CD in the existing delivery kind cluster (faro-delivery), tracking this repo's `main` branch.
GitOps para Faro (paso 22): Argo CD en el clúster kind de entrega, siguiendo la rama `main` de este repo.

Needs / Necesita: Docker Desktop and the cluster from tools/delivery/cluster.ps1. kubectl runs INSIDE the kind node (works even when an antivirus intercepts TLS to localhost, docs/runbook.md); nothing is installed on the host.
-Branch: Git branch Argo CD tracks (default main). To test a change before merging, push a branch and pass it here.
Remove everything / Borrar todo: deploy/gitops/down.ps1
#>
param([string]$Branch = 'main', [string]$ArgoVersion = 'v3.6.7')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../../tools/delivery/common.ps1"   # Import-ImageToKind, Test-Native
$node = 'faro-delivery-control-plane'
function K { $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'; try { $input | & docker exec -i $node kubectl @args } finally { $ErrorActionPreference = $old }; if ($LASTEXITCODE -ne 0) { throw "kubectl $($args[0]) failed / falló" } }
function New-Secret { -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ }) }

# 1. Images: pulled by the host (the node cannot pull behind the antivirus) and loaded into the node. / Las imágenes las baja el host y se cargan al nodo.
foreach ($i in "quay.io/argoproj/argocd:$ArgoVersion", 'public.ecr.aws/docker/library/redis:8.10.1-alpine', 'ghcr.io/dexidp/dex:v2.46.0') { Import-ImageToKind $i }

# 2. Argo CD, pinned version, server-side apply (its CRDs are too big for client-side). / Argo CD con versión fija.
K create namespace argocd --dry-run=client -o yaml | K apply -f -
$manifest = Join-Path $env:TEMP "argocd-$ArgoVersion.yaml"
Invoke-WebRequest "https://raw.githubusercontent.com/argoproj/argo-cd/$ArgoVersion/manifests/install.yaml" -OutFile $manifest
Get-Content $manifest -Raw | K apply -n argocd --server-side --force-conflicts -f -
K -n argocd rollout status deploy/argocd-server --timeout=300s
K -n argocd rollout status deploy/argocd-repo-server --timeout=300s
K -n argocd rollout status statefulset/argocd-application-controller --timeout=300s

# 3. Namespace, config and the Secret, created once and never in Git. / Namespace, config y Secret: una vez, nunca en Git.
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
K create namespace faro-gitops --dry-run=client -o yaml | K apply -f -
K label namespace faro-gitops pod-security.kubernetes.io/enforce=baseline --overwrite
kubectl create configmap keycloak-realm -n faro-gitops --from-file=realm-faro.json="$root/tools/keycloak/realm-faro.json" --dry-run=client --validate=false -o yaml | K apply -f -
kubectl create configmap servicebus-config -n faro-gitops --from-file=Config.json="$root/tools/servicebus/Config.json" --dry-run=client --validate=false -o yaml | K apply -f -
$has = $true; try { K -n faro-gitops get secret faro-env-secrets *> $null } catch { $has = $false }
if (-not $has) { K -n faro-gitops create secret generic faro-env-secrets "--from-literal=SQL_PASSWORD=Aa1!$(New-Secret)" "--from-literal=SERVICE_KEY=$(New-Secret)" "--from-literal=KC_ADMIN_PASSWORD=$(New-Secret)" }

# 4. The Applications: from here on Git drives the cluster. / Las Applications: desde acá Git manda.
foreach ($a in 'faro', 'faro-platform') { (Get-Content "$PSScriptRoot/apps/$a.yaml" -Raw) -replace 'targetRevision: main', "targetRevision: $Branch" | K apply -f - }
'Argo CD: docker exec -it faro-delivery-control-plane kubectl -n argocd get applications  (UI: kubectl port-forward svc/argocd-server -n argocd 8443:443, user admin, password: kubectl -n argocd get secret argocd-initial-admin-secret)'
