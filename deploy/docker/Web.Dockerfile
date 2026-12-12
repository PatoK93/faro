# syntax=docker/dockerfile:1
# Faro Web image (UC-80, FE-15). Build from the repo root: docker build -f deploy/docker/Web.Dockerfile -t faro-web:dev .
# Imagen del front (UC-80, FE-15). Construir desde la raíz del repo. Angular se compila en una etapa y nginx sin privilegios sirve solo los archivos estáticos.
FROM node:24-alpine AS build
WORKDIR /web
COPY src/Faro.Web/package.json src/Faro.Web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/Faro.Web/ ./
RUN npx ng build --configuration production

FROM nginxinc/nginx-unprivileged:stable-alpine AS runtime
COPY deploy/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /web/dist/faro-web/browser /usr/share/nginx/html
EXPOSE 8080
USER 101
