locals {
  emulated = var.emulator_url != ""
}

# With an emulator URL every call goes to Floci with throwaway credentials; without it, real AWS and the standard chain (never keys in code).
# Con la URL del emulador todo va a Floci con credenciales descartables; sin ella, AWS real y la cadena estándar (nunca claves en el código).
provider "aws" {
  region                      = var.region
  access_key                  = local.emulated ? "test" : null
  secret_key                  = local.emulated ? "test" : null
  skip_credentials_validation = local.emulated
  skip_metadata_api_check     = local.emulated
  skip_requesting_account_id  = local.emulated
  s3_use_path_style           = local.emulated

  endpoints {
    sqs            = local.emulated ? var.emulator_url : null
    iam            = local.emulated ? var.emulator_url : null
    sts            = local.emulated ? var.emulator_url : null
    secretsmanager = local.emulated ? var.emulator_url : null
    ecs            = local.emulated ? var.emulator_url : null
    ecr            = local.emulated ? var.emulator_url : null
    cloudwatchlogs = local.emulated ? var.emulator_url : null
    rds            = local.emulated ? var.emulator_url : null
    ec2            = local.emulated ? var.emulator_url : null
  }

  default_tags {
    tags = {
      Project = "faro"
      Step    = "16"
    }
  }
}
