# Billing on ECS Fargate: the same container that runs in Compose and kind (ADR-019). Logs to CloudWatch; settings by environment; secrets from Secrets Manager.
# Facturación en ECS Fargate: el mismo contenedor que corre en Compose y kind.
variable "name" { type = string }
variable "region" { type = string }
variable "image_tag" { type = string }
variable "subnet_ids" { type = list(string) }
variable "security_group_id" { type = string }
variable "execution_role_arn" { type = string }
variable "task_role_arn" { type = string }
variable "queue_prefix" { type = string }
variable "secret_arns" {
  description = "Environment variable name to Secrets Manager ARN. / Nombre de variable a ARN del secreto."
  type        = map(string)
}
variable "environment" {
  description = "Extra plain environment variables. / Variables de entorno extra."
  type        = map(string)
  default     = {}
}

resource "aws_ecr_repository" "billing" {
  #checkov:skip=CKV_AWS_136:AES-256 default encryption; a KMS key costs money (premise 16)
  name                 = "${var.name}-billing"
  image_tag_mutability = "IMMUTABLE"
  force_delete         = true # a lab repository: destroy removes the images. / repositorio de laboratorio.
  image_scanning_configuration {
    scan_on_push = true
  }
}

resource "aws_cloudwatch_log_group" "billing" {
  #checkov:skip=CKV_AWS_158:no KMS key (cost, premise 16)
  #checkov:skip=CKV_AWS_338:3 days of retention on purpose: lab logs; a real environment keeps 1 year
  name              = "/faro/${var.name}/billing"
  retention_in_days = 3
}

resource "aws_ecs_cluster" "this" {
  #checkov:skip=CKV_AWS_65:container insights bill as custom metrics (premise 16)
  name = var.name
}

resource "aws_ecs_task_definition" "billing" {
  family                   = "${var.name}-billing"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 512
  execution_role_arn       = var.execution_role_arn
  task_role_arn            = var.task_role_arn

  container_definitions = jsonencode([{
    name         = "billing"
    image        = "${aws_ecr_repository.billing.repository_url}:${var.image_tag}"
    essential    = true
    portMappings = [{ containerPort = 5090, protocol = "tcp" }]
    environment = [for k, v in merge({
      Messaging__Transport      = "Sqs"
      Messaging__SqsRegion      = var.region
      Messaging__SqsQueuePrefix = var.queue_prefix
    }, var.environment) : { name = k, value = v }]
    secrets = [for k, arn in var.secret_arns : { name = k, valueFrom = arn }]
    logConfiguration = {
      logDriver = "awslogs"
      options = {
        "awslogs-group"         = aws_cloudwatch_log_group.billing.name
        "awslogs-region"        = var.region
        "awslogs-stream-prefix" = "billing"
      }
    }
  }])
}

resource "aws_ecs_service" "billing" {
  #checkov:skip=CKV_AWS_333:public IP because there is no NAT Gateway (TD-36)
  name            = "billing"
  cluster         = aws_ecs_cluster.this.id
  task_definition = aws_ecs_task_definition.billing.arn
  desired_count   = 1
  launch_type     = "FARGATE"
  network_configuration {
    subnets          = var.subnet_ids
    security_groups  = [var.security_group_id]
    assign_public_ip = true # public subnet and no NAT: the way out to SQS and ECR. / subnet pública sin NAT: la salida hacia SQS y ECR.
  }
}

output "repository_url" { value = aws_ecr_repository.billing.repository_url }
output "service_name" { value = aws_ecs_service.billing.name }
