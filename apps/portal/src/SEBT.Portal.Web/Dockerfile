# Next.js standalone container image
#
# The image is state-agnostic: every state's theme stylesheet, fonts, and locale
# bundles are built in, and STATE is read from the container environment at
# request time. One image can therefore run as DC or CO.
# and runs the generated standalone server.
#
# Base images are Docker Hardened Images, pinned by tag so builds pick up patches.
# Run `docker login dhi.io` before building locally.

# The -dev variant has a shell, npm and corepack; only the build output ships.
FROM dhi.io/node:24-dev AS build

WORKDIR /workspace

# Build arg controls which state is embedded at build-time.
# Browser-facing config (analytics, Socure, Smarty) is NOT a build input: it is
# read from the container environment per request and served to the client, so
# one image runs in any environment. Set those variables on the running
# container, not here. Only build-identity values stay baked in.
ARG NEXT_PUBLIC_BUILD_SHA=""
# DC only — the dc-connector repo's resolved commit SHA at build time. Empty for CO,
# whose connector lives in-repo (nothing separate to track).
ARG NEXT_PUBLIC_DC_CONNECTOR_SHA=""
ENV BUILD_STANDALONE=true

# Install dependencies (root workspace)
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./

# Copy shared design system (required by Portal Web postinstall and build scripts)
COPY packages/design-system/ ./packages/design-system/

# Copy analytics workspace package (required by web imports of @sebt/analytics)
COPY packages/analytics/ ./packages/analytics/

# Copy observability workspace package (required by web imports of @sebt/observability)
COPY packages/observability/ ./packages/observability/

# Copy web workspace
COPY apps/portal/src/SEBT.Portal.Web/ ./apps/portal/src/SEBT.Portal.Web/

# Install + build web only. .next/cache is created here: the runtime has no shell.
RUN corepack enable \
  && corepack prepare pnpm@10 --activate \
  && pnpm install --frozen-lockfile \
  && pnpm --dir apps/portal/src/SEBT.Portal.Web build \
  && mkdir -p apps/portal/src/SEBT.Portal.Web/.next/cache

# Runtime has no shell or npm and defaults to nonroot (UID 1000, "node").
FROM dhi.io/node:24 AS runtime

ENV NODE_ENV=production
ENV PORT=3000

WORKDIR /app

# Next standalone output
COPY --from=build /workspace/apps/portal/src/SEBT.Portal.Web/.next/standalone ./

# Copy static files to the correct location relative to server.js
COPY --from=build /workspace/apps/portal/src/SEBT.Portal.Web/.next/static ./apps/portal/src/SEBT.Portal.Web/.next/static
COPY --from=build /workspace/apps/portal/src/SEBT.Portal.Web/public ./apps/portal/src/SEBT.Portal.Web/public

COPY --from=build --chown=1000:1000 /workspace/apps/portal/src/SEBT.Portal.Web/.next/cache ./apps/portal/src/SEBT.Portal.Web/.next/cache

EXPOSE 3000

# No HEALTHCHECK: the runtime has no shell or curl; the load balancer checks health.
# Use the server.js from the standalone output
WORKDIR /app/apps/portal/src/SEBT.Portal.Web
CMD ["node", "server.js"]
