# Remote state on Floci (S3 emulator): a bucket plus a lock file next to the state. Throwaway keys, nothing real. / Estado remoto en Floci.
bucket                      = "faro-tfstate"
key                         = "faro/aws-local.tfstate"
region                      = "us-east-1"
access_key                  = "test"
secret_key                  = "test"
use_path_style              = true
use_lockfile                = true
skip_credentials_validation = true
skip_metadata_api_check     = true
skip_requesting_account_id  = true
skip_region_validation      = true
endpoints                   = { s3 = "http://floci:4566" }
