<#
Builds the six images once with a version (UC-101). The same images go to dev and then prod; nothing is rebuilt per environment.
Construye las seis imágenes una vez con una versión. Las mismas imágenes van a dev y después a prod; nada se reconstruye por entorno.
Usage / Uso: tools/delivery/build-images.ps1 -Version 0.13.0 [-ImagePrefix ghcr.io/owner/]
#>
param([Parameter(Mandatory)][string]$Version, [string]$ImagePrefix = '')
. "$PSScriptRoot/common.ps1"
foreach ($i in @(@{ n = 'api'; f = 'Api' }, @{ n = 'gateway'; f = 'Gateway' }, @{ n = 'billing'; f = 'Billing' }, @{ n = 'web'; f = 'Web' }, @{ n = 'web-react'; f = 'WebReact' }, @{ n = 'ai'; f = 'Ai' })) {
    Invoke-Native docker @('build', '-f', "$Root/deploy/docker/$($i.f).Dockerfile", '--build-arg', "VERSION=$Version", '-t', "${ImagePrefix}faro-$($i.n):$Version", $Root)
}
