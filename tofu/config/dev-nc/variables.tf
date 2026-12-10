variable "domain" {
  type        = string
  description = "Domain name for the application."
}

variable "environment" {
  type        = string
  description = "Environment for the deployment."
  default     = "development"
}

variable "image_tag" {
  type        = string
  description = "Docker image tag to deploy."
  default     = "latest"
}

variable "keycloak_hostname" {
  type        = string
  description = "Base URL of the Keycloak IdP in dev-nc-shared."
  default     = "https://auth.dev.nc.sebt-portal.codeforamerica.app"
}

variable "project" {
  type        = string
  description = "Project name used for resource naming."
  default     = "sebt-portal"
}

variable "sender_email" {
  type        = string
  description = "Sender address for the SES identity. NC signs in through Keycloak and sends no OTP email."
}

variable "state" {
  type        = string
  description = "State abbreviation (e.g. co, dc, nc)."
  default     = "nc"
}
