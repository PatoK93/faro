# Cómo manejar accesos / How to handle access

Status: current

## Recomendación / Recommendation

Evitar copiar credenciales en archivos o prompts. En orden de preferencia: /
Avoid copying credentials into files or prompts. In order of preference:

1. **Login del CLI de cada herramienta / Each tool's CLI login.** `gh auth login`, `az login`, `aws sso login`: el token queda en el almacén del sistema o en una caché del CLI y Claude lo usa al ejecutar el comando, sin verlo. Se hace una vez. / the token stays in the OS store or CLI cache and Claude uses it when running the command, without seeing it. Done once.
2. **`dotnet user-secrets`** para connection strings y claves del proyecto en desarrollo. / for project connection strings and keys in development.
3. **Variables de entorno de usuario de Windows / Windows user environment variables** (`setx NAME value`) para lo que no entre en 1 o 2. / for what does not fit 1 or 2.
4. **Gestor de contraseñas (Bitwarden) / Password manager (Bitwarden)** como fuente; copiar solo cuando haga falta. / as source; copy only when needed.
5. **`access.local.md`**: solo datos NO secretos (ids, usuarios, nombres de suscripción, qué comando usar). Está en `.gitignore`. / only NON-secret data (ids, usernames, subscription names, which command to use). It is git-ignored.

## Reglas / Rules

- Los secretos reales no van al repo, al chat ni a commits (secret scanning y push protection están activos). / Real secrets never go to the repo, chat or commits (secret scanning and push protection are on).
- Si se pega un secreto real, rotarlo. / If a real secret is pasted, rotate it.
- AWS (paso 16): por ahora no se usa cuenta (TD-35); el emulador local no pide credenciales reales. Si hay cuenta: `aws sso login`, nunca claves de acceso largas en archivos. / AWS (step 16): no account is used (TD-35); with one, `aws sso login`, never long-lived access keys in files.
- Plantilla: `docs/access.template.md`.
