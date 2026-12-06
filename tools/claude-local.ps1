# Launch Claude Code against a LOCAL model (Ollama or LM Studio) for this session only.
# Lanza Claude Code contra un modelo LOCAL (Ollama o LM Studio) solo para esta sesion.
#
# Usage / Uso:
#   .\tools\claude-local.ps1                              # Ollama + gemma4:12b
#   .\tools\claude-local.ps1 -Backend lmstudio -Model <identifier shown by `lms ls`>
#
# Env vars are restored on exit, so the next `claude` goes back to the cloud.
# Las variables se restauran al salir, asi el proximo `claude` vuelve a la nube.

param(
    [ValidateSet('ollama', 'lmstudio')]
    [string]$Backend = 'ollama',
    [string]$Model = 'gemma4:12b'
)

$ErrorActionPreference = 'Stop'

if ($Backend -eq 'ollama') {
    $baseUrl = 'http://localhost:11434'
    $probe = "$baseUrl/api/version"
    $token = 'ollama'
}
else {
    $baseUrl = 'http://localhost:1234'
    $probe = "$baseUrl/v1/models"
    $token = 'lmstudio'
}

function Test-Endpoint([string]$Url) {
    try { Invoke-RestMethod -Uri $Url -TimeoutSec 3 | Out-Null; return $true } catch { return $false }
}

if (-not (Test-Endpoint $probe)) {
    if ($Backend -eq 'lmstudio') {
        Write-Host 'Starting LM Studio server... / Iniciando servidor de LM Studio...'
        & "$env:USERPROFILE\.lmstudio\bin\lms.exe" server start | Out-Null
        Start-Sleep -Seconds 3
    }
    if (-not (Test-Endpoint $probe)) {
        throw "No response from $baseUrl. Start $Backend first. / Sin respuesta de $baseUrl. Inicia $Backend primero."
    }
}

$names = 'ANTHROPIC_BASE_URL', 'ANTHROPIC_AUTH_TOKEN', 'ANTHROPIC_API_KEY', 'CLAUDE_CODE_MAX_CONTEXT_TOKENS'
$saved = @{}
foreach ($n in $names) { $saved[$n] = [Environment]::GetEnvironmentVariable($n, 'Process') }

try {
    $env:ANTHROPIC_BASE_URL = $baseUrl
    $env:ANTHROPIC_AUTH_TOKEN = $token
    $env:ANTHROPIC_API_KEY = ''
    # Tell Claude Code the real window of the local model (matches OLLAMA_CONTEXT_LENGTH).
    # Le dice a Claude Code la ventana real del modelo local (igual a OLLAMA_CONTEXT_LENGTH).
    $env:CLAUDE_CODE_MAX_CONTEXT_TOKENS = '32768'
    Write-Host "Claude Code -> $Backend ($Model). Exit to return to the cloud. / Salir para volver a la nube."
    & claude --model $Model
}
finally {
    foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $saved[$n], 'Process') }
}
