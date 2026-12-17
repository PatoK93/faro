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
# The base image's Alpine packages lag behind security fixes: upgrade them so the image vulnerability gate passes without exceptions (UC-100, NFR-45).
# Los paquetes Alpine de la imagen base van atrasados respecto de los parches: se actualizan para que el gate de vulnerabilidades pase sin excepciones.
USER root
# Optional antivirus root CA (deploy/docker/extra-ca/README.md): trusted only while apk runs, mounted (not copied) and removed from the bundle afterwards. / CA del antivirus opcional: se confía solo mientras corre apk y se saca del bundle al terminar.
RUN --mount=type=bind,source=deploy/docker/extra-ca,target=/extra-ca \
    CA=$(ls /extra-ca/*.crt 2>/dev/null | head -1); \
    if [ -n "$CA" ]; then cat "$CA" >> /etc/ssl/certs/ca-certificates.crt; fi; \
    apk upgrade --no-cache && if [ -n "$CA" ]; then apk fix --reinstall --no-cache ca-certificates-bundle; fi
COPY deploy/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY deploy/docker/security-headers.conf /etc/nginx/security-headers.conf
COPY deploy/docker/csp.conf /etc/nginx/csp.conf
COPY --from=build /web/dist/faro-web/browser /usr/share/nginx/html
EXPOSE 8080
USER 101
