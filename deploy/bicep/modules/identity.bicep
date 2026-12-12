// One user-assigned managed identity shared by the API and Billing: no passwords or keys anywhere (UC-91).
// Una identidad administrada asignada por usuario compartida por la API y Facturación: sin claves ni contraseñas (UC-91).
param name string
param location string
param tags object

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: name
  location: location
  tags: tags
}

output id string = identity.id
output principalId string = identity.properties.principalId
output clientId string = identity.properties.clientId
