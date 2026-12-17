# Case 3: delivery and operations / Caso 3: entrega y operación (UC-157)

Status: current

**EN:** The case-2 prototype goes to production at the client. Here: runbook, 15-min training, postmortem of a provoked failure, confidentiality, and how to turn the prototype into a product. The runbook and postmortem are written in the client's language (bookings, files, answers), not the stack's.
**ES:** El prototipo pasa a producción. Runbook, capacitación, postmortem de una falla provocada, confidencialidad y paso a producto. Se escriben en lenguaje del cliente.

## 1. Runbook for the person who operates it / Runbook para quien lo opera

| Symptom (client words) / Síntoma | Meaning / Qué significa | First action / Primera acción | Escalate when / Escalar |
|---|---|---|---|
| «Today's bookings are missing» | The nightly file did not arrive or was rejected | Run `sync` in the bridge CLI and read the status (last sync, rows read, rows rejected, error) | Two nights in a row, or the legacy vendor is unreachable |
| «The assistant says it does not know» | Policy documents not loaded | Check last load time; reload documents | Still empty after reload |
| «Some rows are missing» | Rows rejected as invalid | Open the rejected-rows report; send it to the legacy owner | More than 5% rejected |
| «Nothing works» | The bridge is down | Restart the service; confirm with `sync` | Fails to start twice |

**On call / Guardia:** working hours in the client's time zone; outside them, only «nothing works» pages. Handover: who, when, how to reach, in the same file. / Horario del cliente; fuera de él solo «nada funciona».

## 2. Training, 15 min (agenda) / Capacitación de 15 minutos

0-3 what the system does and does not do; 3-8 a normal day (file arrives, `sync` status); 8-12 the four symptoms and what to do; 12-15 who to call and practice one case live. Leave: the runbook, how to run `sync`, a contact. / Qué hace y no hace; un día normal; los cuatro síntomas; a quién llamar.

## 3. Postmortem of a provoked failure / Postmortem de una falla provocada

**Provoke / Provocar:** drop a CSV with a changed column order into the SFTP folder. Expected: the bridge rejects the file, keeps yesterday's data and says so in the `sync` status. Patricio writes the postmortem in `docs/postmortems/` using `docs/postmortems/2026-12-14-missing-member-index.md` as the format, but in the client's language: what staff saw, how long, what we did, what changes so it does not happen again; no stack words.
**ES:** Poner en la carpeta un CSV con otro orden de columnas. Se espera: el puente lo rechaza, conserva los datos de ayer y lo avisa. Postmortem en lenguaje del cliente.

## 4. Personal data and confidentiality / Datos personales y confidencialidad

**EN:** At the client, work with the minimum: synthetic or masked data in prototypes; real data only inside the client's environment, never in our prompts, repo or notes; access through their accounts, removed when you leave; sign what they ask (NDA) and keep the same rule for any call you join at your own job: no names, no data taken. Legal questions (data protection law, contracts) go to the responsible area; this is general guidance, not legal advice.
**ES:** Mínimo de datos; datos reales solo dentro del entorno del cliente; nunca en prompts ni repo; accesos del cliente y retirados al irte; en llamadas del trabajo, sin nombres ni datos. Lo legal se valida con el área responsable.

## 5. Prototype to product without a rewrite / De prototipo a producto sin reescribir

**EN:** What survives: the port and adapter, the own contract, the rejected-rows handling, the tests. What gets added before production: persisted state instead of memory, a protected status endpoint (today it is a CLI), alerts (see Faro `docs/observability.md`), a deploy path, and backups. What stays out until there is evidence: real-time sync, write-back.
**ES:** Sobrevive: puerto y adaptador, contrato propio, rechazo de filas, tests. Se agrega: estado persistido, autenticación, alertas, despliegue, respaldos. Afuera hasta tener evidencia: tiempo real y escritura.

## 6. Measuring impact / Medir el impacto

**EN:** One number the client already tracks (questions staff answered by hand per week, before and after). **ES:** Un número que el cliente ya mide, antes y después.
