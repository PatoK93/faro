<#
.SYNOPSIS
  Creates (or removes) the Entra ID objects Faro needs: an API app registration with roles and an access_as_user scope, a public SPA registration (code + PKCE), and the
  tenant/member claims. Idempotent: running it again changes nothing. Free: Entra ID costs nothing. Creates no secret of any kind.
  Crea (o borra) los objetos de Entra ID que necesita Faro: registro de la API con roles y alcance access_as_user, registro SPA público (código + PKCE) y los claims de
  tenant y miembro. Idempotente. Gratis. No crea ningún secreto.
.EXAMPLE
  pwsh tools/entra/setup.ps1                 # create; prints the values for environment.azure.ts and Bicep (no secrets)
  pwsh tools/entra/setup.ps1 -AssignMe Admin # also gives the signed-in user a role and the seeded tenant/member ids
  pwsh tools/entra/setup.ps1 -Remove         # delete both registrations
#>
[CmdletBinding()]
param(
    [string]$SpaRedirectUri = 'http://localhost:4200/',
    [ValidateSet('None', 'Member', 'Operator', 'Admin', 'Platform')][string]$AssignMe = 'None',
    # Synthetic ids of the seeded tenant and member (DevSeeder). / Ids sintéticos del tenant y miembro de la semilla (DevSeeder).
    [string]$TenantId = '11111111-1111-4111-8111-111111111111',
    [string]$MemberId = '22222222-2222-4222-8222-222222222222',
    [switch]$Remove
)
$ErrorActionPreference = 'Stop'
$apiName = 'faro-api'
$spaName = 'faro-web'
$azureCliAppId = '04b07795-8ddb-461a-bbee-02f9e1bf7b46' # Microsoft's public Azure CLI client: lets us request a token to verify the claims / cliente público de Azure CLI: permite pedir un token para verificar los claims
# Fixed ids so a second run finds the same scope and roles. / Ids fijos para que una segunda corrida encuentre el mismo alcance y los mismos roles.
$scopeId = '5a6f1c2e-3b4d-4e5f-8a9b-0c1d2e3f4a50'
$roles = @(
    @{ id = '6b7a2d3f-4c5e-4f60-9b0c-1d2e3f4a5b61'; value = 'Member'; name = 'Member' },
    @{ id = '7c8b3e4a-5d6f-4071-8c1d-2e3f4a5b6c72'; value = 'Operator'; name = 'Operator' },
    @{ id = '8d9c4f5b-6e70-4182-9d2e-3f4a5b6c7d83'; value = 'TenantAdmin'; name = 'Tenant administrator' },
    @{ id = '9eadb06c-7f81-4293-8e3f-4a5b6c7d8e94'; value = 'PlatformAdmin'; name = 'Platform administrator' }
)

function Invoke-Graph([string]$Method, [string]$Path, $Body) {
    $args2 = @('rest', '--method', $Method, '--url', "https://graph.microsoft.com/v1.0$Path", '--headers', 'Content-Type=application/json')
    if ($null -ne $Body) {
        $file = New-TemporaryFile
        ($Body | ConvertTo-Json -Depth 20 -Compress) | Set-Content -Path $file -Encoding utf8
        $args2 += @('--body', "@$file")
    }
    $out = & az @args2
    if ($LASTEXITCODE -ne 0) { throw "Graph $Method $Path failed" }
    if ($out) { $out | ConvertFrom-Json }
}

function Get-App([string]$Name) {
    $found = az ad app list --display-name $Name --query "[0]" -o json | ConvertFrom-Json
    $found
}

if ($Remove) {
    foreach ($n in @($spaName, $apiName)) {
        $a = Get-App $n
        if ($a) { az ad app delete --id $a.id; Write-Host "Deleted $n" } else { Write-Host "$n not found" }
    }
    return
}

