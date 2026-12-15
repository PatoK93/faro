"""Embedding providers: a deterministic fake (tests, CI) and local Ollama (default). / Proveedores de embeddings: uno falso determinista y Ollama local."""

import math
import re
from typing import Protocol

import httpx

_STOP = frozenset(
    [
        "DE",
        "LA",
        "EL",
        "LOS",
        "LAS",
        "UN",
        "UNA",
        "EN",
        "Y",
        "O",
        "QUE",
        "SE",
        "ES",
        "POR",
        "PARA",
        "CON",
        "DEL",
        "AL",
        "MI",
        "CUAL",
        "CUÁL",
        "CUANTO",
        "CUÁNTO",
        "QUÉ",
        "COMO",
        "CÓMO",
    ]
)
_WORD = re.compile(r"[^\W_]+")


def words(text: str) -> list[str]:
    """Upper-cased words without one-letter tokens and Spanish stop words. / Palabras en mayúscula sin las de una letra ni las vacías."""
    return [w for w in _WORD.findall(text.upper()) if len(w) > 1 and w not in _STOP]


class Embedder(Protocol):
    async def embed(self, texts: list[str]) -> list[list[float]]: ...


class FakeEmbedder:
    """Hashed bag of words, normalized: words in common give similarity, so retrieval works without a model. / Bolsa de palabras con hash, normalizada."""

    def __init__(self, dimensions: int) -> None:
        self._dims = dimensions

    async def embed(self, texts: list[str]) -> list[list[float]]:
        return [self.vector(t) for t in texts]

    def vector(self, text: str) -> list[float]:
        v = [0.0] * self._dims
        for word in words(text):
            h = 2166136261  # FNV-1a: stable across runs (hash() is not) / estable entre corridas
            for ch in word:
                h = ((h ^ ord(ch)) * 16777619) & 0xFFFFFFFF
            v[h % self._dims] += 1.0
        norm = math.sqrt(sum(x * x for x in v))
        return [x / norm for x in v] if norm > 0 else v


class OllamaEmbedder:
    def __init__(self, client: httpx.AsyncClient, model: str) -> None:
        self._client = client
        self._model = model

    async def embed(self, texts: list[str]) -> list[list[float]]:
        response = await self._client.post("/api/embed", json={"model": self._model, "input": texts})
        response.raise_for_status()
        vectors: list[list[float]] = response.json()["embeddings"]
        return vectors
