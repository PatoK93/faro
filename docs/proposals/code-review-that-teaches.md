# Code review that teaches / Revisión de código que enseña

Status: current

**EN:** Mentoring in 5 habits (step 25, UC-207). A review is a short lesson, not a verdict.
**ES:** Mentoría en 5 hábitos. Una revisión es una lección corta, no un veredicto.

1. **EN:** Say the why, not only the what: "this query runs once per row, so 200 rows are 200 round trips" beats "use Include". **ES:** decir el porqué.
2. **EN:** Label comments: `blocker` (must fix), `suggestion` (my taste), `question` (I may be wrong), `praise` (keep doing this). **ES:** etiquetar los comentarios.
3. **EN:** Ask before telling: "what happens if Redis is down here?" lets the author find it, and they remember it. **ES:** preguntar antes de decir.
4. **EN:** Link the rule: a BR, an ADR or a test, never "because I say so". **ES:** enlazar la regla.
5. **EN:** Review small: past ~400 changed lines ask to split; a big diff gets a skim, not a review. **ES:** revisar cosas chicas.

**EN:** For an AI-written diff (`docs/testing-ai-generated.md`) add one question: "which test fails if this line is wrong?". **ES:** para un diff escrito por IA, una pregunta más: «¿qué test falla si esta línea está mal?».
