// Azure Policy as code (step 21, UC-173): three guard rails that match what Faro's own modules already do. WRITTEN AND COMPILED ONLY: never deployed (premise 17, no Azure).
// Azure Policy como código: tres barandas que coinciden con lo que ya hacen los módulos de Faro. SOLO ESCRITO Y COMPILADO: nunca se despliega (premisa 17).
// Scope: the subscription (Azure requires it for policy definitions), unlike main.bicep. Aliases follow the public Azure Policy reference and were not checked against a live tenant. / Los alias siguen la referencia pública y no se verificaron contra un tenant real.
targetScope = 'subscription'

@description('Deny blocks the deployment; Audit only reports it. Start with Audit on an existing group. / Deny bloquea; Audit solo informa.')
@allowed(['Audit', 'Deny'])
param effect string = 'Audit'

var rules = [
  {
    name: 'faro-container-registry-no-admin-user'
    display: 'Faro: container registries must not enable the admin user / Los registries no habilitan el usuario admin'
    resourceType: 'Microsoft.ContainerRegistry/registries'
    alias: 'Microsoft.ContainerRegistry/registries/adminUserEnabled'
    bad: true
  }
  {
    name: 'faro-sql-no-public-network'
    display: 'Faro: SQL servers must not allow public network access / Los SQL no permiten acceso de red público'
    resourceType: 'Microsoft.Sql/servers'
    alias: 'Microsoft.Sql/servers/publicNetworkAccess'
    bad: 'Enabled'
  }
  {
    name: 'faro-keyvault-purge-protection'
    display: 'Faro: Key Vaults must have purge protection / Los Key Vault tienen protección contra purga'
    resourceType: 'Microsoft.KeyVault/vaults'
    alias: 'Microsoft.KeyVault/vaults/enablePurgeProtection'
    bad: false
  }
]

resource definitions 'Microsoft.Authorization/policyDefinitions@2023-04-01' = [for r in rules: {
  name: r.name
  properties: {
    displayName: r.display
    policyType: 'Custom'
    mode: 'Indexed'
    parameters: {
      effect: {
        type: 'String'
        allowedValues: ['Audit', 'Deny']
        defaultValue: 'Audit'
      }
    }
    policyRule: {
      if: {
        allOf: [
          { field: 'type', equals: r.resourceType }
          { field: r.alias, equals: r.bad }
        ]
      }
      then: { effect: '[parameters(\'effect\')]' }
    }
  }
}]

resource assignments 'Microsoft.Authorization/policyAssignments@2024-04-01' = [for (r, i) in rules: {
  name: '${r.name}-assignment'
  properties: {
    displayName: r.display
    policyDefinitionId: definitions[i].id
    parameters: {
      effect: { value: effect }
    }
  }
}]
