# Azure monthly cost estimate / Costo mensual estimado en Azure

Status: current

**EN:** Estimate for `deploy/bicep` (dev environment, region East US 2), step 12 (UC-96). **Nothing is deployed**: this is what it would cost on the pay-as-you-go subscription (no credit left). Prices from the public Azure Retail Prices API on 2026-12-12, list price in USD, no taxes or discounts; free grants are applied where they exist. It is an estimate: check the Azure pricing calculator before deploying, as the roadmap says that free tiers change often.
**ES:** Estimación para `deploy/bicep` (entorno dev, East US 2). **No se desplegó nada**: es lo que costaría en la suscripción de pago por uso (sin crédito). Precios de lista de la API pública de precios de Azure del 2026-12-12, en USD, sin impuestos; con cuotas gratuitas donde existen. Verificar con la calculadora antes de desplegar.

| Resource / Recurso | SKU chosen / SKU elegido | Basis / Base | Monthly / Mensual |
|---|---|---|---|
| Container Apps: API | consumption, 0.25 vCPU, 0.5 GiB, 1 replica always | active 0.000024 USD/vCPU-s, idle 0.000003 USD/vCPU-s, memory 0.000003 USD/GiB-s; 2,592,000 s per month | 5 to 20 |
| Container Apps: Redis | same size, 1 replica always | same | 5 to 20 |
| Container Apps: Billing | scales to zero on the queue | only while processing | about 0 |
| Container Apps free grant | per subscription | 180,000 vCPU-s and 360,000 GiB-s | -2 to -5 |
| Container Registry | Basic | 0.1666 USD per day + 0.10 USD per GB stored | about 5 |
| Azure SQL (2 databases) | serverless, free offer, auto-pause | free vCore-seconds; at the limit the database pauses instead of charging | 0 |
| Service Bus | Basic | 0.05 USD per million operations | under 0.01 |
| Key Vault | Standard | 0.03 USD per 10,000 operations | under 0.01 |
| App Configuration | Free | 1,000 requests per day (flags refresh every 5 minutes) | 0 |
| Static Web Apps | Free | no cost | 0 |
| Log Analytics | pay as you go, daily cap 0.1 GB | 3 GB per month is inside the 5 GB free ingestion | 0 |
| Entra ID, managed identities, RBAC | Free | no cost | 0 |
| **Total / Total** | | idle-leaning to always-active | **about 15 to 39** |

**How to read the range / Cómo leer el rango:** the low end assumes the replicas are idle most of the time (idle vCPU is billed at one eighth of the active rate); the high end bills every second as active. The estimate is dominated by the two always-on Container Apps and the registry.

## What would raise it / Qué lo subiría

- App Configuration Standard (about 1.20 USD per day) if more than 1,000 requests per day are needed: do not, raise `AppConfig:FlagRefreshSeconds` instead.
- Service Bus Standard (fixed monthly fee) for topics: Faro uses queues only.
- Azure SQL without the free offer, a Container Apps dedicated profile (environment management 0.10 USD per hour), Redis managed, private endpoints, Front Door or API Management: all outside this deployment on purpose.

## Create, test, destroy: what one cycle costs / Un ciclo crear, probar, destruir

A test of one hour with everything running costs a few cents (the daily registry fee is the only fixed part: 0.17 USD). Destroying it: `az group delete`, then `az keyvault purge` and `az appconfig purge` (soft delete keeps the names). Verify nothing is left: `az resource list -g <group>` returns an error "group not found" and `az keyvault list-deleted` is empty.

## Budget first / Presupuesto primero

There is no spending limit on this subscription. Before the first deploy create a Cost Management budget with an alert at USD 5 (the alert warns, it does not stop spending), and read the cost every week while anything exists.

## AWS (step 16): nothing was spent / no se gastó nada

**EN:** Everything ran on Floci (free, local); no AWS account exists (TD-35), so there is **no AWS estimate with prices here on purpose**: the figures would be guesses and the Free Tier terms change often. What would cost money on a real account, in order of how fast it drains a credit: a NAT Gateway (billed per hour and per GB: the design has none), RDS (per instance hour while it exists), Fargate tasks (per vCPU and GB hour), Bedrock (per token), CloudWatch log ingestion, SQS (per request, with a monthly free quota). The create-test-destroy rule (premise 16) applies: `terraform destroy` right after, a budget with an alert before creating anything, and check the current Free Tier page.
**ES:** Todo corrió en Floci; no hay cuenta, así que acá no hay estimación con precios a propósito. Qué cobraría en una cuenta real: NAT Gateway, RDS, Fargate, Bedrock, logs de CloudWatch y SQS por pedido. Presupuesto con alerta antes de crear nada y `terraform destroy` al terminar.
