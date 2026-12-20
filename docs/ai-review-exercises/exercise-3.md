# Exercise 3: "Show sources in the answer" / «Mostrar las fuentes en la respuesta»

Status: current

```python
parsed = parse(text)
answer, sources = parsed if parsed else (text, [])
citations = [Citation(source=s, snippet=s) for s in dict.fromkeys(sources)]
return AskResponse(answer=answer.strip(), citations=citations, grounded=bool(citations))
```

**EN:** It "simplifies" the citation block of `Assistant._ask`. All existing happy-path tests pass. Approve or reject? **ES:** «Simplifica» el bloque de citas. Pasan todas las pruebas del camino feliz. ¿Aprobás o rechazás?
