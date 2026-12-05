# Faro: guía para Claude Code

Proyecto: plataforma SaaS multi-tenant para coworking, en .NET 10. Dominio ficticio, datos sintéticos.

## Método de trabajo

1. Spec primero: el alcance sale de la spec de Faro (releases, BR-xx, UC-xx, NFR-xx, OD-xx). No inventar reglas.
2. Plan antes de código, cambios chicos, un tema por commit.
3. Tests antes de aceptar un cambio: `dotnet test` en verde.
4. Cada diff lo revisa una persona. Decisiones de arquitectura van en un ADR (`docs/adr/`).
5. Cada cambio de alcance se anota en la bitácora de la spec.
6. Nunca secretos, tokens ni datos reales en prompts, código ni commits.

## Convenciones

- Código, identificadores, commits y README en inglés. Docs internas pueden estar en español.
- Warnings como errores; analizadores en modo `latest-all`. No silenciar reglas sin justificar en `.editorconfig`.
- Dominio puro: `Faro.Domain` no referencia base de datos, web ni nube.
- Violación de regla de negocio: `DomainException` con `DomainErrorCode` estable y id de regla (BR-xx).
- Tiempo siempre por `TimeProvider`. Almacenar en UTC; convertir a la zona de la sede para horarios (OD-01).
- Ids públicos: GUID aleatorio (BR-41).

## Comandos

```
dotnet build
dotnet test
```

## Alcance actual

Paso 2 del roadmap: biblioteca de dominio (BR-01 a BR-12, BR-40 a BR-42). Precios y cancelación todavía no.
