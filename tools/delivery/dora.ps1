<#
DORA metrics (UC-107, NFR-48) from the real runs of the CD workflow on GitHub: deployment frequency, lead time for changes, change failure rate, time to restore.
Métricas DORA a partir de los runs reales del workflow CD en GitHub: frecuencia de despliegue, tiempo de entrega, tasa de fallas y tiempo de recuperación.
A "deployment" is a finished CD run; failed = conclusion failure/timed_out. Read only: it changes nothing. / Un "despliegue" es un run terminado de CD; solo lee.
Usage / Uso: tools/delivery/dora.ps1 [-Days 30] [-Workflow cd.yml] [-Json] [-InputFile runs.json]
  -InputFile: JSON exported with `gh run list --json conclusion,createdAt,updatedAt,headSha` (offline / tests). / JSON exportado (sin red / pruebas).
#>
param([int]$Days = 30, [string]$Workflow = 'cd.yml', [switch]$Json, [string]$InputFile)
$ErrorActionPreference = 'Stop'

if ($InputFile) { $runs = Get-Content -Raw $InputFile | ConvertFrom-Json }
else {
    $raw = gh run list --workflow $Workflow --limit 200 --json 'conclusion,createdAt,updatedAt,headSha,status'
    if ($LASTEXITCODE -ne 0) { throw "gh run list failed (gh installed and logged in? the workflow must exist on the default branch) / falló gh run list" }
    $runs = $raw | ConvertFrom-Json
}
$since = (Get-Date).ToUniversalTime().AddDays(-$Days)
# Only finished runs inside the window, oldest first. Cancelled/skipped runs are not deployments. / Solo terminados en la ventana; cancelados y omitidos no cuentan.
$done = @($runs | Where-Object { $_.conclusion -in 'success', 'failure', 'timed_out' -and ([datetime]$_.updatedAt).ToUniversalTime() -ge $since } |
        ForEach-Object { [pscustomobject]@{ ok = ($_.conclusion -eq 'success'); at = ([datetime]$_.updatedAt).ToUniversalTime(); sha = $_.headSha } } |
        Sort-Object at)

$ok = @($done | Where-Object ok)
$failed = @($done | Where-Object { -not $_.ok })

# Lead time: commit time -> end of the successful deployment run. Commit date from the local clone; if the commit is not there it is skipped. / Tiempo de entrega.
$lead = foreach ($d in $ok) {
    $c = git show -s --format=%cI $d.sha 2>$null
    if ($LASTEXITCODE -eq 0 -and $c) { ($d.at - ([datetime]$c).ToUniversalTime()).TotalHours }
}
# Time to restore: from each failed run to the next successful one. / Recuperación: de cada falla al siguiente éxito.
$restore = foreach ($f in $failed) {
    $next = $ok | Where-Object { $_.at -gt $f.at } | Select-Object -First 1
    if ($next) { ($next.at - $f.at).TotalHours }
}
function Get-Median($v) { $s = @($v | Sort-Object); if ($s.Count -eq 0) { return $null }; $m = [int][math]::Floor($s.Count / 2); if ($s.Count % 2) { $s[$m] } else { ($s[$m - 1] + $s[$m]) / 2 } }
function Get-Rounded($x) { if ($null -eq $x) { $null } else { [math]::Round([double]$x, 2) } }

$result = [ordered]@{
    windowDays                 = $Days
    deployments                = $done.Count
    deploymentsPerWeek         = Get-Rounded ($ok.Count / ($Days / 7))
    leadTimeHoursMedian        = Get-Rounded (Get-Median $lead)
    changeFailureRatePercent   = if ($done.Count) { Get-Rounded (100 * $failed.Count / $done.Count) } else { $null }
    timeToRestoreHoursMedian   = Get-Rounded (Get-Median $restore)
}
if ($Json) { $result | ConvertTo-Json; return }
"DORA (last $Days days, workflow $Workflow) / ultimos $Days dias"
foreach ($k in $result.Keys) { '{0,-28} {1}' -f $k, $(if ($null -eq $result[$k]) { 'n/a' } else { $result[$k] }) }
if ($done.Count -eq 0) { 'No finished deployments in the window. / Sin despliegues terminados en la ventana.' }
