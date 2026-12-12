// Log Analytics for the Container Apps environment, with a daily cap so logs can never become the surprise on the bill (UC-96).
// Log Analytics para el entorno de Container Apps, con tope diario para que los logs no sean la sorpresa de la factura (UC-96).
param name string
param location string
param tags object

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: json('0.1') }
  }
}

output workspaceId string = workspace.id
output customerId string = workspace.properties.customerId
