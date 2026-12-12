<#
.SYNOPSIS
  Validates the Azure infrastructure as code without creating anything that costs money (UC-95, NFR-41).
  Valida la infraestructura como código de Azure sin crear nada que cueste (UC-95, NFR-41).
.DESCRIPTION
  1. bicep build + linter (rules are errors, see deploy/bicep/bicepconfig.json) for main.bicep and the parameter file.
  2. With -WhatIf: creates an EMPTY resource group (free), runs `az deployment group what-if` (free, creates nothing), and deletes the group again.
     Needs `az login` and the resource providers registered (az provider register -n <name>). Requires -SqlAdminLogin and -SqlAdminObjectId (your Entra user).
  Nothing is ever deployed by this script. / Este script nunca despliega nada.
.EXAMPLE
  pwsh tools/azure/validate.ps1
  pwsh tools/azure/validate.ps1 -WhatIf -SqlAdminLogin me@contoso.com -SqlAdminObjectId <guid>
#>
[CmdletBinding()]
param(
    [switch]$WhatIf,
    [string]$SqlAdminLogin,
    [string]$SqlAdminObjectId,
    [string]$ResourceGroup = 'rg-faro-whatif',
    [string]$Location = 'eastus2'
)
$ErrorActionPreference = 'Stop'
$bicep = Join-Path $PSScriptRoot '../../deploy/bicep'
Push-Location $bicep
try {
    az bicep build --file main.bicep --stdout | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'main.bicep does not compile or fails the linter.' }
    az bicep build-params --file params/dev.bicepparam --stdout | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'params/dev.bicepparam is invalid.' }
    Write-Host 'OK: Bicep compiles and passes the linter. / Bicep compila y pasa el linter.'

    if ($WhatIf) {
        if (-not $SqlAdminLogin -or -not $SqlAdminObjectId) { throw '-WhatIf needs -SqlAdminLogin and -SqlAdminObjectId.' }
        $tenant = az account show --query tenantId -o tsv
        az group create --name $ResourceGroup --location $Location --tags purpose=whatif-only -o none
        try {
            $extra = @("sqlAdminLogin=$SqlAdminLogin", "sqlAdminObjectId=$SqlAdminObjectId", "entraAuthority=https://login.microsoftonline.com/$tenant/v2.0", 'entraAudience=00000000-0000-0000-0000-000000000000', 'deployApps=false')
            az deployment group what-if --resource-group $ResourceGroup --template-file main.bicep --parameters params/dev.bicepparam --parameters @extra
        }
        finally {
            az group delete --name $ResourceGroup --yes --no-wait
            Write-Host "Group $ResourceGroup deleted (it was empty). / Grupo borrado (estaba vacío)."
        }
    }
}
finally { Pop-Location }
