# syntax=docker/dockerfile:1
# Faro Web React image (step 23, UC-183 to UC-188, NFR-97). Build from the repo root: docker build -f deploy/docker/WebReact.Dockerfile -t faro-web-react:dev .
# Imagen del segundo front (paso 23, NFR-97). Vite compila en una etapa y el mismo nginx sin privilegios, con las mismas cabeceras y CSP que la imagen de Angular, sirve los archivos estáticos.
FROM node:24-alpine AS build
WORKDIR /web
COPY web-react/package.json web-react/package-lock.json ./
# Optional extra root CA (deploy/docker/extra-ca/README.md); build stage only. / CA raíz extra opcional; solo la etapa de build.
COPY deploy/docker/extra-ca/ /extra-ca/
RUN CA=$(ls /extra-ca/*.crt 2>/dev/null | head -1); if [ -n "$CA" ]; then export NODE_EXTRA_CA_CERTS="$CA"; fi; npm ci --no-audit --no-fund
COPY web-react/ ./
# Types, unit and component tests gate the image: no image if they fail. / Tipos y pruebas unitarias y de componentes frenan la imagen: sin imagen si fallan.
RUN npx tsc --noEmit && npx vitest run && npx vite build
ARG VERSION=0.0.0-dev
# Default version in config.json; each environment overrides it (and the API URL) with its own file (FE-19). / Versión por defecto en config.json; cada entorno lo pisa con su archivo (FE-19).
RUN printf '{ "version": "%s" }\n' "$VERSION" > /web/dist/config.json

FROM nginxinc/nginx-unprivileged:stable-alpine AS runtime
USER root
RUN --mount=type=bind,source=deploy/docker/extra-ca,target=/extra-ca \
    CA=$(ls /extra-ca/*.crt 2>/dev/null | head -1); \
    if [ -n "$CA" ]; then cat "$CA" >> /etc/ssl/certs/ca-certificates.crt; fi; \
    apk upgrade --no-cache && if [ -n "$CA" ]; then apk fix --reinstall --no-cache ca-certificates-bundle; fi
COPY deploy/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY deploy/docker/security-headers.conf /etc/nginx/security-headers.conf
COPY deploy/docker/csp.conf /etc/nginx/csp.conf
COPY --from=build /web/dist /usr/share/nginx/html
# Links the new GHCR package to this repository so the workflow token may create and push it (CD denied the first push of faro-web-react without it). / Vincula el paquete nuevo de GHCR a este repositorio para que el token del workflow pueda crearlo y subir (CD negó el primer push de faro-web-react sin esto).
LABEL org.opencontainers.image.source="https://github.com/PatoK93/faro"
EXPOSE 8080
USER 101
