# Faro on AWS: Terraform / Faro en AWS: Terraform

Status: current

**EN:** Step 16 (ADR-019). Written for AWS, applied against Floci (a local emulator, no account, free). Nothing here touches a real AWS account (TD-35). Terraform runs from its official image: nothing to install.
**ES:** Paso 16. Escrito para AWS, aplicado contra Floci. Nada toca una cuenta real. Terraform corre desde su imagen oficial.

```powershell
docker compose -f deploy/aws-local/compose.yaml up -d floci
docker run --rm --network faro-aws_default -e AWS_ACCESS_KEY_ID=test -e AWS_SECRET_ACCESS_KEY=test -e AWS_DEFAULT_REGION=us-east-1 amazon/aws-cli --endpoint-url http://floci:4566 s3api create-bucket --bucket faro-tfstate
docker compose -f deploy/aws-local/compose.yaml run --rm terraform init
docker compose -f deploy/aws-local/compose.yaml run --rm terraform apply -auto-approve -var db_engine=postgres -var db_engine_version=16
docker compose -f deploy/aws-local/compose.yaml run --rm terraform destroy -auto-approve -var db_engine=postgres -var db_engine_version=16
docker compose -f deploy/aws-local/compose.yaml down -v
```

**EN:** `terraform.tfvars` is not needed: with `TF_VAR_emulator_url` set (the compose file does) every service points at Floci. Without it the provider uses real AWS and the standard credential chain, never keys in code. `-var db_engine=postgres` is only because Floci cannot run SQL Server (the default is `sqlserver-ex`, what Billing uses). Switches: `enable_network`, `enable_compute`, `enable_database`. State lives in a bucket since step 22 (S3 on Floci, `deploy/aws-local/backend.local.hcl`, native lock file): create the bucket first (line above), or run `pwsh deploy/aws-local/state-drift.ps1`, which also proves drift detection. `deploy/compose/compose.aws.yaml` overrides the backend with a local one on a copy (throwaway stack).
**ES:** Con `TF_VAR_emulator_url` todo apunta a Floci; sin ella, AWS real con la cadena estándar de credenciales. `db_engine=postgres` solo porque Floci no corre SQL Server. Desde el paso 22 el estado vive en un bucket (S3 en Floci, con archivo de bloqueo): crear el bucket antes, o correr `state-drift.ps1`, que además prueba la detección de drift.

**EN:** Billing as a real ECS task: `pwsh deploy/aws-local/ecs-demo.ps1` creates everything (queues, roles, secrets, VPC, RDS, ECR, ECS), pushes the Billing image to the emulated ECR, waits for the task to run with its connection string and service key read from Secrets Manager, sends a probe through SQS, checks it lands in the dead-letter queue as `Poison`, and destroys everything (`-Keep` leaves it up). Secrets come from `TF_VAR_billing_connection_string` and `TF_VAR_service_key` (the script reads `deploy/compose/.env`), never from a file in the repo; they do land in the Terraform state, so on real AWS the state would need to be remote and encrypted. **ES:** Facturación como tarea ECS real: el script crea todo, sube la imagen al ECR emulado, espera que la tarea corra con secretos de Secrets Manager, manda un mensaje de prueba por SQS, comprueba que va a la cola de muertos como `Poison` y destruye todo.

**EN:** To run it on a real account (not done, TD-35): set a budget first, sign in with `aws sso login`, leave `emulator_url` empty, push the Billing image to the ECR repository, and `destroy` right after the test. Check the Free Tier page first: its terms change.
**ES:** En cuenta real (no hecho): presupuesto primero, `aws sso login`, `emulator_url` vacío, subir la imagen a ECR y `destroy` al terminar.

**EN (step 22):** Checkov runs in CI over this folder (`bridgecrew/checkov:3.4.15`, any failed check stops the merge); each skip sits next to its resource as `#checkov:skip=ID:reason` and lists what a paid environment would turn on (TD-55). **ES:** Checkov corre en CI; cada salto lleva su motivo junto al recurso.
