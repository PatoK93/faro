<#
 Gaps step 13 (UC-232, NFR-124): a quality gate with SonarQube, local and free. Starts SonarQube Community in a throwaway container, analyzes the
 solution with the SonarScanner for .NET and the domain test coverage, prints the quality gate and the main measures, and removes the container
 (premise 19). No account, no CI and no stored secret: the admin password and the token are random, live only in this run and die with the container.
 Gaps paso 13 (UC-232, NFR-124): un gate de calidad con SonarQube, local y gratis. Levanta SonarQube Community en un contenedor descartable, analiza
 la solución con el SonarScanner para .NET y la cobertura de las pruebas de dominio, muestra el quality gate y las medidas principales, y borra el
 contenedor (premisa 19). Sin cuenta, sin CI y sin secreto guardado: la clave de admin y el token son aleatorios, viven solo en esta corrida y mueren con el contenedor.
 Usage / Uso: powershell -File tools/quality/sonar.ps1 (or pwsh) [-Keep] [-NoFail]
   -Keep    leave SonarQube up at http://localhost:9000 to browse the issues (bring it down with: docker rm -f -v faro-sonarqube)
            dejar SonarQube arriba para recorrer los hallazgos (bajarlo con: docker rm -f -v faro-sonarqube)
   -NoFail  report a failed gate without a non-zero exit code / informar un gate caído sin código de salida distinto de cero
#>
param([switch]$Keep, [switch]$NoFail)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
$name = 'faro-sonarqube'
$url = 'http://localhost:9000'
$image = 'sonarqube:26.12.0.136340-community'   # pinned, latest community build on 2026-12-20 / fijada, última community al 2026-12-20
$scannerVersion = '12.2.0'
$tools = Join-Path ([IO.Path]::GetTempPath()) 'faro-sonar-tools'
$out = Join-Path $root 'TestResults/sonar'

# Works in Windows PowerShell 5.1 and PowerShell 7: Basic auth header built by hand. / Anda en Windows PowerShell 5.1 y PowerShell 7: header Basic armado a mano.
function New-Basic([string]$User, [string]$Password) { 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("$($User):$Password")) }
function Invoke-Sonar([string]$Method, [string]$Path, [hashtable]$Body, [string]$Auth) {
    $req = @{ Method = $Method; Uri = "$url$Path"; Headers = @{ Authorization = $Auth }; UseBasicParsing = $true }
    if ($Body) { $req.Body = $Body }
    Invoke-RestMethod @req
}

docker rm -f -v $name 2>$null | Out-Null
try {
    # 1. SonarQube in a container; the Elasticsearch bootstrap checks need kernel settings Docker Desktop does not have. / SonarQube en un contenedor.
    docker run -d --name $name -p 9000:9000 -e SONAR_ES_BOOTSTRAP_CHECKS_DISABLE=true $image | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'docker run failed / falló docker run' }
    $deadline = (Get-Date).AddMinutes(5)
    do {
        Start-Sleep -Seconds 5
        $status = try { (Invoke-RestMethod "$url/api/system/status" -UseBasicParsing).status } catch { 'STARTING' }
    } until ($status -eq 'UP' -or (Get-Date) -gt $deadline)
    if ($status -ne 'UP') { throw "SonarQube did not start (status $status) / SonarQube no arrancó" }

    # 2. Random admin password and an analysis token, only in memory. / Clave de admin aleatoria y token de análisis, solo en memoria.
    $first = New-Basic 'admin' 'admin'
    $bytes = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $plain = [Convert]::ToBase64String($bytes) + 'aA1!'
    Invoke-Sonar POST '/api/users/change_password' @{ login = 'admin'; previousPassword = 'admin'; password = $plain } $first | Out-Null
    $admin = New-Basic 'admin' $plain
    if ($Keep) { New-Item -ItemType Directory -Force (Join-Path $root 'TestResults') | Out-Null; Set-Content (Join-Path $root 'TestResults/sonar-admin.txt') $plain -Encoding utf8 }   # git-ignored, only to browse / ignorado por git, solo para recorrer
    $plain = $null
    $token = (Invoke-Sonar POST '/api/user_tokens/generate' @{ name = "faro-$(Get-Random)"; type = 'GLOBAL_ANALYSIS_TOKEN' } $admin).token

    # 3. Scanner as a tool outside the repo (no manifest change). / Scanner como herramienta fuera del repo.
    if (-not (Test-Path (Join-Path $tools 'dotnet-sonarscanner*'))) {
        dotnet tool install dotnet-sonarscanner --version $scannerVersion --tool-path $tools | Out-Null
    }
    $scanner = Join-Path $tools 'dotnet-sonarscanner'

    # 4. begin, build, domain tests with coverage (VS XML, the format the scanner imports), end. / begin, build, pruebas de dominio con cobertura, end.
    Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
    Push-Location $root
    try {
        & $scanner begin /k:faro /n:Faro "/d:sonar.host.url=$url" "/d:sonar.token=$token" "/d:sonar.cs.vscoveragexml.reportsPaths=TestResults/sonar/**/*.xml" "/d:sonar.exclusions=**/Generated/**,**/Migrations/**,**/node_modules/**,web-react/**,src/Faro.Web/**"
        if ($LASTEXITCODE -ne 0) { throw 'scanner begin failed / falló begin' }
        dotnet build Faro.sln -c Release
        if ($LASTEXITCODE -ne 0) { throw 'build failed / falló el build' }
        dotnet test --project tests/Faro.Domain.Tests -c Release --no-build --coverage --coverage-output-format xml --coverage-output coverage.xml --results-directory $out
        if ($LASTEXITCODE -ne 0) { throw 'domain tests failed / fallaron las pruebas de dominio' }
        & $scanner end "/d:sonar.token=$token"
        if ($LASTEXITCODE -ne 0) { throw 'scanner end failed / falló end' }
    }
    finally { Pop-Location }

    # 5. Wait for the server to process the report, then read the gate and the measures. / Esperar el procesamiento y leer gate y medidas.
    $deadline = (Get-Date).AddMinutes(5)
    do {
        Start-Sleep -Seconds 5
        $queue = Invoke-Sonar GET '/api/ce/component?component=faro' $null $admin
    } until ((-not $queue.queue -and $queue.current) -or (Get-Date) -gt $deadline)
    $gate = (Invoke-Sonar GET '/api/qualitygates/project_status?projectKey=faro' $null $admin).projectStatus
    $metrics = 'coverage,bugs,vulnerabilities,code_smells,security_hotspots,duplicated_lines_density,ncloc'
    $measures = (Invoke-Sonar GET "/api/measures/component?component=faro&metricKeys=$metrics" $null $admin).component.measures
    $measures | Sort-Object metric | ForEach-Object { '{0,-26} {1}' -f $_.metric, $_.value }
    "Quality gate / Gate de calidad: $($gate.status)"
    $gate.conditions | Where-Object { $_.status -ne 'OK' } | ForEach-Object { "  $($_.metricKey): $($_.actualValue) (threshold / umbral $($_.comparator) $($_.errorThreshold))" }
    if ($gate.status -eq 'ERROR' -and -not $NoFail) { $script:failed = $true }
}
finally {
    if ($Keep) { "SonarQube stays up at $url (user admin, password in TestResults/sonar-admin.txt, git-ignored; remove with docker rm -f -v $name) / SonarQube queda arriba (usuario admin, clave en TestResults/sonar-admin.txt)" }
    else { docker rm -f -v $name | Out-Null; "Container $name removed / Contenedor $name borrado" }
}
if ($script:failed) { Write-Error 'Quality gate failed / Gate de calidad caído'; exit 1 }
