<#
.SYNOPSIS
  Deletes and recreates the whole local environment with Microsoft's emulators (SQL Server, Service Bus emulator, Redis, Keycloak, API, Billing, Web) with one command,
  no portal and no cloud (UC-95). The local counterpart of "delete the resource group and deploy again".
  Borra y recrea todo el entorno local con los emuladores de Microsoft con un solo comando, sin portal ni nube (UC-95). La contraparte local de «borrar el grupo y desplegar de nuevo».
.EXAMPLE
  pwsh tools/azure/reset-local.ps1
#>
$ErrorActionPreference = 'Stop'
$compose = Join-Path $PSScriptRoot '../../deploy/compose'
Push-Location $compose
try {
    if (-not (Test-Path .env)) { throw 'Create deploy/compose/.env from .env.example first. / Crear deploy/compose/.env desde .env.example.' }
    docker compose down -v --remove-orphans
    docker compose up -d --build --wait
    docker compose ps
}
finally { Pop-Location }
