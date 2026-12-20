<#
Local Kubernetes for Faro (UC-83): kind cluster + metrics-server + Traefik (Ingress) + the Faro chart with its local dependencies. Free, no cloud account.
Kubernetes local para Faro (UC-83): clúster kind + metrics-server + Traefik (Ingress) + el chart de Faro con sus dependencias locales. Gratis, sin cuenta en la nube.

Needs / Necesita: Docker Desktop, kind, helm, kubectl.  Images must exist: docker compose -f deploy/compose/compose.yaml build
Secrets are random for this run unless you set SQL_PASSWORD, SERVICE_KEY, KC_ADMIN_PASSWORD; they live only in the cluster Secret. / Los secretos son aleatorios en esta corrida salvo que los definas; viven solo en el Secret del clúster.
-AcceptEula = you read the SQL Server and Service Bus emulator EULAs. / -AcceptEula = leíste los EULA de SQL Server y del emulador.
If an antivirus intercepts TLS to localhost (AVG Web Shield did), kubectl and helm fail with x509 errors: see docs/runbook.md. / Si un antivirus intercepta el TLS a localhost, ver docs/runbook.md.
Remove everything / Borrar todo: deploy/kind/down.ps1
#>
param([switch]$AcceptEula, [int]$RateLimit = 100)
$ErrorActionPreference = 'Stop'
if (-not $AcceptEula) { throw 'Pass -AcceptEula after reading the SQL Server and Service Bus emulator EULAs.' }
$root = Split-Path $PSScriptRoot -Parent
function New-Secret { -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ }) }
$sql = if ($env:SQL_PASSWORD) { $env:SQL_PASSWORD } else { 'Aa1!' + (New-Secret) }
$key = if ($env:SERVICE_KEY) { $env:SERVICE_KEY } else { New-Secret }
$kc = if ($env:KC_ADMIN_PASSWORD) { $env:KC_ADMIN_PASSWORD } else { New-Secret }

kind create cluster --config "$PSScriptRoot/kind-config.yaml"
# Load local images into the node (kind cannot see the host's image store). Third-party ones are pulled by the node if this fails. / Cargar las imágenes locales al nodo.
foreach ($i in 'faro-api:dev', 'faro-gateway:dev', 'faro-billing:dev', 'faro-web:dev', 'faro-web-react:dev', 'faro-ai:dev') { kind load docker-image $i --name faro }

kubectl apply -f https://github.com/kubernetes-sigs/metrics-server/releases/latest/download/components.yaml
# kind's kubelet has a self-signed certificate: metrics-server must accept it (local only). / El kubelet de kind tiene certificado autofirmado.
kubectl -n kube-system patch deployment metrics-server --type=json -p '[{"op":"add","path":"/spec/template/spec/containers/0/args/-","value":"--kubelet-insecure-tls"}]'

# Ingress controller: Traefik, because ingress-nginx was retired in March 2026 (ADR-012). / Controlador de Ingress: Traefik, porque ingress-nginx se retiró en marzo de 2026.
helm repo add traefik https://traefik.github.io/charts
helm repo update

helm upgrade --install traefik traefik/traefik -n traefik --create-namespace --set service.spec.type=NodePort --set ports.web.nodePort=30080 --set ports.websecure.expose.default=false --wait

kubectl create namespace faro
kubectl label namespace faro pod-security.kubernetes.io/enforce=baseline --overwrite
kubectl -n faro create configmap keycloak-realm --from-file=realm-faro.json="$root/tools/keycloak/realm-faro.json"
kubectl -n faro create configmap servicebus-config --from-file=Config.json="$root/tools/servicebus/Config.json"
helm upgrade --install faro "$PSScriptRoot/../helm/faro" -n faro --set api.rateLimitPermit=$RateLimit --set secrets.sqlPassword=$sql --set secrets.serviceKey=$key --set secrets.keycloakAdminPassword=$kc --set deps.acceptEula=Y --wait --timeout 8m
'Web http://localhost:4200  Web React http://localhost:4300  API http://localhost:5080  Keycloak http://localhost:8180'
