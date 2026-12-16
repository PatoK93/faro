# Faro on AWS (step 16). Written for AWS, applied against Floci (a local AWS emulator) because the real account is not used (TD-35).
# Faro en AWS (paso 16). Escrito para AWS, aplicado contra Floci (emulador local) porque la cuenta real no se usa (TD-35).
terraform {
  required_version = ">= 1.14"
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.0"
    }
  }
}
