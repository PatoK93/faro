<#
Creates or deletes the local delivery cluster (UC-102). Free, in Docker. -Down removes everything (premise 16: create, test, destroy).
Crea o borra el clúster local de entrega. Gratis, en Docker. -Down borra todo (premisa 16).
Usage / Uso: tools/delivery/cluster.ps1 [-Down]
#>
param([switch]$Down)
. "$PSScriptRoot/common.ps1"
if ($Down) { Invoke-Native kind @('delete', 'cluster', '--name', $ClusterName); return }
# `kind get clusters` writes to stderr when there is none, which Windows PowerShell 5.1 turns into an error. / Sin clústeres escribe a stderr y PS 5.1 lo vuelve error.
if (Test-Native docker @('container', 'inspect', "$ClusterName-control-plane")) { "Cluster $ClusterName already exists / ya existe"; return }
Invoke-Native kind @('create', 'cluster', '--config', (Join-Path $Root 'deploy/kind/kind-delivery.yaml'))
