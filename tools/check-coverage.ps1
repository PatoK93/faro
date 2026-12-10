<#
 NFR-03: fails if line coverage of Faro.Domain is below the threshold (default 80).
 NFR-03: falla si la cobertura de líneas de Faro.Domain baja del umbral (por defecto 80).
 Usage / Uso: pwsh tools/check-coverage.ps1 [-Threshold 80]
#>
param([int]$Threshold = 80)
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot '../TestResults/coverage'
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
dotnet test --project (Join-Path $PSScriptRoot '../tests/Faro.Domain.Tests') --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml --results-directory $out
if ($LASTEXITCODE -ne 0) { throw 'Domain tests failed / fallaron las pruebas de dominio' }
$file = Get-ChildItem $out -Recurse -Filter coverage.cobertura.xml | Select-Object -First 1
[xml]$xml = Get-Content $file.FullName
$pkg = $xml.coverage.packages.package | Where-Object { $_.name -eq 'Faro.Domain' }
$rate = if ($pkg) { [double]$pkg.'line-rate' * 100 } else { [double]$xml.coverage.'line-rate' * 100 }
'{0:N1}% line coverage in Faro.Domain (threshold {1}%) / cobertura de líneas en Faro.Domain' -f $rate, $Threshold
if ($rate -lt $Threshold) { Write-Error "Coverage below threshold / Cobertura bajo el umbral"; exit 1 }
