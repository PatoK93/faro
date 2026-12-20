"""Vector store of chunks, always filtered by tenant (UC-121, NFR-57). PostgreSQL + pgvector (cosine, HNSW) or in memory for tests.
Hybrid search (gaps step 15, UC-234): with the question's text, the store also runs a full-text search and fuses both rankings with
Reciprocal Rank Fusion (score = sum of 1 / (60 + rank)): a chunk found by both lists goes first, and an exact term (a room name, a code)
that the embedding misses still gets in. Without text it is the plain vector search of before.
Almacén vectorial de fragmentos, siempre filtrado por tenant. PostgreSQL + pgvector (coseno, HNSW) o en memoria para tests.
Búsqueda híbrida (gaps paso 15, UC-234): con el texto de la pregunta también corre una búsqueda de texto completo y fusiona los dos rankings
con Reciprocal Rank Fusion: lo que aparece en las dos listas va primero, y un término exacto que el embedding no ve igual entra. Sin texto
es la búsqueda vectorial de antes."""

import math
from collections.abc import Sequence
from typing import Protocol
from uuid import UUID

import psycopg
from pgvector import Vector
from pgvector.psycopg import register_vector_async
from psycopg_pool import AsyncConnectionPool

from faro_ai.embeddings import words
from faro_ai.models import Chunk, Retrieved

Item = tuple[Chunk, list[float] | None]
RRF_K = 60  # the constant of the original RRF paper (Cormack et al., 2009) / la constante del paper original
CANDIDATES = 20  # per list before fusing / por lista antes de fusionar


class PolicyStore(Protocol):
    async def existing_hashes(self, tenant_id: str) -> set[str]: ...

    async def sync(self, tenant_id: str, items: Sequence[Item]) -> tuple[int, int]:
        """Replace the tenant's chunks with these; None embedding = already stored. Returns (added, removed). / Reemplaza los fragmentos del tenant; embedding None = ya guardado."""
        ...

    async def search(self, tenant_id: str, query: list[float], k: int, text: str = "") -> list[Retrieved]: ...

    async def ping(self) -> None: ...


class InMemoryStore:
    def __init__(self) -> None:
        self._rows: dict[str, dict[str, tuple[Chunk, list[float]]]] = {}

    async def existing_hashes(self, tenant_id: str) -> set[str]:
        return set(self._rows.get(tenant_id, {}))

    async def sync(self, tenant_id: str, items: Sequence[Item]) -> tuple[int, int]:
        rows = self._rows.setdefault(tenant_id, {})
        wanted = {c.hash for c, _ in items}
        removed = [h for h in rows if h not in wanted]
        for h in removed:
            del rows[h]
        added = 0
        for chunk, vector in items:
            if vector is not None and chunk.hash not in rows:
                rows[chunk.hash] = (chunk, vector)
                added += 1
        return added, len(removed)

    async def search(self, tenant_id: str, query: list[float], k: int, text: str = "") -> list[Retrieved]:
        rows = list(self._rows.get(tenant_id, {}).values())
        by_vector = sorted(rows, key=lambda row: -_cosine(query, row[1]))[:CANDIDATES]
        terms = set(words(text))
        # Same idea as Postgres' OR query: more distinct question terms in the chunk ranks higher; no term, no hit. / Más términos distintos de la pregunta, más arriba.
        hits = [(len(terms & set(words(c.text))), c) for c, _ in rows] if terms else []
        by_text = [c for n, c in sorted(hits, key=lambda h: -h[0]) if n > 0][:CANDIDATES]
        fused = rrf([[c.hash for c, _ in by_vector], [c.hash for c in by_text]])
        lookup = {c.hash: (c, v) for c, v in rows}
        keyword = {c.hash for c in by_text}
        found = [(lookup[h][0], lookup[h][1], h in keyword) for h in fused[:k]]
        return [Retrieved(c.source, c.ordinal, c.text, _cosine(query, v), kw) for c, v, kw in found]

    async def ping(self) -> None:
        return None


def rrf(rankings: Sequence[Sequence[str]]) -> list[str]:
    """Reciprocal Rank Fusion: ids ordered by the sum of 1 / (RRF_K + rank) over the lists they appear in (rank from 1). / Ids ordenados por la suma de 1 / (RRF_K + puesto)."""
    score: dict[str, float] = {}
    for ranking in rankings:
        for rank, item in enumerate(ranking, start=1):
            score[item] = score.get(item, 0.0) + 1.0 / (RRF_K + rank)
    return sorted(score, key=lambda i: -score[i])


def _cosine(a: list[float], b: list[float]) -> float:
    dot = sum(x * y for x, y in zip(a, b, strict=True))
    na = math.sqrt(sum(x * x for x in a))
    nb = math.sqrt(sum(y * y for y in b))
    return dot / (na * nb) if na and nb else 0.0


