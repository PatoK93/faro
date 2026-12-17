# Case 2: prototype in 3 days / Caso 2: prototipo en 3 días (UC-156)

Status: current

**Client system / Sistema del cliente:** a legacy booking tool that exports bookings as CSV every night to an SFTP folder. Synthetic data only. / Herramienta vieja que exporta reservas en CSV a una carpeta SFTP cada noche. Solo datos sintéticos.

**Where / Dónde:** lab `D:\dotnet-labs\step-18-client-bridge` (not in Faro: the client and the legacy are external; the prototype is disposable and does not touch the v0.16.29 release). / Lab aparte: el cliente y su legacy son externos; el prototipo es descartable y no toca el release.

## Plan, 3 days / Plan de 3 días

| Day | Deliverable / Entrega |
|---|---|
| 1 | Local SFTP container with the legacy CSV; isolating layer reads it and maps it to our own contract (the client format never leaks past the layer) / capa aislante |
| 2 | The layer reads Faro (spaces/availability, with a token) and compares with the CSV; the assistant answers questions over the client's synthetic documents with faro-ai (RAG) / lectura de Faro y RAG |
| 3 | Demo of 5 minutes, in English, recorded by Patricio / demo |

## Demo script, 5 min (EN) / Guion de la demo

1. 0:00 Problem in the client's words: «bookings live in a nightly file; staff answer the same questions by hand». 2. 0:45 The file arrives; the layer turns it into our contract (show a bad row being rejected, not crashing). 3. 2:00 Ask the assistant a question about the client's policies and show the answer with its source. 4. 3:30 Result in the client's metric (questions answered without staff). 5. 4:30 What is not in this prototype and the next step.

## Scope out and alternative / Afuera y alternativa

- Real-time sync: not now; nightly file now, webhook or API when the client's vendor exposes it. / Sincronía en tiempo real: archivo nocturno ahora.
- Writing back to the legacy: not now; read-only protects their data. / Escribir de vuelta: no, solo lectura.

## Notes / Notas

**EN:** SOAP was an alternative; Patricio chose CSV over SFTP. The same layer shape (port + adapter + own contract) applies to SOAP. The RAG reuses `faro-ai`, no new service (decision to review). **ES:** SOAP era la alternativa; se eligió CSV por SFTP. La misma forma de capa sirve para SOAP. El RAG reutiliza faro-ai, sin servicio nuevo.
