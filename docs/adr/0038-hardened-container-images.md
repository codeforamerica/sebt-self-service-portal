# 38. Build the API and Web images on Docker Hardened Images

Date: 2026-12-21

## Status

Accepted.

## Context

SOC asks every Code for America service to ship hardened container images: Docker Hardened Images (DHI) as the base of every stage, a minimal final image, and fewer findings in Amazon Inspector.

Two images are deployed, the API and the Web app:

| Image | Dockerfile                                   | Base before                                                      |
|-------|----------------------------------------------|------------------------------------------------------------------|
| API   | `apps/portal/src/SEBT.Portal.Api/Dockerfile` | `mcr.microsoft.com/dotnet/sdk:10.0`, then `aspnet:10.0` (Ubuntu) |
| Web   | `apps/portal/src/SEBT.Portal.Web/Dockerfile` | `node:24-alpine`, then `node:24-alpine`                          |

The Web Dockerfile already deleted npm from its base image to avoid two node-tar CVEs. The base shipped tooling the app never runs.

## Decision

### 1. Use DHI for every stage

| Image | Build stage            | Runtime stage          |
|-------|------------------------|------------------------|
| API   | `dhi.io/dotnet:10-sdk` | `dhi.io/aspnetcore:10` |
| Web   | `dhi.io/node:24-dev`   | `dhi.io/node:24`       |

All four are Debian 13 (trixie) based. Base images are pinned by tag, not digest, so a rebuild picks up the latest patched base. The cost is that builds are not bit-for-bit reproducible. Dependabot cannot read `dhi.io` without registry credentials, so it does not propose bumps and no Dependabot entry is added.

### 2. Run as nonroot, with no shell and no package manager

- The API runtime defaults to UID 65532 and the Web runtime to UID 1000 (`node`), so neither Dockerfile needs a `USER` instruction.
- Application files stay root-owned and read-only to the app. The Web image's only writable path is `.next/cache`. The runtime has no shell, so the directory is created in the build stage and copied in with `--chown=1000:1000`.
- No `HEALTHCHECK`. The runtime has no shell or `curl`. The load balancer health check is the liveness signal, as before.
- The SDK, pnpm, npm and corepack stay in the build stages. The npm-removal workaround is gone.
- The locked-mode restore (`ARG CI`, see [0021](0021-lock-ecr-image-contract.md)) is unchanged.

### 3. Log in to `dhi.io` in the workflows that build these images

DHI images are not public. Each workflow that builds the API or Web image (`deploy-ecr.yaml`, `publish-images.yaml`, `preview-co.yaml`, `state-ci.yaml`) gets one `docker/login-action` step for `dhi.io`, using the organization secrets `DOCKER_HUB_USERNAME` and `DOCKER_HUB_READONLY_TOKEN`.

### 4. Push a single manifest with gzip layers, without attestations

Inspector did not scan the first DHI-based images we pushed: ECR reported `UNSUPPORTED_IMAGE` and Inspector coverage reported `UNSUPPORTED_MEDIA_TYPE`, so a clean result would have meant nothing was scanned. Those images were an image index with an attestation manifest, on top of DHI's zstd-compressed base layers. Dropping attestations was not enough on the CI path, so both the manifest shape and the layer compression matter:

| Image                                                    | Layers          | Manifest             | Inspector |
|----------------------------------------------------------|-----------------|----------------------|-----------|
| First DHI push, attestations on                          | zstd and gzip   | index + attestation  | not scanned (`UNSUPPORTED_MEDIA_TYPE`) |
| Images deployed before this change (non-DHI base)        | gzip            | index + attestation  | scanned |
| DHI image, attestations off, layers forced to gzip       | gzip            | single manifest      | scanned |
| DHI image, attestations off, zstd layers kept            | zstd and gzip   | single manifest      | scanned |
| `cj-petition-generator`, newest image (DHI base)         | zstd and gzip   | single manifest      | scanned |
| CI push (`docker build`, then `docker push`), attestations off | zstd and gzip | single Docker v2 manifest | not scanned (`UNSUPPORTED_IMAGE`) |

Single OCI manifests with zstd layers scanned when pushed from a local containerd image store and from `cj-petition-generator`. The CI path pushes a Docker v2 manifest that labels zstd layers, and Inspector did not scan it. Whether the Docker v2 manifest type or the zstd labels alone cause the rejection was not isolated, so forcing gzip is the fix we know works. An index with gzip layers on a DHI base was not tested. The shared `ecr-build-push.yaml` turns attestations off by default for the same reason.

The builds that are pushed to ECR (`deploy-ecr.yaml`, `publish-images.yaml`, `preview-co.yaml`) pass `--provenance=false --sbom=false --output type=docker,compression=gzip,force-compression=true` to `docker build`, which pushes a single manifest with gzip layers. The cost is that these images carry no provenance or SBOM attestations, and the build recompresses DHI's zstd base layers.

Rewriting `ID="dhi"` to `ID=debian` in `/etc/os-release` was not needed. Inspector detects the OS as `DEBIAN_13` with the stock value.

### 5. Limit the build context for the API and Web images

