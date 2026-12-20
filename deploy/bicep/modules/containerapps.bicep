// Container Apps: one environment (consumption plan, so idle apps cost close to nothing) with the API, Billing, faro-ai and Redis as a container.
// Every secret lives in Key Vault and is read with the managed identity (UC-91, UC-92); nothing sensitive is in this template.
// Container Apps: un entorno (plan de consumo, las apps ociosas casi no cuestan) con la API, Facturación y Redis como contenedor.
// Los secretos viven en Key Vault y se leen con la identidad administrada; esta plantilla no lleva nada sensible.
param location string
param tags object
param environmentName string
param workspaceName string
param identityId string
param identityClientId string
param registryServer string
param imageTag string
param sqlFqdn string
param serviceBusFqdn string
param keyVaultUri string
param appConfigEndpoint string
param corsOrigin string
param entraAuthority string
param entraAudience string
// faro-ai (step 15B, TD-25): PostgreSQL + pgvector is not created here (a managed server is not free); its DSN and the service key are Key Vault secrets `faro-ai-vector-dsn` and `faro-ai-service-key`.
// faro-ai: PostgreSQL con pgvector no se crea acá (un servidor administrado no es gratis); su DSN y la clave de servicio son secretos de Key Vault.
param aiProvider string = 'Bedrock'

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' existing = {
  name: workspaceName
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: environmentName
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: workspace.properties.customerId
        sharedKey: workspace.listKeys().primarySharedKey
      }
    }
  }
}

var identityBlock = {
  type: 'UserAssigned'
  userAssignedIdentities: { '${identityId}': {} }
}
var registries = [{ server: registryServer, identity: identityId }]
var sharedEnv = [
  { name: 'AZURE_CLIENT_ID', value: identityClientId }
  { name: 'KeyVault__Uri', value: keyVaultUri }
  { name: 'AppConfig__Endpoint', value: appConfigEndpoint }
  { name: 'Messaging__ServiceBusNamespace', value: serviceBusFqdn }
  { name: 'Logging__LogLevel__Default', value: 'Information' }
  { name: 'Logging__LogLevel__Microsoft', value: 'Warning' }
]

// Redis as a container (managed Redis has no free tier): internal TCP only, cache data only, losing it loses nothing (UC-32 fails open).
// Redis como contenedor (el administrado no tiene capa gratuita): solo TCP interno, solo datos de caché, perderlo no pierde nada.
resource redis 'Microsoft.App/containerApps@2025-01-01' = {
  name: 'faro-redis'
  location: location
  tags: tags
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      ingress: { external: false, targetPort: 6379, transport: 'tcp' }
    }
    template: {
      containers: [
        {
          name: 'redis'
          image: 'docker.io/library/redis:8-alpine'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 1 }
    }
  }
}

resource billing 'Microsoft.App/containerApps@2025-01-01' = {
  name: 'faro-billing'
  location: location
  tags: tags
  identity: identityBlock
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      registries: registries
      ingress: { external: false, targetPort: 5090, transport: 'http' }
    }
    template: {
      containers: [
        {
          name: 'billing'
          image: '${registryServer}/faro-billing:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: concat(sharedEnv, [
            { name: 'ConnectionStrings__Billing', value: 'Server=tcp:${sqlFqdn},1433;Database=FaroBilling;Authentication=Active Directory Default;Encrypt=True' }
          ])
          probes: [
            { type: 'Liveness', httpGet: { path: '/health/live', port: 5090 } }
            { type: 'Readiness', httpGet: { path: '/health/ready', port: 5090 } }
          ]
        }
      ]
      // Scales to zero and wakes when billing.commands has messages (KEDA reads the queue with the same identity).
      // Escala a cero y despierta cuando billing.commands tiene mensajes (KEDA lee la cola con la misma identidad).
      scale: {
        minReplicas: 0
        maxReplicas: 2
        rules: [
          {
            name: 'billing-commands'
            custom: {
              type: 'azure-servicebus'
              metadata: { queueName: 'billing.commands', namespace: split(serviceBusFqdn, '.')[0], messageCount: '5' }
              identity: identityId
            }
          }
        ]
      }
    }
  }
}

