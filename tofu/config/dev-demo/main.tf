terraform {
  backend "s3" {
    bucket         = "sebt-portal-demo-development-tfstate"
    key            = "dev-demo/backend.tfstate"
    dynamodb_table = "development.tfstate"
    region         = "us-east-1"
  }
}

# Values (doppler_token, or oidc_identity + oidc_token) are read from the
# environment (DOPPLER_TOKEN or DOPPLER_OIDC_IDENTITY/DOPPLER_OIDC_TOKEN) —
# this block just declares the provider explicitly so it's authenticated
# once and shared by every module below, rather than each module implicitly
# configuring its own instance and re-using a single-use OIDC token.
provider "doppler" {}

# The unbranded demo: Colorado's conventions (Keycloak OIDC, the CO connector on
# mock data) under its own state code, in its own AWS account.
module "platform" {
  source = "../../modules/sebt_platform"

  project         = var.project
  state           = var.state
  environment     = var.environment
  domain          = var.domain
  vpc_cidr        = var.vpc_cidr
  private_subnets = var.private_subnets
  public_subnets  = var.public_subnets
}

# The demo's sign-in. The realm import includes the fixture users the sign-in page lists.
# Push an image before the first apply: ./scripts/preview/build-keycloak.sh
module "keycloak" {
  source = "../../modules/sebt_keycloak"

  project             = var.project
  state               = var.state
  environment         = var.environment
  domain              = var.domain
  hosted_zone_id      = data.aws_route53_zone.main.zone_id
  vpc_id              = module.platform.vpc_id
  private_subnets     = module.platform.private_subnets
  public_subnets      = module.platform.public_subnets
  logging_key_id      = module.platform.logging_key_arn
  image_url           = data.aws_ecr_repository.keycloak.repository_url
  repository_arn      = data.aws_ecr_repository.keycloak.arn
  image_tag           = var.keycloak_image_tag
  force_delete        = true
  skip_final_snapshot = true
}

# Deploy the application services (API + Web) using the shared wrapper module.
module "app" {
  source    = "../../modules/sebt_application"
  providers = { doppler = doppler }

  apply_immediately = true
  domain            = var.domain
  hosted_zone_name  = var.domain
  environment       = var.environment
  image_tag         = var.image_tag
  platform          = module.platform.for_application
  project           = var.project
  sender_email      = var.sender_email
  state             = var.state
  # A public link: block what the WAF flags (managed rules and the rate limit), not just count it.
  passive_waf      = false
  enable_appconfig = false
  log_as_json      = true

  force_delete           = true
  image_tags_mutable     = true
  enable_execute_command = true
  # Mock household data lives in each API task's memory, so a second task would serve different data.
  desired_containers = 1

  seeding_enabled       = "true"
  seeding_email_pattern = "sebt.demo+{0}@codeforamerica.org"
  seeding_scenario_sets = ["core", "card-status"]

  state_secrets_doppler_config = "dev_demo_state_secrets"

  state_secrets = {
    "OIDC_CLIENT_ID"                  = "Keycloak OIDC client ID for authentication."
    "OIDC_CLIENT_SECRET"              = "Keycloak OIDC client secret for authentication."
    "OIDC_STEP_UP_CLIENT_ID"          = "Keycloak OIDC step-up client ID for authentication."
    "OIDC_STEP_UP_CLIENT_SECRET"      = "Keycloak OIDC step-up client secret for authentication."
    "OIDC_COMPLETE_LOGIN_SIGNING_KEY" = "Signing key for completing OIDC login."
  }

  state_api_environment_variables = {
    # Like the CO previews: no development-only behavior on a public link.
    "ASPNETCORE_ENVIRONMENT"                     = "Staging"
    "FeatureManagement__use_mock_household_data" = "true"
    "FeatureManagement__use_mock_cbms_responses" = "true"
    "FeatureManagement__bypass_otp"              = "false"
    # Every start (a deploy, scaling up, or power.sh reset) is a fresh demo.
    "Seeding__ClearDataOnStartup" = "true"
    # Colorado's behaviour (appsettings.co.example.json). With AppConfig off and no
    # overlay file in the image, the demo would otherwise get base appsettings.json's values.
    "FeatureManagement__defer_ebt_card_data_loading"                                       = "true"
    "FeatureManagement__enable_activate_card"                                              = "true"
    "FeatureManagement__show_application_date"                                             = "false"
    "SelfServiceRules__CardReplacement__DisableDaysBeforeExpiration"                       = "4"
    "SelfServiceRules__CardReplacement__ByIssuanceType__SummerEbt__AllowedCardStatuses__0" = "Active"
    "SelfServiceRules__CardReplacement__ByIssuanceType__SummerEbt__AllowedCardStatuses__1" = "Undeliverable"
    "SelfServiceRules__CardReplacement__ByIssuanceType__SummerEbt__AllowedCardStatuses__2" = "Frozen"
    # The demo shows the program mid-season: apply CTAs on, the off-season expiry warning hidden.
    "FeatureManagement__enable_apply" = "true"
    # The demo state has no connector of its own; it runs Colorado's on mock data.
    "PluginAssemblyPaths__0"                           = "plugins-co"
    "Socure__Enabled"                                  = "false"
    "Smarty__Enabled"                                  = "false"
    "Oidc__DiscoveryEndpoint"                          = module.keycloak.discovery_endpoint
    "Oidc__AuthorizationEndpoint"                      = module.keycloak.authorization_endpoint
    "Oidc__CallbackRedirectUri"                        = local.oidc_callback
    "Oidc__StepUp__DiscoveryEndpoint"                  = module.keycloak.discovery_endpoint
    "Oidc__StepUp__AuthorizationEndpoint"              = module.keycloak.authorization_endpoint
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
    OIDC_DISCOVERY_ENDPOINT = module.keycloak.discovery_endpoint
    OIDC_REDIRECT_URI       = local.oidc_callback
    OIDC_LANGUAGE_PARAM     = "en"
    # Widens the CSP to the Keycloak origin (src/proxy.ts).
    OIDC_ISSUER_ORIGIN = module.keycloak.hostname
    # There is no real application form behind the demo, so apply links lead back to its home page.
    APPLICATION_URL = "https://${var.domain}"
  }

  state_web_secrets = {
    OIDC_CLIENT_ID                  = "OIDC_CLIENT_ID"
    OIDC_CLIENT_SECRET              = "OIDC_CLIENT_SECRET"
    OIDC_COMPLETE_LOGIN_SIGNING_KEY = "OIDC_COMPLETE_LOGIN_SIGNING_KEY"
  }
}
