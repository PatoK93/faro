<#
Post-deploy smoke test (UC-104, NFR-47): is the right version running, and does it answer? Exit code 0 = ok, 1 = failed.
Prueba de humo después del despliegue (UC-104): ¿corre la versión correcta y responde?
Checks / Verifica: API readiness (includes the database), API version, the protected API answers 401 without a token (auth is up),
Billing ready replicas, the front serves the site and /config.json carries the expected version.
Usage / Uso: tools/delivery/smoke.ps1 -Env dev -ExpectedVersion 0.13.0
#>
param([Parameter(Mandatory)][ValidateSet('dev', 'prod')][string]$Env, [Parameter(Mandatory)][string]$ExpectedVersion, [int]$TimeoutSeconds = 90)
. "$PSScriptRoot/common.ps1"
$api = "http://localhost:$($Ports[$Env].api)"
$web = "http://localhost:$($Ports[$Env].web)"
$webReact = "http://localhost:$($Ports[$Env].webReact)"
$ns = Get-Namespace $Env
$failures = New-Object System.Collections.Generic.List[string]

function Get-Status([string]$Url) {
    try { return [int](Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 10).StatusCode }
    catch { if ($_.Exception.Response) { return [int]$_.Exception.Response.StatusCode } else { return 0 } }
}
function Wait-Until([scriptblock]$Check) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) { if (& $Check) { return $true }; Start-Sleep -Seconds 3 }
    return $false
}
function Check([string]$Name, [scriptblock]$Test) {
    if (Wait-Until $Test) { "ok    $Name" } else { "FAIL  $Name"; $failures.Add($Name) }
}

Check 'api ready (database up)' { (Get-Status "$api/health/ready") -eq 200 }
Check "api version = $ExpectedVersion" { try { (Invoke-RestMethod "$api/version" -TimeoutSec 10).version -eq $ExpectedVersion } catch { $false } }
Check 'api protected endpoint answers 401 without a token' { (Get-Status "$api/api/v1/tenants/00000000-0000-0000-0000-000000000000/spaces") -eq 401 }
Check 'billing ready replicas' { $r = kubectl -n $ns get deploy billing -o jsonpath='{.status.readyReplicas}/{.spec.replicas}'; $a, $b = $r -split '/'; ($a -ne '') -and ($a -eq $b) }
# faro-ai exists only where ai.enabled (step 15B). / faro-ai existe solo donde ai.enabled (paso 15B).
# Listing (not `get deploy ai`) so a missing deployment is not a NotFound error. / Se lista (no `get deploy ai`) para que su ausencia no sea un error NotFound.
if (@(kubectl -n $ns get deploy -o name) -contains 'deployment.apps/ai') { Check 'ai ready replicas' { $r = kubectl -n $ns get deploy ai -o jsonpath='{.status.readyReplicas}/{.spec.replicas}'; $a, $b = $r -split '/'; ($a -ne '') -and ($a -eq $b) } }
Check 'web serves the site' { (Get-Status "$web/") -eq 200 }
Check "web config version = $ExpectedVersion" { try { (Invoke-RestMethod "$web/config.json" -TimeoutSec 10).version -eq $ExpectedVersion } catch { $false } }
Check 'web react serves the site (TD-57)' { (Get-Status "$webReact/") -eq 200 }
Check "web react config version = $ExpectedVersion" { try { (Invoke-RestMethod "$webReact/config.json" -TimeoutSec 10).version -eq $ExpectedVersion } catch { $false } }

if ($failures.Count -gt 0) { "SMOKE FAILED in $Env : $($failures -join '; ')"; exit 1 }
"SMOKE OK in $Env at $ExpectedVersion"
