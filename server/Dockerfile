# syntax=docker/dockerfile:1
#
# Server image (ASP.NET Core API + SQLite session journal). Build context: repository root.
#   docker build -f server/Dockerfile -t fsm-server .
# Optimisations compared with server/Dockerfile.baseline (measured in docs/containers.md):
#   1. Multi-stage build: the SDK (~800 MB) is used only to compile; the final image holds the runtime and the app.
#   2. Restore layer: project files are copied and restored before the source code, so a code change reuses the
#      cached NuGet restore layer.
#   3. Ubuntu "chiseled" runtime: no shell, no package manager, only the libraries .NET needs - smaller and with a
#      much smaller attack surface. ICU is not needed (InvariantGlobalization in the project file).
#   4. Non-root user: the unprivileged user "app" (UID 1654), set explicitly with USER.
#   5. Health check without curl: the server binary checks itself ("--health", see Hosting/HealthCheckCommand.cs).

# Exact versions of the base images (docs/containers.md, "Versions"): a rebuild later gives the same image.
ARG SDK_VERSION=9.0.321
ARG ASPNET_VERSION=9.0.23

FROM mcr.microsoft.com/dotnet/sdk:${SDK_VERSION} AS build
# Set by BuildKit (amd64 or arm64); the SDK accepts it as the target architecture.
ARG TARGETARCH
WORKDIR /src

# 1) Restore: only the files that decide the package graph.
COPY server/Directory.Build.props server/
COPY server/src/FileStreaming.Domain/FileStreaming.Domain.csproj server/src/FileStreaming.Domain/
COPY server/src/FileStreaming.Application/FileStreaming.Application.csproj server/src/FileStreaming.Application/
COPY server/src/FileStreaming.Infrastructure/FileStreaming.Infrastructure.csproj server/src/FileStreaming.Infrastructure/
COPY server/src/FileStreaming.Server/FileStreaming.Server.csproj server/src/FileStreaming.Server/
RUN dotnet restore server/src/FileStreaming.Server/FileStreaming.Server.csproj -a $TARGETARCH

# 2) Build: the source code.
COPY server/src/ server/src/
RUN dotnet publish server/src/FileStreaming.Server/FileStreaming.Server.csproj \
        -c Release -a $TARGETARCH --self-contained false --no-restore \
        -p:UseAppHost=false -o /app \
    # Folders for the mounted files and the database, owned by the non-root user of the runtime image.
    && mkdir -p /data/files /data/db

FROM mcr.microsoft.com/dotnet/aspnet:${ASPNET_VERSION}-noble-chiseled AS runtime
# Version of the project, the same as the image tag (IMAGE_TAG in docker-compose.yml).
ARG VERSION=1.0.0
LABEL org.opencontainers.image.title="file-streaming-monitor/server" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.source="https://github.com/Stellerus/file-streaming-monitor"
WORKDIR /app

COPY --from=build /app .
COPY docs/api/reference/openapi.yaml ./docs/api/reference/openapi.yaml
COPY --from=build --chown=1654:1654 /data /data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__Path=/data/files \
    Persistence__SqlitePath=/data/db/sessions.db

EXPOSE 8080
VOLUME ["/data/db"]

HEALTHCHECK --interval=10s --timeout=3s --start-period=15s --retries=3 \
    CMD ["dotnet", "FileStreaming.Server.dll", "--health"]

# The base image already runs as "app"; stated here so that the image does not depend on that default.
USER $APP_UID

ENTRYPOINT ["dotnet", "FileStreaming.Server.dll"]
