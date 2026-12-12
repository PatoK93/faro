// Key Vault with RBAC (no access policies). Purge protection stays off on purpose so "delete and purge" can free the name for the next create-test-destroy cycle (premise 16).
// Key Vault con RBAC. La protección contra purga queda apagada a propósito para poder borrar y purgar y liberar el nombre en el siguiente ciclo crear-probar-destruir.
param name string
param location string
param tags object
param principalId string
@description('Stable text (the identity name) that seeds the role assignment names, so what-if can predict them.')
param roleSeed string
param tenantId string = tenant().tenantId

var secretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    tenantId: tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

resource reader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, roleSeed, secretsUserRoleId)
  scope: vault
  properties: {
    principalId: principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', secretsUserRoleId)
  }
}

output uri string = vault.properties.vaultUri
