# syntax=docker/dockerfile:1
# Faro Web image (UC-80, FE-15). Build from the repo root: docker build -f deploy/docker/Web.Dockerfile -t faro-web:dev .
# Imagen del front (UC-80, FE-15). Construir desde la raíz del repo. Angular se compila en una etapa y nginx sin privilegios sirve solo los archivos estáticos.
FROM node:24-alpine AS build
WORKDIR /web
COPY src/Faro.Web/package.json src/Faro.Web/package-lock.json ./
# Optional extra root CA (deploy/docker/extra-ca/README.md); build stage only. / CA raíz extra opcional; solo la etapa de build.
COPY deploy/docker/extra-ca/ /extra-ca/
RUN CA=$(ls /extra-ca/*.crt 2>/dev/null | head -1); if [ -n "$CA" ]; then export NODE_EXTRA_CA_CERTS="$CA"; fi; npm ci --no-audit --no-fund
COPY src/Faro.Web/ ./
RUN npx ng build --configuration production
ARG VERSION=0.0.0-dev
# Default version in config.json; each environment overrides it (and the API URL) with its own file (FE-19). / Versión por defecto en config.json; cada entorno lo pisa con su archivo (FE-19).
RUN printf '{ "version": "%s" }\n' "$VERSION" > /web/dist/faro-web/browser/config.json

FROM nginxinc/nginx-unprivileged:stable-alpine AS runtime
COPY deploy/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /web/dist/faro-web/browser /usr/share/nginx/html
EXPOSE 8080
USER 101
