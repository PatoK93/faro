// The Angular front as a static site. The Free plan has no API proxy, so the API enables CORS for this host (FE-18).
// El front Angular como sitio estático. El plan Free no tiene proxy hacia la API, por eso la API habilita CORS para este host (FE-18).
param name string
param location string
param tags object

resource site 'Microsoft.Web/staticSites@2023-12-01' = {
  name: name
  location: location
  tags: tags
  sku: { name: 'Free', tier: 'Free' }
  properties: {}
}

output hostname string = site.properties.defaultHostname
