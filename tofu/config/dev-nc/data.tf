# Created by bootstrap.
data "aws_ecr_repository" "keycloak" {
  name = "${var.project}-${var.state}-${var.environment}-keycloak"
}

# Created by bootstrap.
data "aws_route53_zone" "enrollment_checker" {
  name = "nc.sebt-enrollment.codeforamerica.app"
}

# Created by bootstrap.
data "aws_route53_zone" "main" {
  name = "nc.sebt-portal.codeforamerica.app"
}
