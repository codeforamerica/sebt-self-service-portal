# Created by bootstrap.
data "aws_ecr_repository" "keycloak" {
  name = "${var.project}-${var.state}-${var.environment}-keycloak"
}

# Created by bootstrap.
data "aws_route53_zone" "enrollment_checker" {
  name = "co.sebt-enrollment.codeforamerica.app"
}

data "aws_route53_zone" "main" {
  name = "co.sebt-portal.codeforamerica.app"
}
