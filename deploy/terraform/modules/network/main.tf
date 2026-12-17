# Public subnets only and NO NAT Gateway (USD ~0.045/hour each plus data, the cost that drains a free-tier credit first). Tasks get a public IP; the security group has no inbound rule.
# Solo subredes públicas y SIN NAT Gateway (cobra por hora, lo que primero consume el crédito). Las tareas reciben IP pública; el grupo de seguridad no tiene entrada.
variable "name" { type = string }

data "aws_availability_zones" "available" {
  #checkov:skip=CKV_AWS_394:lab: two AZs chosen by index; a new AZ in the list changes nothing we depend on
  state = "available"
}

# Flow logs are not enabled: a lab VPC with no data to audit; they bill per GB ingested (TD-36). / Sin flow logs: VPC de laboratorio; cobran por GB.
#trivy:ignore:AWS-0178
resource "aws_vpc" "this" {
  #checkov:skip=CKV2_AWS_11:flow logs bill per GB and the lab VPC has nothing to audit (TD-36)
  #checkov:skip=CKV2_AWS_12:no resource uses the default security group; lab VPC
  cidr_block           = "10.20.0.0/16"
  enable_dns_support   = true
  enable_dns_hostnames = true
  tags                 = { Name = var.name }
}

resource "aws_internet_gateway" "this" {
  vpc_id = aws_vpc.this.id
  tags   = { Name = var.name }
}

# Accepted on purpose: with no NAT Gateway a task needs a public IP to reach SQS, ECR and CloudWatch (TD-36: VPC endpoints or a NAT in a paid environment). / Aceptado a propósito: sin NAT Gateway la tarea necesita IP pública.
#trivy:ignore:AWS-0164
resource "aws_subnet" "public" {
  #checkov:skip=CKV_AWS_130:no NAT Gateway on purpose (cost, premise 16): tasks need a public IP to reach SQS and ECR (TD-36)
  count                   = 2
  vpc_id                  = aws_vpc.this.id
  cidr_block              = cidrsubnet(aws_vpc.this.cidr_block, 8, count.index)
  availability_zone       = data.aws_availability_zones.available.names[count.index]
  map_public_ip_on_launch = true
  tags                    = { Name = "${var.name}-public-${count.index}" }
}

resource "aws_route_table" "public" {
  vpc_id = aws_vpc.this.id
  route {
    cidr_block = "0.0.0.0/0"
    gateway_id = aws_internet_gateway.this.id
  }
  tags = { Name = "${var.name}-public" }
}

resource "aws_route_table_association" "public" {
  count          = 2
  subnet_id      = aws_subnet.public[count.index].id
  route_table_id = aws_route_table.public.id
}

#trivy:ignore:AWS-0104
resource "aws_security_group" "service" {
  #checkov:skip=CKV2_AWS_5:false positive: it is attached to the ECS service in module compute through a variable
  name        = "${var.name}-service"
  description = "Billing tasks: no inbound, all outbound (SQS, ECR, logs)"
  vpc_id      = aws_vpc.this.id
  egress {
    description = "HTTPS only: SQS, ECR, Secrets Manager and CloudWatch are all HTTPS APIs"
    from_port   = 443
    to_port     = 443
    protocol    = "tcp"
    cidr_blocks = ["0.0.0.0/0"]
  }
}

output "vpc_id" { value = aws_vpc.this.id }
output "subnet_ids" { value = aws_subnet.public[*].id }
output "service_sg_id" { value = aws_security_group.service.id }
