<#
 NFR-03 / NFR-20: fails if line coverage of the domain of ALL modules is below the threshold (default 80). The domain is every type in the
 Faro.<Module>.Domain namespaces plus the shared kernel's rule types (DomainException, TimeInterval, ids, Currency).
 NFR-03 / NFR-20: falla si la cobertura de líneas del dominio de TODOS los módulos baja del umbral (por defecto 80). El dominio son los
 tipos de los namespaces Faro.<Módulo>.Domain más los tipos de reglas del núcleo compartido (DomainException, TimeInterval, ids, Currency).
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
$domain = '^Faro\.(Tenants|Bookings|Billing)\.Domain\.|^Faro\.SharedKernel\.(DomainException|DomainErrorCode|TimeInterval|TenantId|Currency)'
$lines = $xml.coverage.packages.package.classes.class | Where-Object { $_.name -match $domain } | ForEach-Object { $_.lines.line } | Where-Object { $_ }
$total = @($lines).Count
$hit = @($lines | Where-Object { [int]$_.hits -gt 0 }).Count
if ($total -eq 0) { throw 'No domain lines found in the coverage report / No hay líneas de dominio en el informe' }
$rate = 100.0 * $hit / $total
'{0:N1}% line coverage in the domain of all modules ({1}/{2} lines, threshold {3}%) / cobertura de líneas del dominio de todos los módulos' -f $rate, $hit, $total, $Threshold
if ($rate -lt $Threshold) { Write-Error "Coverage below threshold / Cobertura bajo el umbral"; exit 1 }
