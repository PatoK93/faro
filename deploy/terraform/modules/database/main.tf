# RDS for Billing. The master password is generated and kept by AWS in Secrets Manager (manage_master_user_password): it never appears in code, state or variables.
# RDS de Facturación. La contraseña maestra la genera y guarda AWS en Secrets Manager: nunca aparece en el código, el estado ni las variables.
variable "name" { type = string }
variable "vpc_id" { type = string }
variable "subnet_ids" { type = list(string) }
variable "allowed_sg_id" { type = string }
variable "engine" { type = string }
variable "engine_version" {
  type    = string
  default = null
}
variable "instance_class" { type = string }

resource "aws_db_subnet_group" "this" {
  name       = var.name
  subnet_ids = var.subnet_ids
}

resource "aws_security_group" "db" {
  name        = "${var.name}-db"
  description = "Database: inbound only from the Billing tasks"
  vpc_id      = var.vpc_id
  ingress {
    from_port       = var.engine == "postgres" ? 5432 : 1433
    to_port         = var.engine == "postgres" ? 5432 : 1433
    protocol        = "tcp"
    security_groups = [var.allowed_sg_id]
  }
}

resource "aws_db_instance" "this" {
  identifier                  = "${var.name}-billing"
  engine                      = var.engine
  engine_version              = var.engine_version
  instance_class              = var.instance_class
  allocated_storage           = 20
  username                    = var.engine == "postgres" ? "faro" : "faroadmin"
  manage_master_user_password = true
  db_subnet_group_name        = aws_db_subnet_group.this.name
  vpc_security_group_ids      = [aws_security_group.db.id]
  publicly_accessible         = false
  storage_encrypted           = true
  skip_final_snapshot         = true # a lab database: nothing to keep. / base de laboratorio: nada que conservar.
  deletion_protection         = false
  multi_az                    = false
}

output "address" { value = aws_db_instance.this.address }
output "secret_arn" { value = aws_db_instance.this.master_user_secret[0].secret_arn }
