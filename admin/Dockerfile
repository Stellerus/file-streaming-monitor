# syntax=docker/dockerfile:1
#
# Admin web app image: the React SPA built by Vite and served by nginx, which also proxies /api to the server.
# Build context: admin/.
#   docker build -t fsm-admin admin
# Optimisations: multi-stage build (Node.js and node_modules are not in the final image, only ~1 MB of static
# files); dependency layer (package*.json + npm ci before the source, so code changes reuse it); unprivileged
# nginx (runs as a non-root user on port 8080, USER set explicitly); Alpine base.

# Exact versions of the base images (docs/containers.md, "Versions"): a rebuild later gives the same image.
ARG NODE_VERSION=26.15.0
ARG NGINX_VERSION=1.30.6

FROM node:${NODE_VERSION}-alpine AS build
WORKDIR /app

# 1) Dependencies, exactly as locked.
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund

# 2) Type check and production build into dist/.
COPY . .
RUN npm run build

FROM nginxinc/nginx-unprivileged:${NGINX_VERSION}-alpine AS runtime
# Version of the project, the same as the image tag (IMAGE_TAG in docker-compose.yml).
ARG VERSION=1.0.0
LABEL org.opencontainers.image.title="file-streaming-monitor/admin" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.source="https://github.com/Stellerus/file-streaming-monitor"

# The template is rendered at start-up with envsubst; API_UPSTREAM is the server address on the Compose network.
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist /usr/share/nginx/html

ENV API_UPSTREAM=server:8080
EXPOSE 8080

HEALTHCHECK --interval=10s --timeout=3s --start-period=5s --retries=3 \
    CMD wget -q --spider http://127.0.0.1:8080/healthz || exit 1

# The base image already runs as the unprivileged user "nginx" (UID 101); stated here explicitly.
USER 101
