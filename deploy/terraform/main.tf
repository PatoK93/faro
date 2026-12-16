locals {
  name = "${var.name_prefix}-${terraform.workspace == "default" ? "dev" : terraform.workspace}"
}

module "messaging" {
  source            = "./modules/messaging"
  name_prefix       = var.name_prefix
  max_receive_count = var.max_receive_count
}

module "network" {
  count  = var.enable_network ? 1 : 0
  source = "./modules/network"
  name   = local.name
}

module "database" {
  count          = var.enable_network && var.enable_database ? 1 : 0
  source         = "./modules/database"
  name           = local.name
  vpc_id         = module.network[0].vpc_id
  subnet_ids     = module.network[0].subnet_ids
  allowed_sg_id  = module.network[0].service_sg_id
  engine         = var.db_engine
  engine_version = var.db_engine_version
  instance_class = var.db_instance_class
}

module "secrets" {
  source                    = "./modules/secrets"
  name                      = local.name
  billing_connection_string = var.billing_connection_string
  service_key               = var.service_key
}

module "identity" {
  source               = "./modules/identity"
  name                 = local.name
  billing_receive_arns = [module.messaging.queues["billing.commands"].arn]
  billing_send_arns    = [module.messaging.queues["bookings.replies"].arn]
  secret_arns          = concat(values(module.secrets.arns), var.enable_network && var.enable_database ? [module.database[0].secret_arn] : [])
}

module "compute" {
  count              = var.enable_network && var.enable_compute ? 1 : 0
  source             = "./modules/compute"
  name               = local.name
  region             = var.region
  image_tag          = var.billing_image_tag
  subnet_ids         = module.network[0].subnet_ids
  security_group_id  = module.network[0].service_sg_id
  execution_role_arn = module.identity.execution_role_arn
  task_role_arn      = module.identity.billing_task_role_arn
  queue_prefix       = "${var.name_prefix}-"
  secret_arns        = module.secrets.arns
  environment        = var.billing_environment
}