# --- API registration ---
$api = Get-App $apiName
if (-not $api) { $api = az ad app create --display-name $apiName --sign-in-audience AzureADMyOrg -o json | ConvertFrom-Json }
$appId = $api.appId
$noDashes = $appId -replace '-', ''
$ext = @('tenantId', 'memberId')
$existingExt = (Invoke-Graph GET "/applications/$($api.id)/extensionProperties").value | ForEach-Object { $_.name }
foreach ($e in $ext) {
    if (-not ($existingExt -contains "extension_${noDashes}_$e")) {
        Invoke-Graph POST "/applications/$($api.id)/extensionProperties" @{ name = $e; dataType = 'String'; targetObjects = @('User') } | Out-Null
    }
}
$claimNames = $ext | ForEach-Object { "extension_${noDashes}_$_" }
$patch = @{
    identifierUris = @("api://$appId")
    api = @{
        requestedAccessTokenVersion = 2
        oauth2PermissionScopes = @(@{
                id = $scopeId; value = 'access_as_user'; type = 'User'; isEnabled = $true
                adminConsentDisplayName = 'Use Faro as the signed-in user'; adminConsentDescription = 'Allows the app to call the Faro API on behalf of the signed-in user.'
                userConsentDisplayName = 'Use Faro as you'; userConsentDescription = 'Allows the app to call the Faro API on your behalf.'
            })
    }
    appRoles = @($roles | ForEach-Object {
            @{ id = $_.id; value = $_.value; displayName = $_.name; description = "Faro role $($_.value) (BR-60)"; allowedMemberTypes = @('User'); isEnabled = $true }
        })
    optionalClaims = @{ accessToken = @($claimNames | ForEach-Object { @{ name = $_; source = 'user'; essential = $false } }) }
}
Invoke-Graph PATCH "/applications/$($api.id)" $patch | Out-Null
# Pre-authorizing needs the scope to exist already, so it is a second call. / Preautorizar necesita que el alcance ya exista, por eso es una segunda llamada.
Invoke-Graph PATCH "/applications/$($api.id)" @{ api = @{ preAuthorizedApplications = @(@{ appId = $azureCliAppId; delegatedPermissionIds = @($scopeId) }) } } | Out-Null
if (-not (az ad sp list --filter "appId eq '$appId'" --query "[0].id" -o tsv)) { az ad sp create --id $appId -o none }

# --- SPA registration (public client: no secret) ---
$spa = Get-App $spaName
if (-not $spa) { $spa = az ad app create --display-name $spaName --sign-in-audience AzureADMyOrg -o json | ConvertFrom-Json }
$spaPatch = @{
    spa = @{ redirectUris = @($SpaRedirectUri) }
    requiredResourceAccess = @(@{ resourceAppId = $appId; resourceAccess = @(@{ id = $scopeId; type = 'Scope' }) })
}
Invoke-Graph PATCH "/applications/$($spa.id)" $spaPatch | Out-Null
if (-not (az ad sp list --filter "appId eq '$($spa.appId)'" --query "[0].id" -o tsv)) { az ad sp create --id $spa.appId -o none }

# --- Optionally give the signed-in user a role and the synthetic tenant/member ids ---
if ($AssignMe -ne 'None') {
    $roleValue = @{ Member = 'Member'; Operator = 'Operator'; Admin = 'TenantAdmin'; Platform = 'PlatformAdmin' }[$AssignMe]
    $role = $roles | Where-Object { $_.value -eq $roleValue }
    $me = az ad signed-in-user show --query id -o tsv
    $sp = az ad sp list --filter "appId eq '$appId'" --query "[0].id" -o tsv
    $assigned = (Invoke-Graph GET "/users/$me/appRoleAssignments").value | Where-Object { $_.resourceId -eq $sp -and $_.appRoleId -eq $role.id }
    if (-not $assigned) { Invoke-Graph POST "/users/$me/appRoleAssignments" @{ principalId = $me; resourceId = $sp; appRoleId = $role.id } | Out-Null }
    # A platform operator has no tenant (BR-63): no extension attributes. / Un operador de plataforma no tiene tenant (BR-63): sin atributos de extensión.
    if ($AssignMe -ne 'Platform') { Invoke-Graph PATCH "/users/$me" @{ "extension_${noDashes}_tenantId" = $TenantId; "extension_${noDashes}_memberId" = $MemberId } | Out-Null }
}

$tenant = az account show --query tenantId -o tsv
[pscustomobject]@{
    issuer     = "https://login.microsoftonline.com/$tenant/v2.0"
    apiAudience = $appId
    apiScope   = "api://$appId/access_as_user"
    spaClientId = $spa.appId
    tenantClaim = "extn.tenantId"
    memberClaim = "extn.memberId"
} | Format-List
Write-Host 'No secrets were created. / No se creó ningún secreto.'
