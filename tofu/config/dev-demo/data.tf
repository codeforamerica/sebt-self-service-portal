# Created by bootstrap.
data "aws_ecr_repository" "keycloak" {
  name = "${var.project}-${var.state}-${var.environment}-keycloak"
}

# Created by bootstrap.
data "aws_route53_zone" "main" {
  name = var.domain
}
