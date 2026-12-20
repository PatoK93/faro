# Technical discovery and requirements for a forward-deployed engineer / Discovery técnico y requisitos para un ingeniero en el cliente

Status: current

**EN:** Step 18 (gaps). A checklist for the first calls with a client, before any code. The output is one page the client can confirm: problem, users, constraints, what "done" looks like, what is out. Practice cases: `case-1-discovery.md`.
**ES:** Paso 18 (gaps). Lista para las primeras llamadas con un cliente, antes de escribir código. La salida es una página que el cliente puede confirmar: problema, usuarios, restricciones, qué es «terminado» y qué queda afuera.

## 1. Questions in order / Preguntas en orden

| Block / Bloque | Ask / Preguntar |
|---|---|
| Problem / Problema | What happens today, how often, who suffers, what does it cost (hours, money, errors)? What did you already try? / ¿Qué pasa hoy, cada cuánto, a quién le duele, cuánto cuesta? |
| Users / Usuarios | Who uses it, how many, on what device, with what skill? Who decides and who pays (often different)? / ¿Quién lo usa, cuántos, en qué dispositivo? ¿Quién decide y quién paga? |
| Data / Datos | Where does the data live, who owns it, how dirty is it, is any personal or regulated? Can I see a **sample with fake values**? / ¿Dónde vive, quién es dueño, está sucio, hay datos personales? ¿Puedo ver una muestra falsa? |
| Systems / Sistemas | What must it connect to (APIs, files, a legacy system)? Who can give me access, and by when? / ¿Con qué se conecta y quién da acceso? |
| Constraints / Restricciones | Deadline and why, budget, security review, where it may run, who operates it afterwards. / Plazo y motivo, presupuesto, revisión de seguridad, dónde corre, quién lo opera después. |
| Success / Éxito | One measurable result ("support tickets about refunds drop 30 % in 2 months"). What would make you call it a failure? / Un resultado medible; qué sería un fracaso. |
| Scope / Alcance | What is explicitly **not** included? What can wait for a second phase? / Qué NO entra; qué espera a una segunda fase. |

## 2. Turning answers into requirements / De respuestas a requisitos

**EN:** Write each requirement as a testable sentence with an id: `R-03 When a booking is cancelled more than 24 h before, the member sees the refund amount.` Mark each as **must**, **should** or **later**, and name who confirmed it. Anything with no test is a wish: ask "how would we know it works?". Contradictions go back to the client as a question, not as a decision of yours (premise 21).
**ES:** Cada requisito es una frase probable con id, marcada must/should/later y con quién la confirmó. Sin prueba es un deseo: preguntar «¿cómo sabemos que funciona?». Las contradicciones vuelven al cliente como pregunta.

## 3. The no-with-alternative / El «no» con alternativa

**EN:** Never a bare no. Shape: what I understood you need → what I cannot do in this time or budget and why → two options (smaller scope now, or the full thing later with its cost) → my recommendation. Practice it with `faro-client-case`.
**ES:** Nunca un no solo: lo que entendí → lo que no puedo y por qué → dos opciones → mi recomendación.

## 4. One-page output / Salida de una página

Problem · users · success measure · must/should/later list · out of scope · risks and who owns each · next step with a date. Send it within 24 h and ask for a written yes. / Problema · usuarios · medida de éxito · lista · fuera de alcance · riesgos · próximo paso con fecha. Enviar en 24 h y pedir un sí por escrito.
