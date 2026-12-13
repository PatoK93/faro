<#
Runs the EF migration bundles (API and Billing) against an environment's SQL Server (UC-103). A bundle is a self-contained executable built from the
migrations of the code being released: the pipeline applies exactly what the artifact carries. The apps start with MigrateOnStartup off.
Corre los bundles de migraciones de EF (API y Facturación) contra el SQL del entorno. El pipeline aplica exactamente lo que trae el artefacto.
Migrations must be backward compatible (expand/contract) so the previous app version still works on the new schema: that is what makes a rollback safe.
Las migraciones deben ser compatibles hacia atrás (expandir/contraer): eso hace seguro el rollback.
Usage / Uso: tools/delivery/migrate.ps1 -Env dev
#>
param([Parameter(Mandatory)][ValidateSet('dev', 'prod')][string]$Env, [int]$LocalPort = 14330)
. "$PSScriptRoot/common.ps1"
$ns = Get-Namespace $Env
$rid = if ($IsLinux) { 'linux-x64' } else { 'win-x64' }
$exe = if ($rid -eq 'win-x64') { '.exe' } else { '' }
$out = Join-Path $Root 'artifacts/efbundles'
New-Item -ItemType Directory -Force $out | Out-Null
Push-Location $Root
try {
    Invoke-Native dotnet @('tool', 'restore')
    # A clean checkout (the runner) has no obj/: dotnet ef does not restore by itself, and the self-contained bundle needs the runtime-specific assets. / Un checkout limpio (el runner) no tiene obj/: dotnet ef no restaura solo y el bundle autocontenido necesita los assets del runtime.
    Invoke-Native dotnet @('restore', 'src/Faro.Api/Faro.Api.csproj', '-r', $rid)
    Invoke-Native dotnet @('restore', 'services/Faro.Billing.Service/Faro.Billing.Service.csproj', '-r', $rid)
    Invoke-Native dotnet @('ef', 'migrations', 'bundle', '--project', 'src/Faro.Api', '--output', "$out/api$exe", '--target-runtime', $rid, '--self-contained', '--force')
    Invoke-Native dotnet @('ef', 'migrations', 'bundle', '--project', 'services/Faro.Billing.Service', '--context', 'BillingDbContext', '--output', "$out/billing$exe", '--target-runtime', $rid, '--self-contained', '--force')
}
finally { Pop-Location }

$pw = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((kubectl -n $ns get secret faro-env-secrets -o jsonpath='{.data.SQL_PASSWORD}')))
$pf = Start-SqlPortForward -Namespace $ns -Port $LocalPort
try {
    $deadline = (Get-Date).AddSeconds(30)
    while (-not (Test-NetConnection localhost -Port $LocalPort -InformationLevel Quiet -WarningAction SilentlyContinue)) {
        if ((Get-Date) -gt $deadline) { throw 'port-forward to SQL did not open / no abrió el port-forward' }
        Start-Sleep -Seconds 1
    }
    foreach ($m in @(@{ n = 'api'; db = 'Faro'; cfg = 'Faro' }, @{ n = 'billing'; db = 'FaroBilling'; cfg = 'Billing' })) {
        $cs = "Server=localhost,$LocalPort;Database=$($m.db);User Id=sa;Password=$pw;TrustServerCertificate=true"
        # The bundle starts the app's configuration, which requires the connection string too. / El bundle arranca la configuración de la app, que también la exige.
        Set-Item "Env:ConnectionStrings__$($m.cfg)" $cs
        $env:Logging__LogLevel__Default = 'Warning'
        Invoke-Native "$out/$($m.n)$exe" @('--connection', $cs)
    }
}
finally { Stop-SqlPortForward $pf }
