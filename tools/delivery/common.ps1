# Shared by the delivery scripts (step 13). Dot-source it. Works in Windows PowerShell 5.1 and pwsh 7.
# Común a los scripts de entrega (paso 13). Se carga con punto. Funciona en Windows PowerShell 5.1 y pwsh 7.
$ErrorActionPreference = 'Stop'
$script:Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$script:ClusterName = 'faro-delivery'
$script:Ports = @{ dev = @{ web = 4210; webReact = 4211; api = 5110 }; prod = @{ web = 4220; webReact = 4221; api = 5120 } }

function Invoke-Native {
    # Runs a native command and fails on a non-zero exit code. / Corre un comando nativo y falla si el código de salida no es 0.
    param([Parameter(Mandatory)][string]$File, [string[]]$Arguments = @())
    # Native tools (kind, helm) print progress to stderr; Windows PowerShell 5.1 would turn that into an error under 'Stop'. / Las herramientas nativas escriben progreso a stderr y PS 5.1 lo volvería error.
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { & $File @Arguments } finally { $ErrorActionPreference = $old }
    # Never print the arguments: they can carry a connection string or a password. / Nunca imprimir los argumentos: pueden llevar una contraseña.
    if ($LASTEXITCODE -ne 0) { throw "$File $(@($Arguments | Select-Object -First 2) -join ' ') ... failed (exit $LASTEXITCODE) / falló" }
}

function Get-Namespace([string]$Env) { "faro-$Env" }

function Test-Native {
    # True if a native command exits 0; never throws (Windows PowerShell 5.1 turns stderr into errors under 'Stop'). / Verdadero si sale con 0; nunca lanza excepción.
    param([Parameter(Mandatory)][string]$File, [string[]]$Arguments = @())
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { & $File @Arguments *> $null; return ($LASTEXITCODE -eq 0) } finally { $ErrorActionPreference = $old }
}

# Fallback for machines where an antivirus intercepts TLS to localhost (x509 errors, docs/runbook.md): FARO_KUBE_VIA_DOCKER=1 runs kubectl and helm
# in a container on the kind network, which talks to the API server by its internal name. Same commands, same results; only where they run changes.
# Respaldo para PCs donde un antivirus intercepta el TLS a localhost: kubectl y helm corren en un contenedor en la red de kind.
$script:ViaDocker = ($env:FARO_KUBE_VIA_DOCKER -eq '1')
$script:ToolsImage = 'alpine/k8s:1.34.1'
if ($script:ViaDocker) {
    $script:KubeCfg = Join-Path ([IO.Path]::GetTempPath()) 'faro-delivery.kubeconfig'
    # The cluster may not exist yet (cluster.ps1 creates it); the next script that runs finds it. / El clúster puede no existir todavía.
    if (Test-Native docker @('container', 'inspect', "$ClusterName-control-plane")) { kind get kubeconfig --name $ClusterName --internal | Set-Content $script:KubeCfg -Encoding ascii }
    function Invoke-InTools([string]$Tool, [string[]]$ToolArgs, $Pipe) {
        $mapped = $ToolArgs | ForEach-Object { ($_ -replace [regex]::Escape($script:Root), '/work') -replace '\\', '/' }
        $Pipe | docker run --rm -i --network kind -v "$($script:KubeCfg):/kube/config:ro" -v "$($script:Root):/work:ro" -e KUBECONFIG=/kube/config -e HOME=/tmp -w /work $script:ToolsImage $Tool @mapped
    }
    function kubectl { Invoke-InTools 'kubectl' $args $input }
    function helm { Invoke-InTools 'helm' $args $input }
}

function Start-SqlPortForward {
    # Opens localhost:<port> to the environment's SQL Server and returns a handle for Stop-SqlPortForward. / Abre localhost:<puerto> al SQL del entorno.
    param([string]$Namespace, [int]$Port)
    if ($script:ViaDocker) {
        docker rm -f faro-pf *> $null
        Invoke-Native docker @('run', '-d', '--name', 'faro-pf', '--network', 'kind', '-p', "${Port}:${Port}", '-v', "$($script:KubeCfg):/kube/config:ro", '-e', 'KUBECONFIG=/kube/config', $script:ToolsImage,
            'kubectl', '-n', $Namespace, 'port-forward', '--address', '0.0.0.0', 'svc/sql', "${Port}:1433") | Out-Null
        return 'faro-pf'
    }
    return (Start-Process kubectl -ArgumentList @('-n', $Namespace, 'port-forward', 'svc/sql', "${Port}:1433") -PassThru -WindowStyle Hidden)
}
function Stop-SqlPortForward($Handle) {
    if ($script:ViaDocker) { docker rm -f faro-pf *> $null } elseif ($Handle -and -not $Handle.HasExited) { Stop-Process -Id $Handle.Id -Force }
}

function Import-ImageToKind([string]$Image) {
    # Pulls the image if missing and loads it into the node. Docker's containerd image store can fail `kind load docker-image` ("content digest not found"): then export one platform and load the archive.
    # Trae la imagen si falta y la carga al nodo. Si falla `kind load docker-image`, exporta una plataforma y carga el archivo.
    if (-not (Test-Native docker @('image', 'inspect', $Image))) { Invoke-Native docker @('pull', $Image) }
    if (Test-Native kind @('load', 'docker-image', $Image, '--name', $script:ClusterName)) { return }
    $tar = Join-Path ([IO.Path]::GetTempPath()) ('faro-img-' + [guid]::NewGuid().ToString('N') + '.tar')
    try {
        Invoke-Native docker @('save', '--platform', 'linux/amd64', '-o', $tar, $Image)
        Invoke-Native kind @('load', 'image-archive', $tar, '--name', $script:ClusterName)
    }
    finally { Remove-Item $tar -Force -ErrorAction SilentlyContinue }
}
