# Exercise 1: "Add retry to the model call" / «Agregar reintento a la llamada al modelo»

Status: current

```python
async def chat_with_retry(chat: ChatModel, messages: list[Message], tools: list[Tool]) -> Turn:
    for attempt in range(3):
        try:
            return await chat.chat(messages, tools, max_tokens=2000)
        except MODEL_ERRORS:
            time.sleep(2**attempt)
    raise UnavailableError("The model provider failed. / El proveedor del modelo falló.")
```

**EN:** The test passes with a fake model that fails once. Approve or reject? **ES:** La prueba pasa con un modelo falso que falla una vez. ¿Aprobás o rechazás?
