terraform {
  backend "s3" {
    bucket         = "sebt-portal-nc-development-tfstate"
    key            = "dev-nc/backend.tfstate"
    dynamodb_table = "development.tfstate"
    region         = "us-east-1"
  }
}

# Declared once so every module shares one authenticated provider; credentials come from
# DOPPLER_TOKEN or DOPPLER_OIDC_IDENTITY/DOPPLER_OIDC_TOKEN.
provider "doppler" {}

# The network, logging, bastion and RDS instance are owned by dev-nc-shared.
module "platform" {
  source = "../../modules/sebt_platform_lookup"

  project     = var.project
  state       = var.state
  environment = var.environment
}

# North Carolina on Colorado's conventions (Keycloak OIDC, the CO connector on mock data)
# until NC has its own sign-in and data backend.
module "app" {
  source    = "../../modules/sebt_application"
  providers = { doppler = doppler }

  apply_immediately = true
  domain            = var.domain
  hosted_zone_name  = "nc.sebt-portal.codeforamerica.app"
  environment       = var.environment
  image_tag         = var.image_tag
  platform          = module.platform
  project           = var.project
  sender_email      = var.sender_email
  state             = var.state
  passive_waf       = true
  enable_appconfig  = true
  log_as_json       = true

  force_delete           = true
  image_tags_mutable     = true
  enable_execute_command = true
  # One task until the household mock keeps its data in Redis; each task holds its own copy.
  desired_containers = 1

  # NC's own seed emails. Keycloak's fixture users are still sebt.co+, so they pair by phone
  # (all but `minimal`) until those users are renamed.
  seeding_enabled       = "true"
  seeding_email_pattern = "sebt.nc+{0}@codeforamerica.org"
  seeding_scenario_sets = ["core", "card-status"]

  state_secrets_doppler_config = "dev_nc_state_secrets"

  state_secrets = {
    "OIDC_CLIENT_ID"                  = "Keycloak OIDC client ID for authentication."
    "OIDC_CLIENT_SECRET"              = "Keycloak OIDC client secret for authentication."
    "OIDC_STEP_UP_CLIENT_ID"          = "Keycloak OIDC step-up client ID for authentication."
    "OIDC_STEP_UP_CLIENT_SECRET"      = "Keycloak OIDC step-up client secret for authentication."
    "OIDC_COMPLETE_LOGIN_SIGNING_KEY" = "Signing key for completing OIDC login."
  }

  state_api_environment_variables = {
    # Not Development: no development-only behavior, and sessions must use Redis.
    "ASPNETCORE_ENVIRONMENT"                     = "Staging"
    "FeatureManagement__use_mock_household_data" = "true"
    "FeatureManagement__use_mock_cbms_responses" = "true"
    "FeatureManagement__bypass_otp"              = "false"
    # Colorado's behaviour (appsettings.co.example.json); no state overlay file ships in the image.
    "FeatureManagement__defer_ebt_card_data_loading"                                       = "true"
    "FeatureManagement__enable_activate_card"                                              = "true"
    "FeatureManagement__show_application_date"                                             = "false"
    "SelfServiceRules__CardReplacement__DisableDaysBeforeExpiration"                       = "4"
    "SelfServiceRules__CardReplacement__ByIssuanceType__SummerEbt__AllowedCardStatuses__0" = "Active"
    "SelfServiceRules__CardReplacement__ByIssuanceType__SummerEbt__AllowedCardStatuses__1" = "Undeliverable"
    "SelfServiceRules__CardReplacement__ByIssuanceType__SummerEbt__AllowedCardStatuses__2" = "Frozen"
    # NC has no connector of its own; it runs Colorado's on mock data.
    "PluginAssemblyPaths__0"                           = "plugins-co"
    "Socure__Enabled"                                  = "false"
    "Smarty__Enabled"                                  = "false"
    "Oidc__DiscoveryEndpoint"                          = local.keycloak_discovery
    "Oidc__AuthorizationEndpoint"                      = local.keycloak_authorize
    "Oidc__CallbackRedirectUri"                        = local.oidc_callback
    "Oidc__StepUp__DiscoveryEndpoint"                  = local.keycloak_discovery
    "Oidc__StepUp__AuthorizationEndpoint"              = local.keycloak_authorize
    "Oidc__StepUp__CallbackRedirectUri"                = local.oidc_callback
    "StateHouseholdId__PreferredHouseholdIdTypes__0"   = "Phone"
    "IdProofingRequirements__address+write"            = "IAL1plus"
    "IdProofingRequirements__email+view"               = "IAL1plus"
    "IdProofingRequirements__household+view"           = "IAL1plus"
    "IdProofingRequirements__card+write"               = "IAL1plus"
    "IdProofingValidity__ValidityDays"                 = "1826"
    "Oidc__VerificationClaims__LevelClaimName"         = "socureIdVerificationLevel"
    "Oidc__VerificationClaims__DateClaimName"          = "socureIdVerificationDate"
    "Oidc__VerificationClaims__FallbackLevelClaimName" = "myCoIdVerificationLevel"
    "Oidc__VerificationClaims__FallbackDateClaimName"  = "myCoIdVerificationDate"
  }

  state_api_secrets = {
    "Oidc__ClientId"                = "OIDC_CLIENT_ID"
    "Oidc__ClientSecret"            = "OIDC_CLIENT_SECRET"
    "Oidc__StepUp__ClientId"        = "OIDC_STEP_UP_CLIENT_ID"
    "Oidc__StepUp__ClientSecret"    = "OIDC_STEP_UP_CLIENT_SECRET"
    "Oidc__CompleteLoginSigningKey" = "OIDC_COMPLETE_LOGIN_SIGNING_KEY"
  }

  state_web_environment_variables = {
    ENROLLMENT_CHECKER_ORIGIN = "https://dev.nc.sebt-enrollment.codeforamerica.app"
    OIDC_DISCOVERY_ENDPOINT   = local.keycloak_discovery
    OIDC_REDIRECT_URI         = local.oidc_callback
    OIDC_LANGUAGE_PARAM       = "en"
    # Widens the CSP to the Keycloak origin (src/proxy.ts).
    OIDC_ISSUER_ORIGIN = local.keycloak_hostname
  }

  state_web_secrets = {
    OIDC_CLIENT_ID                  = "OIDC_CLIENT_ID"
    OIDC_CLIENT_SECRET              = "OIDC_CLIENT_SECRET"
    OIDC_COMPLETE_LOGIN_SIGNING_KEY = "OIDC_COMPLETE_LOGIN_SIGNING_KEY"
  }
}

# Deploy the enrollment checker as a static site behind CloudFront.
module "enrollment_checker" {
  source = "../../modules/sebt_enrollment_checker"

  project                    = var.project
  state                      = var.state
  environment                = var.environment
  domain                     = "dev.nc.sebt-enrollment.codeforamerica.app"
  hosted_zone_id             = data.aws_route53_zone.enrollment_checker.zone_id
  logging_bucket_domain_name = module.platform.logging_bucket_domain_name
  logging_bucket_name        = module.platform.logging_bucket
  force_delete               = true
}
