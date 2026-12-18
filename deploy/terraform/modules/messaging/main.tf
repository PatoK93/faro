# One queue + dead-letter queue per Faro queue. SQS names allow no dots: billing.commands becomes <prefix>-billing-commands (see SqsTransport.QueueName).
# Una cola + cola de mensajes muertos por cada cola de Faro. Los nombres de SQS no admiten puntos.
variable "name_prefix" { type = string }
variable "max_receive_count" { type = number }

locals {
  queues = toset(["billing.commands", "bookings.replies", "analytics.events"])
}

resource "aws_sqs_queue" "dead" {
  for_each                  = local.queues
  name                      = "${var.name_prefix}-${replace(each.key, ".", "-")}-dlq"
  message_retention_seconds = 1209600 # 14 days, the maximum: time to look at and replay. / 14 días, el máximo.
  sqs_managed_sse_enabled   = true
}

resource "aws_sqs_queue" "main" {
  for_each                   = local.queues
  name                       = "${var.name_prefix}-${replace(each.key, ".", "-")}"
  visibility_timeout_seconds = 30
  message_retention_seconds  = 3600 # same 1 h as the Service Bus emulator config. / 1 h, igual que el emulador de Service Bus.
  receive_wait_time_seconds  = 2
  sqs_managed_sse_enabled    = true
  redrive_policy = jsonencode({
    deadLetterTargetArn = aws_sqs_queue.dead[each.key].arn
    maxReceiveCount     = var.max_receive_count
  })
}

output "queues" {
  value = { for k in local.queues : k => {
    name = aws_sqs_queue.main[k].name
    url  = aws_sqs_queue.main[k].url
    arn  = aws_sqs_queue.main[k].arn
    dlq  = aws_sqs_queue.dead[k].arn
  } }
}
