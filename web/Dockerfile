# The public image of the application (docs/plans/deployment-kit.md of eolent-dotnet, K3): the web project built to static files, served by Caddy, which also gets the TLS certificate and sends /api and /openapi to the host
# (the service `host` of deploy/compose.yaml). Build it from this folder: the sign-in is the application's own login and needs no setting at build time (VITE_LOGIN_PATH, if you set it, is a build argument).
#   docker build -t web .

# What decides the install (package.json, the lock file, and a folder kit/ of tarballs, only if you install the kit from files you built yourself) is picked out first, so that an edit of code does not install the packages again.
FROM node:24-alpine AS inputs
WORKDIR /ctx
COPY . .
RUN mkdir /inputs && cp package.json /inputs/ && { [ ! -f package-lock.json ] || cp package-lock.json /inputs/; } && { [ ! -d kit ] || cp -r kit /inputs/; }

FROM node:24-alpine AS build
WORKDIR /web
COPY --from=inputs /inputs ./
RUN npm ci --no-audit --no-fund
COPY . .
ARG VITE_LOGIN_PATH
ENV VITE_LOGIN_PATH=$VITE_LOGIN_PATH
RUN npm run build

FROM caddy:2-alpine
COPY Caddyfile /etc/caddy/Caddyfile
COPY --from=build /web/dist /srv
# Checks WEB_CONNECT_ORIGINS, the outside origins of the policy, and then runs Caddy as the base image does.
COPY scripts/start-web.sh /usr/local/bin/start-web.sh
CMD ["/bin/sh", "/usr/local/bin/start-web.sh"]
