---
description: Requirements for the state-operated Summer EBT case management system (CMS) API that the Enrollment Checker and Self-Service Portal read from and write to.
keywords: cms case management system state api requirements specification openapi enrollment household cases card replacement health
---

# Summer EBT CMS API Requirements

Draft requirements, version 2.0. Last updated September 21, 2026.

## Overview

This document outlines the expected operations and data shapes for the Summer EBT (S-EBT) case
management system (CMS) API required for operation of Code for America's S-EBT Enrollment Checker and
Self-Service Portal products. This API enables the S-EBT products to read/write relevant data from the
state's CMS. This is a specification for a new API that would be created, maintained, and operated by the
state, with technical assistance from Code for America.

## General expectations

- Read operations should have a median response time of 1 second or less
- Write operations should have a median response time of 500 milliseconds or less
- Every API response should be valid JSON and include a response code following standard HTTP protocols,
  for example:
  - 200 OK (successful read operation)
  - 202 Accepted (update was accepted)
  - 400 Bad Request / 4xx (client error - e.g., malformed syntax or request format. Include an error
    message where possible)
  - 401 Unauthorized (client is not authenticated - e.g., missing credentials)
  - 403 Forbidden (client is not permitted - e.g., has not been granted access)
  - 404 Not Found (e.g., resource does not exist)
  - 429 Too Many Requests (rate limit / load capacity exceeded)
  - 500 Internal Server Error / 5xx (general server error)
  - 503 Service Unavailable (e.g., server is down)

The S-EBT case management API should be appropriately instrumented (e.g., using an Open Telemetry based
logging/tracing tool) for quickly understanding, diagnosing, and resolving performance issues and errors.

## Authentication

### OAuth 2.0 Client Credentials (preferred)

The S-EBT Portal acquires a signed JSON Web Token (JWT) from the API's authentication endpoint by
providing a pre-shared client ID and client secret. The JWT is sent in the `Authorization` HTTP request
header of subsequent requests.

### X-Api-Key HTTP request header

The Portal sends an API key in an `X-Api-Key` custom HTTP request header for all requests. The API key is
a secret that is pre-shared.

### Mutual TLS (optional)

Optionally, mutual TLS (mTLS) can be used for an additional layer of security. With mTLS, in addition to
the Portal verifying the TLS certificate of the API server, the Portal will provide a client certificate
with each request that is verified by the API server. This certificate is provided by the API operator,
and is ideally issued by a public certificate authority (not a self-signed certificate).

## Versioning

To be determined.

## Error handling

All client errors (HTTP 4xx) should have a response body following the
[Problem Details (RFC 9457)](https://www.rfc-editor.org/rfc/rfc9457) standard.

## Operations

The operations below are rendered from the [OpenAPI spec](cms-api.openapi.yaml) (OpenAPI 3.0.3, YAML).

<!-- The wrapper div and `load-fonts="false"` are load-bearing; see the comment in rest/index.md. -->
<div class="rest-reference">
<rapi-doc
  spec-url="cms-api.openapi.yaml"
  render-style="view"
  schema-style="table"
  show-header="false"
  show-info="false"
  allow-try="false"
  allow-authentication="false"
  allow-server-selection="false"
  allow-spec-url-load="false"
  allow-spec-file-load="false"
  allow-search="false"
  schema-description-expanded="true"
  default-schema-tab="schema"
  font-size="large"
  load-fonts="false"
  regular-font="system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif"
  mono-font="ui-monospace, SFMono-Regular, 'SF Mono', Menlo, Consolas, 'Liberation Mono', monospace"
></rapi-doc>
</div>

<script type="module" src="rapidoc-min.js"></script>
<script src="rapidoc-host.js"></script>
