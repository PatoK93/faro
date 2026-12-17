# Faro on AWS (step 16). Written for AWS, applied against Floci (a local AWS emulator) because the real account is not used (TD-35).
# Faro en AWS (paso 16). Escrito para AWS, aplicado contra Floci (emulador local) porque la cuenta real no se usa (TD-35).
terraform {
  required_version = ">= 1.14"
  # Remote state with native locking (step 22, UC-179). Empty on purpose: the target comes from -backend-config (deploy/aws-local/backend.local.hcl for the emulator; a real bucket would add encryption and versioning). CI uses init -backend=false.
  # Estado remoto con bloqueo nativo. Vacío a propósito: el destino viene de -backend-config.
  backend "s3" {}
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.0"
    }
  }
}
