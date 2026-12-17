<#
Remote state and drift detection on Floci (step 22, UC-179): creates the state bucket, applies the messaging and identity parts (no network, compute or database: fast and light), checks that the state is
an object in the bucket with its lock file, changes a queue BY HAND (the drift), proves `terraform plan -detailed-exitcode` sees it (exit 2), lets Terraform put it back and proves the plan is clean (exit 0).
Then it destroys everything and brings Floci down (premises 16 and 19). Free and local. Usage / Uso: pwsh deploy/aws-local/state-drift.ps1 [-Keep]
Estado remoto y detección de drift en Floci: crea el bucket del estado, aplica la mensajería y la identidad, cambia una cola A MANO, comprueba que el plan lo ve (código 2), lo corrige y comprueba que el plan queda limpio (código 0); después destruye todo.
#>
param([switch]$Keep)
$ErrorActionPreference = 'Continue'
$compose = Join-Path $PSScriptRoot 'compose.yaml'
function Invoke-Tf { docker compose -f $compose run --rm -T terraform @args }
function Invoke-Aws { docker run --rm --network faro-aws_default -e AWS_ACCESS_KEY_ID=test -e AWS_SECRET_ACCESS_KEY=test -e AWS_DEFAULT_REGION=us-east-1 amazon/aws-cli --endpoint-url http://floci:4566 @args }
function Assert-Ok($what) { if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)." } }
$scope = '-var', 'enable_network=false', '-var', 'enable_compute=false', '-var', 'enable_database=false'
try {
    docker compose -f $compose up -d floci; Assert-Ok 'compose up'
    Start-Sleep -Seconds 3
    Invoke-Aws s3api create-bucket --bucket faro-tfstate | Out-Null; Assert-Ok 'create bucket'
    Invoke-Aws s3api put-bucket-versioning --bucket faro-tfstate --versioning-configuration Status=Enabled; Assert-Ok 'versioning'
    Invoke-Tf init -input=false -reconfigure; Assert-Ok 'terraform init (remote backend)'
    Invoke-Tf apply -auto-approve -input=false @scope; Assert-Ok 'terraform apply'
    'State in the bucket / Estado en el bucket:'; Invoke-Aws s3 ls s3://faro-tfstate/faro/ ; Assert-Ok 'list state'

    $q = (Invoke-Aws sqs get-queue-url --queue-name faro-billing-commands --query QueueUrl --output text | Select-Object -Last 1).Trim()
    'DRIFT: changing the visibility timeout by hand (30 -> 120) / cambio manual'
    Invoke-Aws sqs set-queue-attributes --queue-url $q --attributes VisibilityTimeout=120; Assert-Ok 'manual change'
    Invoke-Tf plan -input=false -detailed-exitcode @scope | Select-Object -Last 12
    if ($LASTEXITCODE -ne 2) { throw "Expected exit 2 (drift detected), got $LASTEXITCODE." }
    'Drift detected (exit 2) / Drift detectado.'
    Invoke-Tf apply -auto-approve -input=false @scope | Select-Object -Last 3; Assert-Ok 'terraform apply (fix drift)'
    Invoke-Tf plan -input=false -detailed-exitcode @scope | Select-Object -Last 3
    if ($LASTEXITCODE -ne 0) { throw "Expected exit 0 (clean plan), got $LASTEXITCODE." }
    'Plan clean (exit 0) / Plan limpio.'
}
finally {
    if (-not $Keep) {
        Invoke-Tf destroy -auto-approve -input=false @scope | Select-Object -Last 2
        docker compose -f $compose down -v
        'Destroyed and Floci down / Destruido y Floci abajo.'
    }
}
