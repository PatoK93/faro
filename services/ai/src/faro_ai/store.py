"""Vector store of chunks, always filtered by tenant (UC-121, NFR-57). PostgreSQL + pgvector (cosine, HNSW) or in memory for tests.
Almacén vectorial de fragmentos, siempre filtrado por tenant. PostgreSQL + pgvector (coseno, HNSW) o en memoria para tests."""

import math
from collections.abc import Sequence
from typing import Protocol
from uuid import UUID

import psycopg
from pgvector import Vector
from pgvector.psycopg import register_vector_async
from psycopg_pool import AsyncConnectionPool

from faro_ai.models import Chunk, Retrieved

Item = tuple[Chunk, list[float] | None]


class PolicyStore(Protocol):
    async def existing_hashes(self, tenant_id: str) -> set[str]: ...

    async def sync(self, tenant_id: str, items: Sequence[Item]) -> tuple[int, int]:
        """Replace the tenant's chunks with these; None embedding = already stored. Returns (added, removed). / Reemplaza los fragmentos del tenant; embedding None = ya guardado."""
        ...

    async def search(self, tenant_id: str, query: list[float], k: int) -> list[Retrieved]: ...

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

    async def search(self, tenant_id: str, query: list[float], k: int) -> list[Retrieved]:
        scored = [Retrieved(c.source, c.ordinal, c.text, _cosine(query, v)) for c, v in self._rows.get(tenant_id, {}).values()]
        return sorted(scored, key=lambda r: -r.similarity)[:k]

    async def ping(self) -> None:
        return None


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

    async def search(self, tenant_id: str, query: list[float], k: int) -> list[Retrieved]:
        vector = Vector(query)
        async with self._pool.connection() as conn:
            cur = await conn.execute(
                "SELECT source, ordinal, text, 1 - (embedding <=> %s) AS similarity FROM policy_chunks WHERE tenant_id = %s ORDER BY embedding <=> %s LIMIT %s",
                (vector, UUID(tenant_id), vector, k),
            )
            return [Retrieved(r[0], r[1], r[2], float(r[3])) for r in await cur.fetchall()]