Both images build from the repository root, so by default the build context was the whole repository minus the shared `.dockerignore`: about 6,900 files, including the 2,700 files of the enrollment checker, which neither image uses. Both Dockerfiles copy whole directories, so any stray file in those directories (for example a developer's `.env.local`) would have been baked into an image layer.

Each image now has a `Dockerfile.dockerignore` beside its Dockerfile. BuildKit uses it instead of the shared `.dockerignore` for that build. It denies everything, then allows only the paths that Dockerfile copies, and keeps the existing test and docs exclusions. The API context drops to about 620 files and the Web context to about 3,200. A Dockerfile that copies a new path must add it to its `Dockerfile.dockerignore`.

The shared `.dockerignore` stays for the root dev image and the enrollment checker Dockerfiles, which build from the same context. It now also excludes every `.env*` file, key and certificate files, Terraform state and `.claude`.

An API image built with the old and the new ignore rules has identical contents. The Web image differs only in Next's per-build ID directories.

## Results

### Amazon Inspector

Measured 2026-12-21 in the non-prod account (`sebt-portal-demo-development-api` and `-web`, us-east-1). "Before" is the deployed image; "after" is this change's image pushed as a single manifest. The Web image was measured again with the final workflow flags and gave the same result. The API image could not be rebuilt with them because `dotnet restore` currently fails on an unrelated NuGet audit finding (`YamlDotNet` 18.1.0), so its figure comes from the earlier single-manifest push.

| Image | Before                                   | After                                  |
|-------|------------------------------------------|----------------------------------------|
| API   | 9 findings (2 critical, 7 medium)        | 0 findings, scan completed             |
| Web   | 5 findings (3 high, 2 medium)            | 1 finding (medium, `semver`, fixable)  |

The first DHI images pushed with an attestation index were not scanned (`UNSUPPORTED_IMAGE`).

### Trivy

Trivy on each image exported with `docker save` (`linux/amd64`), OS packages only. This is a secondary check, and it does not agree with Inspector.

| Image | Before                  | After                   |
|-------|-------------------------|-------------------------|
| API   | 50 findings (0 high)    | 75 findings (4 high)    |
| Web   | 12 findings (3 high)    | 43 findings (0 high)    |

None of the findings in the new images has a fix available upstream. The 4 high findings in the API image are the Kerberos libraries (`libgssapi-krb5-2`, `libk5crypto3`, `libkrb5-3`, `libkrb5support0`), which the .NET runtime links. I have not established why Inspector reports none of these.

## Consequences

- No shell in the API or Web containers, so `docker exec ... sh` and ECS Exec into a shell stop working.
- Building locally needs `docker login dhi.io` with Docker Hub credentials that have DHI access.
- Base image updates arrive when a build runs against the tag, not through a Dependabot pull request.
- The `Container images` check skips its image steps for Dependabot PRs, because Dependabot runs read only Dependabot secrets, and `DOCKER_HUB_USERNAME` and `DOCKER_HUB_READONLY_TOKEN` are Actions secrets. A dependency bump can therefore merge without building the hardened images. Adding both as Dependabot secrets would remove the skip.
- Any new path that builds and pushes these images must keep attestations off and layers gzip, or Inspector may stop scanning them without an error in the build. After the first CI run, confirm the pushed images show an active Inspector scan.
- Verified locally: both images build, run as the users above, have no shell, and pass `scripts/ci/smoke-test-image.sh` (API `/health` and Web `/login` return 200). The API smoke test ran without plugin DLLs, so it does not prove the plugins load.
- Not verified: a full API boot with a database and plugins, the Playwright suite, ICU formatting for English and Spanish, any runtime write outside `.next/cache`, and the workflow changes themselves (they have not run in CI).

## Not in this change

Part 2 moves the deploy workflows to the shared `codeforamerica/github-actions/.github/workflows/ecr-build-push.yaml`. The API image includes the state plugins, which `deploy-ecr.yaml` builds and stages before `docker build`, and the shared workflow's checkout never sees them. The options are an artifact-download input on the shared workflow, building the plugins in the Dockerfile (the DC plugin needs a token the shared workflow cannot pass), or keeping a local build step for the API. The shared workflow also authenticates with OIDC, where the current workflows use static AWS keys. Its defaults already turn attestations off, as decision 4 requires, and it logs in to `dhi.io` itself. It sets no layer compression, so before migrating, confirm its pushed images are still scanned, or add a compression input to it.

Also unchanged: the root local-dev `Dockerfile`, `docker/weblate`, `docker/keycloak`, and the enrollment checker Dockerfiles (`Dockerfile.ssg` already fails at `pnpm install` with `ERR_PNPM_UNSUPPORTED_ENGINE`, with or without this change).

## References

- [0021 Lock the ECR API image restore](0021-lock-ecr-image-contract.md)
- [0022 Multi-state plugin approach](0022-multi-state-plugin-approach.md)
- [0023 Runtime client config](0023-runtime-client-config.md)
- [Docker Hardened Images](https://docs.docker.com/dhi/)
- `codeforamerica/cj-petition-generator`, which builds on DHI and pushes through the shared `ecr-build-push.yaml`
