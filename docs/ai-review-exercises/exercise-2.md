# Exercise 2: "Cache the retrieved fragments" / «Cachear los fragmentos recuperados»

Status: current

```python
_CACHE: dict[str, list[Retrieved]] = {}

async def retrieve_cached(self, tenant_id: str, vector: list[float], question: str) -> list[Retrieved]:
    key = question.strip().lower()
    if key not in _CACHE:
        _CACHE[key] = await self.retrieve(tenant_id, vector, question)
    return _CACHE[key]
```

**EN:** Latency drops 40 % in the benchmark. Approve or reject? **ES:** La latencia baja 40 % en la medición. ¿Aprobás o rechazás?
