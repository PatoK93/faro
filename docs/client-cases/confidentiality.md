# Confidentiality when working for clients / Confidencialidad al trabajar para clientes

Status: current

**EN:** Step 18 (gaps). Practical rules, not legal advice: the real terms are in the contract and the NDA of each client; when in doubt, ask the client in writing (premise 21). Faro itself is fictional with synthetic data, so nothing here is a real client.
**ES:** Paso 18 (gaps). Reglas prácticas, no asesoramiento legal: los términos reales están en el contrato y el NDA de cada cliente; ante la duda, preguntar por escrito.

| Situation / Situación | Do / Hacer | Do not / No hacer |
|---|---|---|
| Client data / Datos del cliente | Work with fake or masked samples; ask for the minimum; delete after the engagement as agreed / Muestras falsas o enmascaradas; lo mínimo | Paste real data into an AI tool, a public repo, a ticket or chat / Pegar datos reales en una IA, repo público o chat |
| AI tools / Herramientas de IA | Check the client's policy first; use a local or approved model for anything sensitive / Ver primero la política del cliente | Send code, names or numbers to a model the contract does not allow / Mandar a un modelo no permitido |
| Credentials / Credenciales | Use the client's secret store, least privilege, expiry dates; report any exposure within the hour / Gestor del cliente, mínimo privilegio | Keep them in notes, screenshots or your repo / Guardarlas en notas o capturas |
| Portfolio and posts / Portafolio y publicaciones | Rebuild a fictional case (like Faro); ask permission and anonymize if you must mention the client / Reconstruir un caso ficticio | Name the client, show screens, metrics or architecture without written OK / Nombrar al cliente sin OK escrito |
| Several clients / Varios clientes | Separate folders, accounts and machines' profiles; never reuse one client's code or data for another without clearance / Separar carpetas y cuentas | Mix repositories or tokens / Mezclar repos o tokens |
| Incidents / Incidentes | Say so fast, with facts; follow `postmortem-client-language.md` / Avisar rápido y con hechos | Hide it, or blame a person / Esconderlo o culpar a una persona |

**EN:** What belongs to whom: code you write for a client usually belongs to the client (check the contract); your general knowledge and your own tools stay yours. Keep your own reusable pieces in your own repos, built without client material.
**ES:** El código que escribís para un cliente suele ser del cliente (ver contrato); tu conocimiento general y tus herramientas son tuyas, hechas sin material del cliente.
