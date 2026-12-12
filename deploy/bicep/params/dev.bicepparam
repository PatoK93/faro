using '../main.bicep'

// Placeholders only: real values come from the command line or a local file that is not committed (no secrets exist in this deployment).
// Solo marcadores: los valores reales salen de la línea de comandos o de un archivo local sin subir (en este despliegue no hay secretos).
param environmentName = 'dev'
param sqlAdminLogin = '<entra-user-or-group-name>'
param sqlAdminObjectId = '00000000-0000-0000-0000-000000000000'
param entraAuthority = 'https://login.microsoftonline.com/<tenant-id>/v2.0'
param entraAudience = 'api://<api-client-id>'
