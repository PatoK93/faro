<# Renders the Helm chart for an environment and checks it against deploy/policy/*.rego with conftest (container, nothing to install). Exit 1 if a policy is violated. / Renderiza el chart y lo verifica contra las políticas con conftest. #>
param([string]$Env = 'gitops', [string]$Conftest = 'openpolicyagent/conftest:v0.68.0')
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$manifest = Join-Path ([IO.Path]::GetTempPath()) 'faro-render.yaml'
helm template faro "$root/deploy/helm/faro" -n faro -f "$root/deploy/helm/faro/env/$Env.yaml" --set ai.enabled=true --set secrets.existingSecret=faro-env-secrets | Out-File -Encoding utf8 $manifest
if ($LASTEXITCODE -ne 0) { throw 'helm template failed' }
docker run --rm -v "${root}/deploy/policy:/policy:ro" -v "${manifest}:/m.yaml:ro" $Conftest test --policy /policy --all-namespaces /m.yaml
exit $LASTEXITCODE
