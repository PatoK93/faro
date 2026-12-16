# syntax=docker/dockerfile:1
# faro-ai image (step 15B, UC-129). Build from the repo root: docker build -f deploy/docker/Ai.Dockerfile -t faro-ai:dev .
# Imagen de faro-ai (paso 15B). Construir desde la raíz del repo.
# Python runs ONLY inside containers on this machine (order 2026-12-13): the `check` stage runs ruff, mypy and pytest, and the runtime image depends on it, so a build with a failing check produces no image.
# Python corre SOLO dentro de contenedores en esta máquina: la etapa `check` corre ruff, mypy y pytest y la imagen final depende de ella: un build con un check roto no genera imagen.
FROM python:3.15.3-slim-trixie AS base
COPY --from=ghcr.io/astral-sh/uv:0.13.15 /uv /bin/uv
# Optional extra root CA for build machines behind an HTTPS-inspecting antivirus or proxy (deploy/docker/extra-ca/README.md). Build stages only.
# CA raíz extra opcional para máquinas con antivirus o proxy que inspecciona HTTPS. Solo las etapas de build.
COPY deploy/docker/extra-ca/ /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
ENV UV_PROJECT_ENVIRONMENT=/app/.venv \
    UV_LINK_MODE=copy \
    UV_SYSTEM_CERTS=1 \
    SSL_CERT_FILE=/etc/ssl/certs/ca-certificates.crt \
    PYTHONDONTWRITEBYTECODE=1 \
    PYTHONPATH=/app/src
WORKDIR /app

# Layer cache: dependencies first, so a code change does not repeat the install. / Caché de capas: primero las dependencias.
FROM base AS deps
COPY services/ai/pyproject.toml services/ai/uv.lock ./
RUN uv sync --frozen --no-install-project --no-dev

# Dev tools (ruff, mypy, pytest) without the code: also the image used to work on the service from a mounted folder. / Herramientas de desarrollo sin el código.
FROM base AS devdeps
COPY services/ai/pyproject.toml services/ai/uv.lock ./
RUN uv sync --frozen --no-install-project
ENV PATH=/app/.venv/bin:$PATH

FROM devdeps AS check
COPY services/ai/src ./src
COPY services/ai/tests ./tests
RUN ruff check . && ruff format --check . && mypy src tests && pytest -m "not integration" -q && touch /app/.checked

# `test` target: the same tree to run the integration tests against a real pgvector (FARO_AI_TEST_PG). / Objetivo `test`: para correr las pruebas de integración contra pgvector real.
FROM check AS test
CMD ["pytest", "-q"]

FROM python:3.15.3-slim-trixie AS runtime
# Links the new ghcr package to this repository so the CD workflow token may create and push it (first push of faro-ai). / Vincula el paquete nuevo de ghcr con este repositorio para que el token del CD pueda crearlo y publicarlo.
LABEL org.opencontainers.image.source="https://github.com/PatoK93/faro"
# Debian security fixes published after the base image was built (the Trivy gate fails on a fixed HIGH: shadow-utils CVE-2026-150246, step 16). / Arreglos de seguridad de Debian publicados después de armar la imagen base.
RUN apt-get update && apt-get upgrade -y --no-install-recommends && rm -rf /var/lib/apt/lists/*
# pip is not needed to run the service and vendors an old setuptools that Trivy flags (CVE-2025-47273): remove it from the runtime image.
# pip no hace falta para correr el servicio y trae un setuptools viejo que Trivy marca (CVE-2025-47273): se saca de la imagen final.
RUN rm -rf /usr/local/lib/python3.15/site-packages/pip* /usr/local/lib/python3.15/ensurepip /usr/local/bin/pip*
WORKDIR /app
COPY --from=deps /app/.venv ./.venv
COPY services/ai/src ./src
# Forces the check stage to run before this image exists. / Fuerza a que la etapa check corra antes de que exista esta imagen.
COPY --from=check /app/.checked /app/.checked
ENV PATH=/app/.venv/bin:$PATH \
    PYTHONPATH=/app/src \
    PYTHONUNBUFFERED=1 \
    PYTHONDONTWRITEBYTECODE=1 \
    PYTHONPATH=/app/src
EXPOSE 5100
# Non-root, same uid as the .NET images (the chart sets it too). / Sin root, mismo uid que las imágenes .NET.
USER 64198:64198
ENTRYPOINT ["uvicorn", "faro_ai.main:create_app", "--factory", "--host", "0.0.0.0", "--port", "5100"]
