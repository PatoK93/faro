// App Configuration with the feature flag that turns the availability cache on and off without a redeploy (UC-93). The identity only reads (Data Reader).
// App Configuration con el feature flag que enciende y apaga la caché de disponibilidad sin redesplegar (UC-93). La identidad solo lee (Data Reader).
param name string
param location string
param tags object
param principalId string
@description('Stable text (the identity name) that seeds the role assignment names, so what-if can predict them.')
param roleSeed string
@allowed(['free', 'standard'])
param sku string = 'free'

var dataReaderRoleId = '516239f1-63e1-4d78-a4de-a74fb236a071'

resource store 'Microsoft.AppConfiguration/configurationStores@2023-03-01' = {
  name: name
  location: location
  tags: tags
  sku: { name: sku }
  properties: { disableLocalAuth: true }
}

resource availabilityCache 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: store
  name: '.appconfig.featureflag~2Favailability-cache'
  properties: {
    contentType: 'application/vnd.microsoft.appconfig.ff+json;charset=utf-8'
    value: '{"id":"availability-cache","description":"Redis availability cache (UC-32, UC-93)","enabled":true,"conditions":{"client_filters":[]}}'
  }
}

resource reader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(store.id, roleSeed, dataReaderRoleId)
  scope: store
  properties: {
    principalId: principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', dataReaderRoleId)
  }
}

output endpoint string = store.properties.endpoint
