provider "aws" {
  region = "us-east-1"

  default_tags {
    tags = {
      project     = var.project
      program     = "safety-net"
      environment = var.environment
      state       = var.state
      tofu        = "true"
    }
  }
}
