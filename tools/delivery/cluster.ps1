<#
Creates or deletes the local delivery cluster (UC-102). Free, in Docker. -Down removes everything (premise 16: create, test, destroy).
Crea o borra el clúster local de entrega. Gratis, en Docker. -Down borra todo (premisa 16).
Usage / Uso: tools/delivery/cluster.ps1 [-Down]
#>
param([switch]$Down)
. "$PSScriptRoot/common.ps1"
if ($Down) { Invoke-Native kind @('delete', 'cluster', '--name', $ClusterName); return }
$existing = kind get clusters
if ($existing -contains $ClusterName) { "Cluster $ClusterName already exists / ya existe"; return }
Invoke-Native kind @('create', 'cluster', '--config', (Join-Path $Root 'deploy/kind/kind-delivery.yaml'))
