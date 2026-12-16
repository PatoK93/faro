# Least privilege per direction (IAM instead of keys, the AWS version of managed identity UC-91): Billing only receives billing.commands and only sends bookings.replies.
# Mínimo privilegio por dirección (IAM en lugar de claves): Facturación solo recibe billing.commands y solo envía bookings.replies.
variable "name" { type = string }
variable "billing_receive_arns" { type = list(string) }
variable "billing_send_arns" { type = list(string) }
variable "secret_arns" { type = list(string) }

data "aws_iam_policy_document" "ecs_tasks_assume" {
  statement {
    actions = ["sts:AssumeRole"]
    principals {
      type        = "Service"
      identifiers = ["ecs-tasks.amazonaws.com"]
    }
  }
}

# Execution role: what ECS itself needs to start the task (pull the image, write logs, read the secret). / Rol de ejecución: lo que ECS necesita para arrancar la tarea.
resource "aws_iam_role" "execution" {
  name               = "${var.name}-ecs-execution"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_assume.json
}

resource "aws_iam_role_policy_attachment" "execution" {
  role       = aws_iam_role.execution.name
  policy_arn = "arn:aws:iam::aws:policy/service-role/AmazonECSTaskExecutionRolePolicy"
}

data "aws_iam_policy_document" "read_secrets" {
  count = length(var.secret_arns) > 0 ? 1 : 0
  statement {
    actions   = ["secretsmanager:GetSecretValue"]
    resources = var.secret_arns
  }
}

resource "aws_iam_role_policy" "execution_secrets" {
  count  = length(var.secret_arns) > 0 ? 1 : 0
  name   = "read-secrets"
  role   = aws_iam_role.execution.id
  policy = data.aws_iam_policy_document.read_secrets[0].json
}

# Task role: what the Billing code itself may do. / Rol de la tarea: lo que el código de Facturación puede hacer.
resource "aws_iam_role" "billing_task" {
  name               = "${var.name}-billing-task"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_assume.json
}

data "aws_iam_policy_document" "billing_queues" {
  statement {
    sid       = "ReceiveCommands"
    actions   = ["sqs:ReceiveMessage", "sqs:DeleteMessage", "sqs:ChangeMessageVisibility", "sqs:GetQueueUrl", "sqs:GetQueueAttributes"]
    resources = var.billing_receive_arns
  }
  statement {
    sid       = "SendReplies"
    actions   = ["sqs:SendMessage", "sqs:GetQueueUrl"]
    resources = var.billing_send_arns
  }
}

resource "aws_iam_role_policy" "billing_queues" {
  name   = "queues"
  role   = aws_iam_role.billing_task.id
  policy = data.aws_iam_policy_document.billing_queues.json
}

output "execution_role_arn" { value = aws_iam_role.execution.arn }
output "billing_task_role_arn" { value = aws_iam_role.billing_task.arn }
