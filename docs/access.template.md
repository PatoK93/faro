# Accesos / Access (plantilla / template)

Status: current

Copiar a `access.local.md` en la raíz (ignorado por git) y completar solo lo que haga falta. NO completar secretos aquí si existe una alternativa de `docs/access.md`.
Copy to `access.local.md` at the repo root (git-ignored) and fill only what is needed. Do NOT put secrets here if an alternative in `docs/access.md` exists.

## GitHub
- Usuario / User: PatoK93
- Autenticación / Auth: `gh auth login` (token en el keyring de Windows / token in the Windows keyring)
- Repo: https://github.com/PatoK93/faro

## Azure (paso 12 / step 12)
- Tenant: <TENANT_ID>
- Suscripción / Subscription: <SUBSCRIPTION_ID>
- Autenticación / Auth: `az login`
- MCP: <pendiente / pending>

## AWS (paso 16 / step 16)
- Cuenta / Account: <ACCOUNT_ID>
- Autenticación / Auth: `aws sso login` (perfil / profile: <PROFILE>)

## SQL Server / Redis (paso 6 / step 6)
- Connection string: usar `dotnet user-secrets`, nunca aquí. / use `dotnet user-secrets`, never here.

## MediatR (paso 8 / step 8)
- Clave de licencia comunitaria (opcional, uso no comercial) / Community license key (optional, non-commercial): `dotnet user-secrets set "MediatR:LicenseKey" "<LICENSE_KEY>" --project src/Faro.Api`; nunca en el repo ni aquí. / never in the repo or here. Ver / See ADR-004.

## Otros / Others
- <servicio / service>: <dato / detail>
