output "api_endpoint_url" {
  description = "URL of the API service endpoint."
  value       = module.app.api_endpoint_url
}

output "web_endpoint_url" {
  description = "URL of the Web service endpoint."
  value       = module.app.web_endpoint_url
}

output "bastion_instance_id" {
  description = "ID of the SSM bastion EC2 instance."
  value       = module.platform.bastion_instance_id
}

output "keycloak_admin_bypass_secret_name" {
  description = "Secrets Manager name for the ALB /admin* bypass header."
  value       = module.keycloak.admin_bypass_secret_name
}

output "keycloak_hostname" {
  description = "Base URL of the Keycloak IdP the demo signs in through."
  value       = module.keycloak.hostname
}

output "keycloak_repository_url" {
  description = "ECR repository URL for the Keycloak image."
  value       = data.aws_ecr_repository.keycloak.repository_url
}
