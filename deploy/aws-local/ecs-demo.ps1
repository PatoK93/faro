<#
Billing on ECS Fargate, on Floci (step 16, UC-146): creates the whole stack with Terraform, pushes the real Billing image to the emulated ECR, lets the ECS service run it (the
connection string and the service key come from Secrets Manager), sends a probe message through SQS and checks that the task dead-letters it as "Poison"; then destroys everything.
Needs Docker and deploy/compose/.env (the same file Compose uses). Free and local: no AWS account. Usage / Uso: pwsh deploy/aws-local/ecs-demo.ps1 [-Keep]
FacturaciÃ³n en ECS Fargate, en Floci: crea todo con Terraform, sube la imagen real al ECR emulado, deja que el servicio ECS la corra (cadena de conexiÃ³n y clave desde Secrets Manager),
manda un mensaje de prueba por SQS y comprueba que la tarea lo manda a la cola de muertos como Â«PoisonÂ»; despuÃ©s destruye todo. -Keep deja todo arriba para mirarlo.
#>
param([switch]$Keep)
$ErrorActionPreference = 'Continue' # failures are checked with Assert-Ok and throw; native stderr progress must not abort. / las fallas se verifican con Assert-Ok.
$compose = Join-Path $PSScriptRoot 'compose.yaml'
$envFile = Join-Path $PSScriptRoot '..\compose\.env'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not (Test-Path $envFile)) { throw "Missing deploy/compose/.env (copy .env.example and fill it). / Falta deploy/compose/.env." }

$vars = @{}
Get-Content $envFile | ForEach-Object { if ($_ -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') { $vars[$Matches[1]] = $Matches[2] } }
# Values stay in this process and in the Terraform state (a Docker volume); they are never printed. / Los valores quedan en este proceso y en el estado (un volumen de Docker); nunca se imprimen.
$env:TF_VAR_billing_connection_string = "Server=sql;Database=FaroBilling;User Id=sa;Password=$($vars['SQL_PASSWORD']);TrustServerCertificate=true"
$env:TF_VAR_service_key = $vars['SERVICE_KEY']
# The emulator endpoint and throwaway keys exist only here; on real AWS the task role replaces them. / El endpoint del emulador y las claves descartables existen solo acÃ¡.
$env:TF_VAR_billing_environment = '{"Messaging__SqsServiceUrl":"http://floci:4566","AWS_ACCESS_KEY_ID":"test","AWS_SECRET_ACCESS_KEY":"test","AWS_REGION":"us-east-1"}'

function Invoke-Tf { docker compose -f $compose run --rm -T -e TF_VAR_billing_connection_string -e TF_VAR_service_key -e TF_VAR_billing_environment terraform @args }
function Invoke-Aws { docker run --rm --network faro-aws_default -e AWS_ACCESS_KEY_ID=test -e AWS_SECRET_ACCESS_KEY=test -e AWS_DEFAULT_REGION=us-east-1 amazon/aws-cli --endpoint-url http://floci:4566 @args }
function Assert-Ok($what) { if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)." } }

docker image inspect faro-billing:dev *> $null
if ($LASTEXITCODE -ne 0) { docker build -f (Join-Path $root 'deploy\docker\Billing.Dockerfile') -t faro-billing:dev $root; Assert-Ok 'Billing image build' }

try {
    docker compose --env-file $envFile --profile ecs -f $compose up -d floci sql; Assert-Ok 'compose up'
    # The state lives in a bucket since step 22: create it first. / El estado vive en un bucket desde el paso 22: crearlo antes.
    Start-Sleep -Seconds 3; Invoke-Aws s3api create-bucket --bucket faro-tfstate | Out-Null; Assert-Ok 'create state bucket'
    Invoke-Tf init -input=false; Assert-Ok 'terraform init'
    # postgres only because Floci cannot run SQL Server (TD-37); Billing talks to the SQL Server container, not to this RDS. / postgres solo porque Floci no corre SQL Server.
    Invoke-Tf apply -auto-approve -input=false -var db_engine=postgres -var db_engine_version=16; Assert-Ok 'terraform apply'

    $repo = ((Invoke-Tf output -raw billing_repository_url) | Select-Object -Last 1).Trim()
    docker tag faro-billing:dev "${repo}:dev"; Assert-Ok 'docker tag'
    docker push "${repo}:dev"; Assert-Ok 'docker push to the emulated ECR'
    # The service was created before the image existed: ask for a new deployment now that it does. / El servicio se creÃ³ antes que la imagen: pedir un despliegue nuevo.
    Invoke-Aws ecs update-service --cluster faro-dev --service billing --force-new-deployment --query service.status --output text; Assert-Ok 'ecs update-service'

    $running = 0
    for ($i = 0; $i -lt 30 -and $running -lt 1; $i++) {
        Start-Sleep -Seconds 5
        $running = [int](Invoke-Aws ecs describe-services --cluster faro-dev --services billing --query 'services[0].runningCount' --output text)
    }
    if ($running -lt 1) { throw 'The ECS task did not reach RUNNING. / La tarea de ECS no llegÃ³ a RUNNING.' }
    Write-Host "ECS task RUNNING (image from the emulated ECR; secrets from Secrets Manager)."

    $body = '{"messageId":"11111111-1111-4111-8111-111111111111","type":"Probe","version":1,"tenantId":"22222222-2222-4222-8222-222222222222","correlationId":"ecs-demo","payload":"{}","sentAt":"2026-12-16T12:00:00Z"}'
    Invoke-Aws sqs send-message --queue-url http://floci:4566/000000000000/faro-billing-commands --message-body $body.Replace('"', '\"') --query MessageId --output text; Assert-Ok 'sqs send-message'
    $reason = ''
    for ($i = 0; $i -lt 20 -and -not $reason; $i++) {
        Start-Sleep -Seconds 3
        $r = Invoke-Aws sqs receive-message --queue-url http://floci:4566/000000000000/faro-billing-commands-dlq --message-attribute-names All --visibility-timeout 0 --query 'Messages[0].MessageAttributes.Reason.StringValue' --output text
        if ($r -and $r -ne 'None') { $reason = $r }
    }
    if ($reason -ne 'Poison') { throw "Expected the probe in the dead-letter queue with reason Poison, got '$reason'. / Se esperaba el mensaje en la cola de muertos con motivo Poison." }
    Write-Host "OK: the task read the probe from SQS and dead-lettered it ($reason)."
}
finally {
    if (-not $Keep) {
        Invoke-Tf destroy -auto-approve -input=false -var db_engine=postgres -var db_engine_version=16
        docker compose --env-file $envFile --profile ecs -f $compose down -v
        Write-Host 'Destroyed and down. / Destruido y bajado.'
    }
}

