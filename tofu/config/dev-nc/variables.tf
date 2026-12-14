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
  description = "Sender address for the SES identity. NC signs in through Keycloak and sends no OTP email."
}

variable "state" {
  type        = string
  description = "State abbreviation (e.g. co, dc, nc)."
  default     = "nc"
}

variable "vpc_cidr" {
  type        = string
  description = "IPv4 CIDR block for the VPC."
}
