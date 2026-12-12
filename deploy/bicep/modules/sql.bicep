// Azure SQL: logical server with Entra-only authentication (no SQL password exists) and one database per service (Faro, FaroBilling).
// The free offer (useFreeLimit) pauses the database when the monthly free vCore seconds run out instead of charging (UC-96).
// After the first deploy, tools/azure/grant-sql.sql gives the managed identity access to each database (a contained user cannot be created from Bicep).
// Azure SQL: servidor lógico solo con autenticación de Entra (no existe clave SQL) y una base por servicio. La oferta gratuita pausa la base al agotar la cuota en vez de cobrar.
// Tras el primer despliegue, tools/azure/grant-sql.sql da acceso a la identidad administrada en cada base.
param name string
param location string
param tags object
param entraAdminLogin string
param entraAdminObjectId string
param tenantId string = tenant().tenantId

resource server 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: name
  location: location
  tags: tags
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      login: entraAdminLogin
      sid: entraAdminObjectId
      tenantId: tenantId
      azureADOnlyAuthentication: true
    }
  }
}

// 0.0.0.0 means "Azure services only". Private endpoints replace it in production (out of scope, see docs/costs.md).
// 0.0.0.0 significa «solo servicios de Azure». En producción lo reemplazan los private endpoints (fuera de alcance, ver docs/costs.md).
resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: server
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource databases 'Microsoft.Sql/servers/databases@2023-08-01-preview' = [for db in ['Faro', 'FaroBilling']: {
  parent: server
  name: db
  location: location
  tags: tags
  sku: { name: 'GP_S_Gen5_2', tier: 'GeneralPurpose' }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368
  }
}]

output fqdn string = server.properties.fullyQualifiedDomainName
