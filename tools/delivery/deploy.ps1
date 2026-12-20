<#
Deploys ONE version to ONE environment of the delivery cluster (UC-102, UC-103, UC-104). The pipelines call this script; nothing here is manual.
Despliega UNA versión a UN entorno del clúster de entrega. Los pipelines llaman este script.
Steps / Pasos: images into the cluster -> namespace and per-environment Secret (random, only in the cluster) -> dependencies release (SQL, Redis,
Keycloak, Service Bus emulator; in the cloud these are managed services) -> EF migration bundles (API and Billing) -> app release with
`helm --atomic` (a failed rollout goes back on its own) -> smoke test -> if the smoke fails, rollback.
Imágenes al clúster -> namespace y Secret por entorno (aleatorio, solo en el clúster) -> release de dependencias -> bundles de migraciones ->
release de la app con --atomic (un rollout fallido vuelve solo) -> prueba de humo -> si falla, rollback.
-ImagePrefix: where the images live, e.g. ghcr.io/<owner>/ (empty = local images faro-api:<version>). / Dónde están las imágenes.
-AcceptEula: you read the SQL Server and Service Bus emulator EULAs. / Leíste los EULA.
Usage / Uso: tools/delivery/deploy.ps1 -Env dev -Version 0.13.0 -AcceptEula
#>
param(
    [Parameter(Mandatory)][ValidateSet('dev', 'prod')][string]$Env,
    [Parameter(Mandatory)][string]$Version,
    [string]$ImagePrefix = '',
    [switch]$AcceptEula,
    [switch]$SkipImageLoad
)
. "$PSScriptRoot/common.ps1"
if (-not $AcceptEula) { throw 'Pass -AcceptEula after reading the SQL Server and Service Bus emulator EULAs.' }
$ns = Get-Namespace $Env
$chart = Join-Path $Root 'deploy/helm/faro'
$ctx = "kind-$ClusterName"
if (-not $ViaDocker) { Invoke-Native kubectl @('config', 'use-context', $ctx) }
$images = @{ api = "${ImagePrefix}faro-api:$Version"; gateway = "${ImagePrefix}faro-gateway:$Version"; billing = "${ImagePrefix}faro-billing:$Version"; web = "${ImagePrefix}faro-web:$Version"; webReact = "${ImagePrefix}faro-web-react:$Version"; ai = "${ImagePrefix}faro-ai:$Version" }

# 1. Images: the SAME artifact for dev and prod, loaded into the node (kind cannot see the host's store). / La MISMA imagen para dev y prod.
if (-not $SkipImageLoad) {
    foreach ($i in $images.Values) {
        Import-ImageToKind $i
    }
}

# Third-party images of the dependencies too: a node behind a TLS-intercepting antivirus cannot pull them itself. / Las imágenes de terceros también.
$depImages = helm template faro-deps $chart -f "$chart/env/$Env.yaml" --set apps.enabled=false --set deps.acceptEula=Y | Select-String -Pattern '^\s*image:\s*(\S+)' | ForEach-Object { $_.Matches[0].Groups[1].Value.Trim('"') } | Sort-Object -Unique
if (-not $SkipImageLoad) {
    foreach ($i in $depImages) {
        Import-ImageToKind $i
    }
}

# 2. Namespace, config and Secret. The Secret is created once with random values and lives only in the cluster (never in the repo or logs). / Secret aleatorio, solo en el clúster.
kubectl create namespace $ns --dry-run=client -o yaml | kubectl apply -f -
Invoke-Native kubectl @('label', 'namespace', $ns, 'pod-security.kubernetes.io/enforce=baseline', '--overwrite')
kubectl -n $ns create configmap keycloak-realm --from-file=realm-faro.json="$Root/tools/keycloak/realm-faro.json" --dry-run=client -o yaml | kubectl apply -f -
kubectl -n $ns create configmap servicebus-config --from-file=Config.json="$Root/tools/servicebus/Config.json" --dry-run=client -o yaml | kubectl apply -f -
if (-not (Test-Native kubectl @('-n', $ns, 'get', 'secret', 'faro-env-secrets'))) {
    function New-Secret { -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ }) }
    Invoke-Native kubectl @('-n', $ns, 'create', 'secret', 'generic', 'faro-env-secrets',
        "--from-literal=SQL_PASSWORD=Aa1!$(New-Secret)", "--from-literal=SERVICE_KEY=$(New-Secret)", "--from-literal=KC_ADMIN_PASSWORD=$(New-Secret)")
}

# 3. Dependencies release (UC-103: the database must exist before the migrations run). / Release de dependencias.
Invoke-Native helm @('upgrade', '--install', 'faro-deps', $chart, '-n', $ns, '-f', "$chart/env/$Env.yaml", '--set', 'apps.enabled=false', '--set', 'deps.acceptEula=Y', '--wait', '--timeout', '8m')

# 4. Migrations inside the pipeline: one EF bundle per context, run against the environment's SQL through a port-forward. / Un bundle de EF por contexto.
& "$PSScriptRoot/migrate.ps1" -Env $Env

# 5. App release. --atomic: if the rollout does not become ready, Helm rolls back by itself. / Release de la app; --atomic revierte solo.
$previous = $null
if (Test-Native helm @('status', 'faro', '-n', $ns)) { $previous = helm history faro -n $ns -o json | ConvertFrom-Json | Where-Object { $_.status -eq 'deployed' } | Select-Object -Last 1 }
Invoke-Native helm @('upgrade', '--install', 'faro', $chart, '-n', $ns, '-f', "$chart/env/$Env.yaml",
    '--set', 'deps.enabled=false', '--set', "version=$Version",
    '--set', "images.api=$($images.api)", '--set', "images.gateway=$($images.gateway)", '--set', "images.billing=$($images.billing)", '--set', "images.web=$($images.web)", '--set', "images.webReact=$($images.webReact)", '--set', "images.ai=$($images.ai)",
    '--atomic', '--wait', '--timeout', '6m')

# 6. Smoke; on failure, back to the previous revision. / Prueba de humo; si falla, vuelve.
& "$PSScriptRoot/smoke.ps1" -Env $Env -ExpectedVersion $Version
if ($LASTEXITCODE -ne 0) {
    if ($previous) { "Smoke failed: rolling back / falló el humo: rollback"; & "$PSScriptRoot/rollback.ps1" -Env $Env }
    throw "Deployment of $Version to $Env failed the smoke test / falló la prueba de humo"
}
"Deployed $Version to $Env / Desplegado"
