variable "domain" {
  type        = string
  description = "Domain name for the demo site."
  default     = "demo.sebt-portal.codeforamerica.app"
}

variable "environment" {
  type        = string
  description = "Environment for the deployment."
  default     = "development"
}

variable "image_tag" {
  type        = string
  description = "Image tag to deploy for API and web."
  default     = "latest"
}

variable "keycloak_image_tag" {
  type        = string
  description = "Image tag for the Keycloak service."
  default     = "latest"
}

variable "private_subnets" {
  type        = list(string)
  description = "List of private subnet CIDR blocks."
}

variable "project" {
  type        = string
  description = "Project name used for resource naming."
  default     = "sebt-portal"
}

variable "public_subnets" {
  type        = list(string)
  description = "List of public subnet CIDR blocks."
}

variable "sender_email" {
  type        = string
  description = "Sender address for the SES identity. The demo signs in through Keycloak and sends no OTP email."
  default     = "noreply@demo.sebt-portal.codeforamerica.app"
}

variable "state" {
  type        = string
  description = "State code the demo deploys as."
  default     = "demo"
}

variable "vpc_cidr" {
  type        = string
  description = "IPv4 CIDR block for the VPC."
}
