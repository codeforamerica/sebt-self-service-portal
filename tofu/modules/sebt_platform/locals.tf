locals {
  name_prefix = "${var.project}-${var.state}-${var.environment}"

  database = {
    host              = module.database.endpoint
    port              = module.database.port
    admin_secret_arn  = module.database.secret_arn
    security_group_id = module.database.security_group_id
  }
}
