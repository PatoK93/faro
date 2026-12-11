<#
.SYNOPSIS
  Lists or replays dead-lettered messages of a Faro service. / Lista o reprocesa los mensajes muertos de un servicio de Faro.
.EXAMPLE
  ./tools/dead-letters.ps1 -Service billing -Queue billing.commands            # list / listar
  ./tools/dead-letters.ps1 -Service billing -Queue billing.commands -Replay    # replay / reprocesar
  ./tools/dead-letters.ps1 -Service api -Queue bookings.replies -Replay
.NOTES
  The service must run with Messaging:AdminEndpoints=true (on in Development). Fix the cause first: a replayed message that fails again returns to the dead-letter queue after five more deliveries.
  El servicio debe correr con Messaging:AdminEndpoints=true (activo en Development). Arreglar primero la causa: un mensaje reprocesado que vuelve a fallar regresa a la cola de muertos tras cinco entregas más.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('billing', 'api')][string]$Service,
    [Parameter(Mandatory)][ValidateSet('billing.commands', 'bookings.replies')][string]$Queue,
    [switch]$Replay,
    [string]$BillingUrl = 'http://localhost:5090',
    [string]$ApiUrl = 'http://localhost:5080'
)

$ErrorActionPreference = 'Stop'
$base = if ($Service -eq 'billing') { $BillingUrl } else { $ApiUrl }
$url = "$base/admin/dead-letters/$Queue"

if ($Replay) {
    $result = Invoke-RestMethod -Method Post -Uri "$url/replay"
    Write-Host "Replayed / Reprocesados: $($result.replayed)"
}
else {
    $dead = @(Invoke-RestMethod -Uri $url)
    if ($dead.Count -eq 0) { Write-Host 'No dead-lettered messages. / Sin mensajes muertos.'; return }
    $dead | ForEach-Object {
        [pscustomobject]@{
            MessageId = $_.envelope.messageId
            Type      = $_.envelope.type
            Version   = $_.envelope.version
            Reason    = $_.reason
            Deliveries = $_.deliveryCount
            Detail    = $_.description
        }
    } | Format-Table -AutoSize
}
