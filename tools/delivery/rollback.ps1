<#
Rollback (UC-105, NFR-47): goes back to the previous Helm revision (or -Revision N) of the app and repeats the smoke test on the version it returns to.
Rollback: vuelve a la revisión anterior de Helm (o -Revision N) de la app y repite la prueba de humo con la versión a la que vuelve.
The database is NOT rolled back: migrations are backward compatible (expand/contract, docs/delivery.md). / La base NO se revierte: las migraciones son compatibles hacia atrás.
Usage / Uso: tools/delivery/rollback.ps1 -Env prod [-Revision 3]
#>
param([Parameter(Mandatory)][ValidateSet('dev', 'prod')][string]$Env, [int]$Revision = 0)
. "$PSScriptRoot/common.ps1"
$ns = Get-Namespace $Env
if ($Revision -eq 0) {
    $history = helm history faro -n $ns -o json | ConvertFrom-Json
    $current = ($history | Where-Object { $_.status -eq 'deployed' } | Select-Object -Last 1).revision
    # The last revision before the current one that was healthy (deployed or superseded), not a failed one. / La última anterior a la actual que estuvo sana.
    $Revision = ($history | Where-Object { $_.revision -lt $current -and $_.status -eq 'superseded' } | Select-Object -Last 1).revision
    if (-not $Revision) { throw "No previous revision to go back to in $ns / No hay revisión anterior" }
}
$target = (helm get values faro -n $ns --revision $Revision -o json | ConvertFrom-Json).version
"Rolling $ns back to revision $Revision (version $target)"
Invoke-Native helm @('rollback', 'faro', "$Revision", '-n', $ns, '--wait', '--timeout', '5m')
& "$PSScriptRoot/smoke.ps1" -Env $Env -ExpectedVersion $target
exit $LASTEXITCODE
