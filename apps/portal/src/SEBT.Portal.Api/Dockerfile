# API-only image for production (ECS). Web is a separate Next.js service.
# For local dev with API+frontend combined, use the root Dockerfile.
#
# Base images are Docker Hardened Images, pinned by tag so builds pick up patches.
# Run `docker login dhi.io` before building locally.

FROM dhi.io/dotnet:10-sdk AS build
ARG BUILD_CONFIGURATION=Release
# deploy-ecr.yaml passes --build-arg CI=true; RestoreLockedMode in Directory.Build.props
# keys off $(CI), so the image restores the exact committed lockfile versions or fails.
ARG CI

WORKDIR /src

# Project files + committed lockfiles first, for restore-layer caching. Projects are
# copied to their real repo-relative paths (not flattened) so Api.csproj's relative
# reference to the state-connector contract resolves and the contract builds from
# source as a ProjectReference — matching the committed (ProjectReference-mode)
# lockfile so locked-mode restore validates instead of silently rewriting.
COPY apps/portal/src/SEBT.Portal.Api/SEBT.Portal.Api.csproj apps/portal/src/SEBT.Portal.Api/packages.lock.json apps/portal/src/SEBT.Portal.Api/
COPY apps/portal/src/SEBT.Portal.Core/SEBT.Portal.Core.csproj apps/portal/src/SEBT.Portal.Core/packages.lock.json apps/portal/src/SEBT.Portal.Core/
COPY apps/portal/src/SEBT.Portal.Infrastructure/SEBT.Portal.Infrastructure.csproj apps/portal/src/SEBT.Portal.Infrastructure/packages.lock.json apps/portal/src/SEBT.Portal.Infrastructure/
COPY apps/portal/src/SEBT.Portal.Infrastructure.Seeding/SEBT.Portal.Infrastructure.Seeding.csproj apps/portal/src/SEBT.Portal.Infrastructure.Seeding/packages.lock.json apps/portal/src/SEBT.Portal.Infrastructure.Seeding/
COPY apps/portal/src/SEBT.Portal.Infrastructure.StateBackends/SEBT.Portal.Infrastructure.StateBackends.csproj apps/portal/src/SEBT.Portal.Infrastructure.StateBackends/packages.lock.json apps/portal/src/SEBT.Portal.Infrastructure.StateBackends/
COPY apps/portal/src/SEBT.Portal.Kernel/SEBT.Portal.Kernel.csproj apps/portal/src/SEBT.Portal.Kernel/packages.lock.json apps/portal/src/SEBT.Portal.Kernel/
COPY apps/portal/src/SEBT.Portal.Kernel.AspNetCore/SEBT.Portal.Kernel.AspNetCore.csproj apps/portal/src/SEBT.Portal.Kernel.AspNetCore/packages.lock.json apps/portal/src/SEBT.Portal.Kernel.AspNetCore/
COPY apps/portal/src/SEBT.Portal.UseCases/SEBT.Portal.UseCases.csproj apps/portal/src/SEBT.Portal.UseCases/packages.lock.json apps/portal/src/SEBT.Portal.UseCases/
COPY apps/portal/src/SEBT.Portal.TestUtilities/SEBT.Portal.TestUtilities.csproj apps/portal/src/SEBT.Portal.TestUtilities/packages.lock.json apps/portal/src/SEBT.Portal.TestUtilities/
COPY apps/connectors/state/src/SEBT.Portal.StatesPlugins.Interfaces/SEBT.Portal.StatesPlugins.Interfaces.csproj apps/connectors/state/src/SEBT.Portal.StatesPlugins.Interfaces/packages.lock.json apps/connectors/state/src/SEBT.Portal.StatesPlugins.Interfaces/

# Repo NuGet config (packageSourceMapping — dependency-confusion guard, defense in
# depth) and repo-wide MSBuild defaults (NuGet audit, lockfile + locked-mode policy).
COPY nuget.config .
COPY Directory.Build.props .

RUN dotnet restore apps/portal/src/SEBT.Portal.Api/SEBT.Portal.Api.csproj

# Copy source and publish
COPY apps/portal/src/SEBT.Portal.Api/ apps/portal/src/SEBT.Portal.Api/
COPY apps/portal/src/SEBT.Portal.Core/ apps/portal/src/SEBT.Portal.Core/
COPY apps/portal/src/SEBT.Portal.Infrastructure/ apps/portal/src/SEBT.Portal.Infrastructure/
COPY apps/portal/src/SEBT.Portal.Infrastructure.Seeding/ apps/portal/src/SEBT.Portal.Infrastructure.Seeding/
COPY apps/portal/src/SEBT.Portal.Infrastructure.StateBackends/ apps/portal/src/SEBT.Portal.Infrastructure.StateBackends/
COPY apps/portal/src/SEBT.Portal.Kernel/ apps/portal/src/SEBT.Portal.Kernel/
COPY apps/portal/src/SEBT.Portal.Kernel.AspNetCore/ apps/portal/src/SEBT.Portal.Kernel.AspNetCore/
COPY apps/portal/src/SEBT.Portal.UseCases/ apps/portal/src/SEBT.Portal.UseCases/
COPY apps/portal/src/SEBT.Portal.TestUtilities/ apps/portal/src/SEBT.Portal.TestUtilities/
COPY apps/connectors/state/src/SEBT.Portal.StatesPlugins.Interfaces/ apps/connectors/state/src/SEBT.Portal.StatesPlugins.Interfaces/

RUN dotnet publish apps/portal/src/SEBT.Portal.Api/SEBT.Portal.Api.csproj \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false \
    /p:BuildFrontend=false \
    /p:GeneratePackageOnBuild=false

# Runtime has no shell or package manager and defaults to nonroot (UID 65532),
# so no USER instruction.
FROM dhi.io/aspnetcore:10 AS final
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

COPY --from=build /app/publish .

# No HEALTHCHECK: the runtime has no shell or curl; the load balancer checks health.
ENTRYPOINT ["dotnet", "SEBT.Portal.Api.dll"]
