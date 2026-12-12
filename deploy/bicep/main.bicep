// Faro on Azure (step 12, UC-90): everything in one resource group, deployed with one command. Names are derived, secrets do not exist (managed identities, RBAC).
// Faro en Azure (paso 12, UC-90): todo en un grupo de recursos, con un solo comando. Los nombres se derivan y no hay secretos (identidades administradas y RBAC).
//
//   az group create -n rg-faro-dev -l eastus2
//   az deployment group what-if -g rg-faro-dev -f main.bicep -p params/dev.bicepparam      (free, creates nothing)
//   az deployment group create  -g rg-faro-dev -f main.bicep -p params/dev.bicepparam      (creates resources: costs money, see docs/costs.md)
//   az group delete -n rg-faro-dev --yes ; az keyvault purge ...                            (destroy; see deploy/bicep/README.md)
targetScope = 'resourceGroup'

@description('Short name used in every resource name.')
@minLength(2)
@maxLength(8)
param prefix string = 'faro'

@description('Environment label: dev, test or prod.')
@allowed(['dev', 'test', 'prod'])
param environmentName string = 'dev'

param location string = resourceGroup().location

@description('Static Web Apps is only available in a few regions.')
@allowed(['westus2', 'centralus', 'eastus2', 'westeurope', 'eastasia'])
param staticSiteLocation string = 'eastus2'

@description('Tag of the images in the registry.')
param imageTag string = 'latest'

@description('First deploy: false creates everything except the apps (their images do not exist yet); push the images, then deploy again with true.')
param deployApps bool = true

@description('Display name of the Entra user or group that administers the SQL server.')
param sqlAdminLogin string

@description('Object id of that Entra user or group.')
param sqlAdminObjectId string

@description('Entra ID issuer the API trusts, e.g. https://login.microsoftonline.com/<tenant-id>/v2.0')
param entraAuthority string

@description('Audience of the access tokens, e.g. api://<api-client-id>')
param entraAudience string

param tags object = {
  app: 'faro'
  env: environmentName
  step: '12'
}

var suffix = uniqueString(resourceGroup().id)
var baseName = '${prefix}-${environmentName}'
var compactName = toLower('${prefix}${environmentName}${suffix}')

module identity 'modules/identity.bicep' = {
  name: 'identity'
  params: { name: 'id-${baseName}', location: location, tags: tags }
}

module monitoring 'modules/monitoring.bicep' = {
  name: 'monitoring'
  params: { name: 'log-${baseName}', location: location, tags: tags }
}

module registry 'modules/registry.bicep' = {
  name: 'registry'
  params: { name: take('acr${compactName}', 50), location: location, tags: tags, principalId: identity.outputs.principalId, roleSeed: 'id-${baseName}' }
}

module sql 'modules/sql.bicep' = {
  name: 'sql'
  params: {
    name: 'sql-${baseName}-${take(suffix, 6)}'
    location: location
    tags: tags
    entraAdminLogin: sqlAdminLogin
    entraAdminObjectId: sqlAdminObjectId
  }
}

module serviceBus 'modules/servicebus.bicep' = {
  name: 'servicebus'
  params: { name: 'sb-${baseName}-${take(suffix, 6)}', location: location, tags: tags, principalId: identity.outputs.principalId, roleSeed: 'id-${baseName}' }
}

module keyVault 'modules/keyvault.bicep' = {
  name: 'keyvault'
  params: { name: take('kv-${prefix}-${environmentName}-${take(suffix, 6)}', 24), location: location, tags: tags, principalId: identity.outputs.principalId, roleSeed: 'id-${baseName}' }
}

module appConfig 'modules/appconfig.bicep' = {
  name: 'appconfig'
  params: { name: 'appcs-${baseName}-${take(suffix, 6)}', location: location, tags: tags, principalId: identity.outputs.principalId, roleSeed: 'id-${baseName}' }
}

module staticSite 'modules/staticwebapp.bicep' = {
  name: 'staticsite'
  params: { name: 'stapp-${baseName}-${take(suffix, 6)}', location: staticSiteLocation, tags: tags }
}

module containerApps 'modules/containerapps.bicep' = if (deployApps) {
  name: 'containerapps'
  params: {
    location: location
    tags: tags
    environmentName: 'cae-${baseName}'
    workspaceName: 'log-${baseName}'
    identityId: identity.outputs.id
    identityClientId: identity.outputs.clientId
    registryServer: registry.outputs.loginServer
    imageTag: imageTag
    sqlFqdn: sql.outputs.fqdn
    serviceBusFqdn: serviceBus.outputs.fqdn
    keyVaultUri: keyVault.outputs.uri
    appConfigEndpoint: appConfig.outputs.endpoint
    corsOrigin: 'https://${staticSite.outputs.hostname}'
    entraAuthority: entraAuthority
    entraAudience: entraAudience
  }
  dependsOn: [monitoring]
}

output registryLoginServer string = registry.outputs.loginServer
output staticSiteHostname string = staticSite.outputs.hostname
output sqlServerFqdn string = sql.outputs.fqdn
output apiFqdn string = deployApps ? containerApps!.outputs.apiFqdn : ''
