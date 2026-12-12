// Container registry for the three images. Basic is the cheapest SKU; the apps pull with the managed identity (AcrPull), not with an admin password (UC-91).
// Registro de imágenes. Basic es el SKU más barato; las apps descargan con la identidad administrada (AcrPull), no con clave de administrador (UC-91).
param name string
param location string
param tags object
param principalId string
@description('Stable text (the identity name) that seeds the role assignment names, so what-if can predict them.')
param roleSeed string

var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: name
  location: location
  tags: tags
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

resource pull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, roleSeed, acrPullRoleId)
  scope: registry
  properties: {
    principalId: principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
  }
}

output loginServer string = registry.properties.loginServer
