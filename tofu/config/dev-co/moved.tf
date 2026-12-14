moved {
  from = module.state_secrets
  to   = module.app.module.state_secrets
}

moved {
  from = module.state_secrets_doppler
  to   = module.app.module.state_secrets_doppler
}

# The platform resources now come from sebt_platform. The API-to-database ingress_sg_0 rule
# moves too, and the plan destroys it: the VPC CIDR rule already admits the API.
moved {
  from = module.logging
  to   = module.platform.module.logging
}

moved {
  from = module.vpc
  to   = module.platform.module.vpc
}

moved {
  from = module.bastion
  to   = module.platform.module.bastion
}

moved {
  from = module.app.module.database.aws_kms_key.database
  to   = module.platform.module.database.aws_kms_key.database
}

moved {
  from = module.app.module.database.aws_kms_alias.database
  to   = module.platform.module.database.aws_kms_alias.database
}

moved {
  from = module.app.module.database.aws_db_subnet_group.main
  to   = module.platform.module.database.aws_db_subnet_group.main
}

moved {
  from = module.app.module.database.aws_security_group.database
  to   = module.platform.module.database.aws_security_group.database
}

moved {
  from = module.app.module.database.aws_security_group_rule.this
  to   = module.platform.module.database.aws_security_group_rule.this
}

moved {
  from = module.app.module.database.aws_cloudwatch_log_group.error
  to   = module.platform.module.database.aws_cloudwatch_log_group.error
}

moved {
  from = module.app.module.database.aws_cloudwatch_log_group.agent
  to   = module.platform.module.database.aws_cloudwatch_log_group.agent
}

moved {
  from = module.app.module.database.aws_db_instance.main
  to   = module.platform.module.database.aws_db_instance.main
}

moved {
  from = module.app.aws_cloudwatch_log_subscription_filter.datadog
  to   = module.platform.module.database.aws_cloudwatch_log_subscription_filter.datadog
}

moved {
  from = module.preview_keycloak[0]
  to   = module.keycloak
}
