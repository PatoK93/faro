// Service Bus Basic: queues only, which is all Faro uses (billing.commands, bookings.replies and analytics.events). Basic has no topics; the roadmap's emulator covers topics locally.
// The identity gets Sender and Receiver, not Owner (least privilege, UC-91).
// Service Bus Basic: solo colas, que es todo lo que usa Faro. Basic no tiene topics. La identidad recibe Sender y Receiver, no Owner (mínimo privilegio).
param name string
param location string
param tags object
param principalId string
@description('Stable text (the identity name) that seeds the role assignment names, so what-if can predict them.')
param roleSeed string

var senderRoleId = '69a216fc-b8fb-44d8-bc22-1f3c2cd27a39'
var receiverRoleId = '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'

resource namespace 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' = {
  name: name
  location: location
  tags: tags
  sku: { name: 'Basic', tier: 'Basic' }
  properties: {
    minimumTlsVersion: '1.2'
    disableLocalAuth: true
  }
}

resource queues 'Microsoft.ServiceBus/namespaces/queues@2022-10-01-preview' = [for q in ['billing.commands', 'bookings.replies', 'analytics.events']: {
  parent: namespace
  name: q
  properties: {
    maxDeliveryCount: 10
    lockDuration: 'PT1M'
    deadLetteringOnMessageExpiration: true
    defaultMessageTimeToLive: 'PT1H'
  }
}]

resource roles 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for roleId in [senderRoleId, receiverRoleId]: {
  name: guid(namespace.id, roleSeed, roleId)
  scope: namespace
  properties: {
    principalId: principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleId)
  }
}]

output fqdn string = '${namespace.name}.servicebus.windows.net'
