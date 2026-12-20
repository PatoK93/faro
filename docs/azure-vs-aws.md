# Azure vs AWS: equivalences and what Faro does / equivalencias y qué hace Faro

Status: current

**EN:** Step 16. Same concepts, different names. "In Faro" says what exists in this repository; everything AWS ran on the Floci emulator (ADR-019, TD-35).
**ES:** Paso 16. Mismos conceptos, otros nombres. «En Faro» dice qué existe en este repositorio; todo lo de AWS corrió en el emulador Floci.

| Concept / Concepto | Azure | AWS | In Faro / En Faro |
|---|---|---|---|
| Identity of people / Identidad de personas | Entra ID | IAM Identity Center (SSO) | Keycloak locally (step 10); not on AWS / no en AWS |
| Identity of workloads / Identidad de cargas | Managed identity | IAM role of the task (task role) | `modules/identity`: execution role and task role, least privilege per queue direction |
| Permissions / Permisos | RBAC role assignments | IAM policies (JSON) | `aws_iam_policy_document` per direction; Floci does not enforce them (TD-35) |
| Containers without servers | Container Apps | ECS on Fargate | `modules/compute`: cluster, task definition, service; same Billing image as Compose and kind |
| Image registry / Registro | Container Registry (ACR) | ECR | `aws_ecr_repository`, immutable tags, scan on push |
| Queues / Colas | Service Bus queues | SQS (queue + DLQ) | `SqsTransport`; dead-letter is a second queue, written by the transport |
| Topics / Temas | Service Bus topics | SNS (+ SQS subscribers) | Not used: Faro uses queues (concept only) |
| Functions / Funciones | Functions | Lambda | Not used (concept only) |
| Relational database | Azure SQL | RDS (`sqlserver-ex`, PostgreSQL...) | `modules/database`; the local run used PostgreSQL (Floci has no SQL Server) |
| Secrets / Secretos | Key Vault | Secrets Manager | RDS master password lives there (`manage_master_user_password`) |
| Logs and metrics | Azure Monitor, Application Insights | CloudWatch Logs and Metrics | Log group for Billing; OpenTelemetry locally (step 14) |
| Network / Red | VNet, NSG | VPC, subnets, security groups | `modules/network`: public subnets only, no NAT Gateway |
| Kubernetes | AKS | EKS | Not used: kind locally (step 11); concept only |
| Infrastructure as code | Bicep | Terraform (also works on Azure) | Bicep written and never deployed (step 12); Terraform applied on Floci |
| Models / Modelos | Azure OpenAI | Bedrock | `BedrockChat` (Converse API, IAM, no key); never called for real |
| Budget alerts / Alertas de gasto | Cost Management budgets | AWS Budgets | Not created (no account); hourly token budget in faro-ai |

**EN:** Where the services differ in a way that matters: SQS has no sub-queue or peek (dead-letter is another queue and a read is "receive, look, give back"); SQS visibility timeout replaces the Service Bus message lock (a message not deleted comes back when it ends, 30 s here); queue names allow no dots; there is no "managed identity with no secret at all" for the Floci client, only for real AWS.
**ES:** Donde difieren de verdad: SQS no tiene subcola ni peek; el tiempo de visibilidad reemplaza al bloqueo de Service Bus; los nombres no admiten puntos.

**Gaps step 16 (2026-12-20):** Lambda, API Gateway, SNS, CloudWatch alarm and Cognito, which Faro does not use, are built as Terraform and run on Floci in `dotnet-labs/step-16-aws-floci` (create, test, destroy). EKS stays a document: kind + Helm cover the concepts and the real control plane bills even idle (premise 17). / Lambda, API Gateway, SNS, alarma y Cognito están en el lab `step-16-aws-floci`; EKS solo documentado.
