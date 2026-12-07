---
name: faro-spec-code-sync
description: Keep the Faro spec (BR/UC/NFR/OD ids) and the code consistent whenever a business rule is added or changed. Use when touching Faro.Domain or any rule. / Mantener consistentes la spec de Faro (ids BR/UC/NFR/OD) y el código al agregar o cambiar una regla de negocio.
---

# Faro spec and code sync / Sincronía spec y código

For each rule BR-xx touched / Por cada regla BR-xx tocada:

1. Find the rule text in `private/faro-spec.txt` (grep by BR id). / Buscar el texto de la regla en la spec.
2. Check code: a `DomainErrorCode`, the rule id in the exception, and a XML comment mentioning the BR id (bilingual). / Revisar el código.
3. Check tests: at least one test per rule, named after the behavior, with a comment `// BR-xx`. / Revisar tests.
4. If the spec changes, update `private/faro-spec.txt`, `private/faro-spec.pdf` and its artifact together (see `private/SYNC.md`), and anything in the repo that depends on it. If spec and code disagree or the spec is ambiguous: fix one side, tell Patricio, and add or update a row in `docs/domain-notes.md` (bilingual). / Si hay discrepancia, ajustar, avisar y anotar en `docs/domain-notes.md`.
5. If it changes the architecture, add an ADR in `docs/adr/` (bilingual). / Si cambia la arquitectura, ADR.
