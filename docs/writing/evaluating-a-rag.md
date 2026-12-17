# What I learned evaluating a RAG assistant / Qué aprendí evaluando un asistente RAG

Status: current

**EN:** Draft for a public post (roadmap step 19). Written from `docs/ai.md`; every number is there. Patricio reviews, edits in his own voice and decides where to publish. The Spanish summary is at the end.
**ES:** Borrador para un texto público. Patricio lo revisa, lo ajusta con su voz y decide dónde publicar. Resumen en español al final.

---

## What I learned evaluating a RAG assistant

I built a support assistant for a fictional coworking SaaS: it answers questions about each tenant's policies, cites its sources and can call one read-only tool. Then I tried to prove it works. These are the lessons that cost me the most.

### 1. A deterministic fake tests the pipeline, not the language

My first evaluation ran against a fake model that answers by extracting text. It was green and fast, and it ran in CI. Then a case failed only because the fake matches whole words ("cobran" is not "cobra"). The lesson: the fake validates wiring (retrieval, filters, citations). Only a real model run tells you about answer quality. I kept both: the fake in every build, the real run recorded.

### 2. Validate the dataset, not only the model

In the first real run a correct answer failed. My case said the answer must not contain "0%", and "100%" contains it. The test was wrong, not the model. Now every case is read as suspect when it fails.

### 3. A judge is a model too: measure it

I used an LLM judge with two criteria (faithful, answers the question) and checked it against 24 labels I wrote by hand. It agreed 87.5% of the time (21 of 24); I required at least 85%. I also planted a bug in a judge (it approves any long answer) and made the suite fail if that judge was not caught. Another failure: the judge called right answers unfaithful because it saw a poisoned fragment that the assistant had already quarantined. A judge must see exactly what the assistant saw.

### 4. Make a worse prompt break the build, without a model in CI

CI has no GPU. I record a real run (40 cases, local `gemma4:12b`) with a hash of the prompts, the dataset and the labels. CI re-judges the recording and requires 85%. If anyone changes a prompt, the hash no longer matches and the build fails until the real run is repeated. The first real run scored 77.5% and the gate stopped the build, as designed. After three fixes it scored 95% (38 of 40).

### 5. Thinking tokens eat your budget

A limit of 600 output tokens cut a local reasoning model before it wrote the JSON: empty answer, "I don't know" in Compose, unit tests green. The limit is now 2000 and a test pins it. Also: the model did not know today's date, so "tomorrow" never became a tool argument. I now send the date with every question.

### 6. Citations must be checked, not trusted

Every source in an answer has to be a chunk that was really retrieved, or the tool that really ran. Otherwise the answer becomes "I don't know". This does not prove the text is honest (a model can obey an injected instruction and still cite a real chunk). I documented that as not covered.

### What the numbers look like

Local 12B model on one consumer GPU: p50 11 s, p95 25 s, about 555 tokens in and 576 out per question, cost per query 0. Two cases still fail for real, and I kept them in the report instead of removing them.

### What I would do next

Run the same recording against a paid model with a spending cap, and compare cost and quality per provider. I did not, because I had no key and wanted zero spend.

---

**ES (resumen):** seis lecciones: un doble determinista prueba el cableado, no el idioma; validar el dataset; medir al juez contra etiquetas humanas; grabar una corrida real con hash para que un prompt peor rompa el build sin modelo en CI; los tokens de razonamiento consumen el límite; las citas se verifican. Números: 40 casos, 95 % (38/40), juez 87,5 %, p95 25 s, costo 0 con modelo local.