// faro-ai: internal only (the API is its only caller, with the shared service key). It reads its secrets from Key Vault with the managed identity; the model is called through IAM/Entra, never with a key in the template. One replica at least: the agent keeps run state in PostgreSQL, but a cold start costs seconds of model wiring.
// faro-ai: solo interno (la API es su único cliente, con la clave de servicio). Lee sus secretos de Key Vault con la identidad administrada; una réplica mínima.
resource ai 'Microsoft.App/containerApps@2025-01-01' = {
  name: 'faro-ai'
  location: location
  tags: tags
  identity: identityBlock
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      registries: registries
      ingress: { external: false, targetPort: 5100, transport: 'http' }
      secrets: [
        { name: 'service-key', keyVaultUrl: '${keyVaultUri}secrets/faro-ai-service-key', identity: identityId }
        { name: 'vector-dsn', keyVaultUrl: '${keyVaultUri}secrets/faro-ai-vector-dsn', identity: identityId }
      ]
    }
    template: {
      containers: [
        {
          name: 'ai'
          image: '${registryServer}/faro-ai:${imageTag}'
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'AZURE_CLIENT_ID', value: identityClientId }
            { name: 'FARO_AI_PROVIDER', value: aiProvider }
            { name: 'FARO_AI_SERVICE_KEY', secretRef: 'service-key' }
            { name: 'FARO_AI_VECTOR_DSN', secretRef: 'vector-dsn' }
            { name: 'FARO_AI_API_BASE_URL', value: 'http://faro-api' }
          ]
          probes: [
            { type: 'Liveness', httpGet: { path: '/health/live', port: 5100 } }
            { type: 'Readiness', httpGet: { path: '/health/ready', port: 5100 } }
          ]
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 2 }
    }
  }
}

resource api 'Microsoft.App/containerApps@2025-01-01' = {
  name: 'faro-api'
  location: location
  tags: tags
  identity: identityBlock
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      registries: registries
      ingress: { external: true, targetPort: 5080, transport: 'http' }
    }
    template: {
      containers: [
        {
          name: 'api'
          image: '${registryServer}/faro-api:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: concat(sharedEnv, [
            { name: 'ConnectionStrings__Faro', value: 'Server=tcp:${sqlFqdn},1433;Database=Faro;Authentication=Active Directory Default;Encrypt=True' }
            { name: 'Redis__Enabled', value: 'true' }
            { name: 'Redis__ConnectionString', value: 'faro-redis:6379,abortConnect=false,connectTimeout=700,syncTimeout=700' }
            { name: 'Database__MigrateOnStartup', value: 'false' }
            { name: 'Seed__Enabled', value: 'false' }
            { name: 'Auth__Authority', value: entraAuthority }
            { name: 'Auth__Audience', value: entraAudience }
            { name: 'Cors__AllowedOrigins__0', value: corsOrigin }
            { name: 'BillingService__BaseUrl', value: 'http://${billing.name}/' }
            { name: 'Ai__Enabled', value: 'true' }
            { name: 'Ai__ServiceUrl', value: 'http://${ai.name}' }
          ])
          probes: [
            { type: 'Liveness', httpGet: { path: '/health/live', port: 5080 } }
            { type: 'Readiness', httpGet: { path: '/health/ready', port: 5080 } }
          ]
        }
      ]
      // One replica always: the API runs the outbox publisher, the reply consumer and the pending-booking sweeper (UC-33), which cannot sleep.
      // Una réplica siempre: la API corre el outbox, el consumidor de respuestas y el barredor de reservas pendientes (UC-33), que no pueden dormir.
      scale: {
        minReplicas: 1
        maxReplicas: 3
        rules: [{ name: 'http', http: { metadata: { concurrentRequests: '50' } } }]
      }
    }
  }
}

output apiFqdn string = api.properties.configuration.ingress.fqdn
