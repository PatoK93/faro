variable "region" {
  description = "AWS region. / Región de AWS."
  type        = string
  default     = "us-east-1"
}

variable "emulator_url" {
  description = "Floci endpoint (e.g. http://floci:4566). Empty = real AWS with the standard credential chain. / Endpoint de Floci. Vacío = AWS real con la cadena estándar de credenciales."
  type        = string
  default     = ""
}

variable "name_prefix" {
  description = "Prefix of every resource name; must match Messaging:SqsQueuePrefix (without the trailing hyphen). / Prefijo de los nombres; debe coincidir con Messaging:SqsQueuePrefix."
  type        = string
  default     = "faro"
}

variable "max_receive_count" {
  description = "Deliveries before SQS itself moves a message to the dead-letter queue (safety net: the transport already does it at Messaging:MaxDeliveryCount). / Entregas antes de que SQS mande el mensaje a la cola de mensajes muertos (red de seguridad)."
  type        = number
  default     = 10
}

variable "enable_network" {
  description = "VPC with public subnets only: no NAT Gateway (it bills by the hour). / VPC solo con subredes públicas: sin NAT Gateway (cobra por hora)."
  type        = bool
  default     = true
}

variable "enable_compute" {
  description = "ECR + ECS Fargate service for Billing. Needs enable_network. / ECR + servicio ECS Fargate de Facturación."
  type        = bool
  default     = true
}

variable "enable_database" {
  description = "RDS instance for Billing. Needs enable_network. / Instancia RDS para Facturación."
  type        = bool
  default     = true
}

variable "billing_image_tag" {
  description = "Tag of the Billing image in the ECR repository. / Tag de la imagen de Facturación en ECR."
  type        = string
  default     = "dev"
}

variable "db_engine" {
  description = "RDS engine. Billing uses SQL Server (sqlserver-ex on AWS); Floci runs PostgreSQL, MySQL and MariaDB only, so the local run uses postgres to exercise the module. / Motor de RDS."
  type        = string
  default     = "sqlserver-ex"
}

variable "db_engine_version" {
  type    = string
  default = null
}

variable "db_instance_class" {
  type    = string
  default = "db.t3.micro"
}

variable "billing_connection_string" {
  description = "Billing database connection string, kept in Secrets Manager and injected as ConnectionStrings__Billing. Pass it with TF_VAR_billing_connection_string, never in a file. Empty = no secret. (It lands in the Terraform state: use an encrypted remote state on real AWS.) / Cadena de conexión de Facturación, guardada en Secrets Manager."
  type        = string
  default     = ""
  sensitive   = true
}

variable "service_key" {
  description = "Service key Billing checks on every call (ServiceAuth__Key), from Secrets Manager. TF_VAR_service_key. / Clave de servicio de Facturación."
  type        = string
  default     = ""
  sensitive   = true
}

variable "billing_environment" {
  description = "Extra plain environment variables for the Billing task; the local run uses it for the emulator endpoint and throwaway keys. Empty on real AWS (task role). / Variables extra; la corrida local las usa para el emulador."
  type        = map(string)
  default     = {}
}
