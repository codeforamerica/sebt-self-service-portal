# Look up the Keycloak ECR repository created by dev-nc's bootstrap.
data "aws_ecr_repository" "keycloak" {
  name = "${var.project}-${var.state}-${var.environment}-keycloak"
}

# Created by dev-nc's bootstrap.
data "aws_route53_zone" "main" {
  name = "nc.sebt-portal.codeforamerica.app"
}
