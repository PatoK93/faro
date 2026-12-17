# Secrets Manager entries the Billing task needs (the AWS version of Key Vault, step 12). A secret is created only when its value is given; values come from TF_VAR_* and never from a file in the repo.
# Entradas de Secrets Manager que necesita la tarea de Facturación (la versión AWS de Key Vault). Solo se crea el secreto si se da el valor.
variable "name" { type = string }
variable "billing_connection_string" {
  type      = string
  sensitive = true
}
variable "service_key" {
  type      = string
  sensitive = true
}

locals {
  values = {
    ConnectionStrings__Billing = var.billing_connection_string
    ServiceAuth__Key           = var.service_key
  }
}

resource "aws_secretsmanager_secret" "this" {
  #checkov:skip=CKV_AWS_149:encrypted with the AWS-managed key; a customer-managed KMS key costs USD 1 per month (premise 16)
  #checkov:skip=CKV2_AWS_57:rotation needs a Lambda; the lab secrets are throwaway
  for_each                = { for k, v in local.values : k => v if nonsensitive(v != "") }
  name                    = "${var.name}/billing/${lower(replace(each.key, "__", "-"))}"
  recovery_window_in_days = 0 # a lab secret: delete at once on destroy. / secreto de laboratorio: se borra al destruir.
}

resource "aws_secretsmanager_secret_version" "this" {
  for_each      = aws_secretsmanager_secret.this
  secret_id     = each.value.id
  secret_string = local.values[each.key]
}

# Environment variable name to ARN: what the task definition injects with valueFrom. / Nombre de variable a ARN.
output "arns" { value = { for k, s in aws_secretsmanager_secret.this : k => s.arn } }
