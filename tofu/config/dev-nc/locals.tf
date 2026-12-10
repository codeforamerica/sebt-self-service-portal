locals {
  # dev-nc-shared serves Keycloak at auth.<domain>, and both configs read the same DOMAIN.
  keycloak_hostname  = "https://auth.${var.domain}"
  keycloak_realm     = "${local.keycloak_hostname}/realms/sebt"
  keycloak_discovery = "${local.keycloak_realm}/.well-known/openid-configuration"
  keycloak_authorize = "${local.keycloak_realm}/protocol/openid-connect/auth"
  oidc_callback      = "https://${var.domain}/callback"
}