class PgVectorStore:
    """A separate database from SQL Server on purpose: Faro's relational model does not change. / Base aparte de SQL Server a propósito."""

    def __init__(self, pool: AsyncConnectionPool) -> None:
        self._pool = pool

    @classmethod
    async def create(cls, dsn: str, dimensions: int) -> PgVectorStore:
        # The extension must exist before the pool registers the vector type on its connections. / La extensión debe existir antes de registrar el tipo.
        async with await psycopg.AsyncConnection.connect(dsn, autocommit=True) as conn:
            await conn.execute("CREATE EXTENSION IF NOT EXISTS vector")
            # The dimension is a validated int from settings, never user input. / La dimensión es un int validado de la configuración.
            await conn.execute(
                f"""CREATE TABLE IF NOT EXISTS policy_chunks (
                    id bigserial PRIMARY KEY, tenant_id uuid NOT NULL, source text NOT NULL, ordinal int NOT NULL,
                    text text NOT NULL, hash text NOT NULL, embedding vector({int(dimensions)}) NOT NULL, UNIQUE (tenant_id, hash))"""
            )
            await conn.execute("CREATE INDEX IF NOT EXISTS ix_policy_chunks_embedding ON policy_chunks USING hnsw (embedding vector_cosine_ops)")
            await conn.execute("CREATE INDEX IF NOT EXISTS ix_policy_chunks_tenant ON policy_chunks (tenant_id)")
            # Full-text column for the hybrid search (UC-234), computed by Postgres with the Spanish dictionary (stemming, stop words). / Columna de texto completo.
            await conn.execute("ALTER TABLE policy_chunks ADD COLUMN IF NOT EXISTS tsv tsvector GENERATED ALWAYS AS (to_tsvector('spanish', text)) STORED")
            await conn.execute("CREATE INDEX IF NOT EXISTS ix_policy_chunks_tsv ON policy_chunks USING gin (tsv)")
        pool = AsyncConnectionPool(dsn, min_size=1, max_size=10, configure=register_vector_async, open=False)
        await pool.open(wait=True)
        return cls(pool)

    async def close(self) -> None:
        await self._pool.close()

    async def ping(self) -> None:
        async with self._pool.connection() as conn:
            await conn.execute("SELECT 1")

    async def existing_hashes(self, tenant_id: str) -> set[str]:
        async with self._pool.connection() as conn:
            cur = await conn.execute("SELECT hash FROM policy_chunks WHERE tenant_id = %s", (UUID(tenant_id),))
            return {row[0] for row in await cur.fetchall()}

    async def sync(self, tenant_id: str, items: Sequence[Item]) -> tuple[int, int]:
        tenant = UUID(tenant_id)
        wanted = [c.hash for c, _ in items]
        added = 0
        async with self._pool.connection() as conn, conn.transaction():
            cur = await conn.execute("DELETE FROM policy_chunks WHERE tenant_id = %s AND NOT (hash = ANY(%s::text[]))", (tenant, wanted))
            removed = cur.rowcount
            for chunk, vector in items:
                if vector is None:
                    continue  # already stored (same hash): no new embedding was computed / ya guardado
                cur = await conn.execute(
                    "INSERT INTO policy_chunks (tenant_id, source, ordinal, text, hash, embedding) VALUES (%s,%s,%s,%s,%s,%s) ON CONFLICT (tenant_id, hash) DO NOTHING",
                    (tenant, chunk.source, chunk.ordinal, chunk.text, chunk.hash, Vector(vector)),
                )
                added += cur.rowcount
        return added, removed

    async def search(self, tenant_id: str, query: list[float], k: int, text: str = "") -> list[Retrieved]:
        args = {"q": Vector(query), "t": UUID(tenant_id), "text": text, "n": CANDIDATES, "k": k, "rrf": RRF_K}
        async with self._pool.connection() as conn:
            # Two candidate lists, both filtered by tenant, fused with RRF in one query. The question becomes an OR of its stemmed terms
            # (plainto_tsquery joins them with AND, which a natural question almost never matches). An empty text gives an empty list.
            # Dos listas de candidatos, ambas filtradas por tenant, fusionadas con RRF en una consulta. La pregunta pasa a un OR de sus términos.
            cur = await conn.execute(
                """WITH v AS (
                     SELECT id, row_number() OVER (ORDER BY embedding <=> %(q)s) AS r FROM policy_chunks
                     WHERE tenant_id = %(t)s ORDER BY embedding <=> %(q)s LIMIT %(n)s),
                   tq AS (SELECT NULLIF(replace(plainto_tsquery('spanish', %(text)s)::text, '&', '|'), '')::tsquery AS q),
                   f AS (
                     SELECT c.id, row_number() OVER (ORDER BY ts_rank_cd(c.tsv, tq.q) DESC, c.id) AS r FROM policy_chunks c, tq
                     WHERE c.tenant_id = %(t)s AND tq.q IS NOT NULL AND c.tsv @@ tq.q ORDER BY ts_rank_cd(c.tsv, tq.q) DESC, c.id LIMIT %(n)s)
                   SELECT c.source, c.ordinal, c.text, 1 - (c.embedding <=> %(q)s) AS similarity, f.r IS NOT NULL AS keyword,
                          COALESCE(1.0 / (%(rrf)s + v.r), 0) + COALESCE(1.0 / (%(rrf)s + f.r), 0) AS score
                   FROM policy_chunks c LEFT JOIN v ON v.id = c.id LEFT JOIN f ON f.id = c.id
                   WHERE c.tenant_id = %(t)s AND (v.id IS NOT NULL OR f.id IS NOT NULL)
                   ORDER BY score DESC, similarity DESC LIMIT %(k)s""",
                args,
            )
            return [Retrieved(r[0], r[1], r[2], float(r[3]), bool(r[4])) for r in await cur.fetchall()]
