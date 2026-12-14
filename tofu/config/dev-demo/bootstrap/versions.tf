terraform {
  required_version = ">= 1.6.0"

  backend "s3" {
    bucket         = "sebt-portal-demo-development-tfstate"
    key            = "dev-demo/bootstrap.tfstate"
    dynamodb_table = "development.tfstate"
    region         = "us-east-1"
  }

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.0"
    }
  }
}
