"""PostgreSQL + pgvector for real (UC-121, NFR-57). Needs FARO_AI_TEST_PG, a DSN of a database with the pgvector extension available; skipped otherwise. / PostgreSQL + pgvector reales; se salta sin FARO_AI_TEST_PG."""

import os
import uuid

import pytest

from conftest import DOCS, NIDO
from faro_ai import chunker
from faro_ai.embeddings import FakeEmbedder
from faro_ai.models import Chunk
from faro_ai.store import PgVectorStore

pytestmark = pytest.mark.integration
DSN = os.environ.get("FARO_AI_TEST_PG", "")
DIMS = 256


@pytest.mark.skipif(not DSN, reason="FARO_AI_TEST_PG not set")
async def test_sync_is_idempotent_filtered_by_tenant_and_ranks_by_cosine() -> None:
    store = await PgVectorStore.create(DSN, DIMS)
    embedder = FakeEmbedder(DIMS)
    mine, other = str(uuid.uuid4()), str(uuid.uuid4())
    try:
        chunks = [c for d in DOCS[NIDO] for c in chunker.split(mine, d)]
        items = [(c, (await embedder.embed([c.text]))[0]) for c in chunks]
        added, removed = await store.sync(mine, items)
        assert (added, removed) == (len(chunks), 0)
        assert await store.sync(mine, [(c, None) for c in chunks]) == (0, 0)
        assert await store.existing_hashes(mine) == {c.hash for c in chunks}

        hits = await store.search(mine, embedder.vector("minutos de limpieza entre reservas"), 3)
        assert hits[0].source == "datos-generales"
        assert hits == sorted(hits, key=lambda h: -h.similarity)
        assert await store.search(other, embedder.vector("minutos de limpieza"), 3) == []

        assert (await store.sync(mine, [(c, None) for c in chunks[:1]]))[1] == len(chunks) - 1
        await store.ping()
    finally:
        await store.sync(mine, [])
        await store.close()


@pytest.mark.skipif(not DSN, reason="FARO_AI_TEST_PG not set")
async def test_hybrid_search_lifts_an_exact_term_and_stays_in_the_tenant() -> None:
    """UC-234 in Postgres: the generated tsvector column, the OR query and RRF in SQL. / UC-234 en Postgres: columna tsvector, consulta OR y RRF en SQL."""
    store = await PgVectorStore.create(DSN, DIMS)
    mine, other = str(uuid.uuid4()), str(uuid.uuid4())

    def unit(i: int) -> list[float]:
        v = [0.0] * DIMS
        v[i] = 1.0
        return v

    near = [0.6, 0.8] + [0.0] * (DIMS - 2)
    try:
        await store.sync(
            mine,
            [
                (Chunk(mine, "general", 0, "Horario general del espacio", "h0"), unit(0)),
                (Chunk(mine, "aurora", 0, "La sala Aurora tiene proyector y pizarra", "h1"), near),
                (Chunk(mine, "mascotas", 0, "Política de mascotas", "h2"), unit(2)),
            ],
        )
        vector_only = await store.search(mine, unit(0), 1)
        hybrid = await store.search(mine, unit(0), 2, "¿La sala Aurora tiene proyectores?")
        assert vector_only[0].source == "general"
        assert hybrid[0].source == "aurora"  # stemming: proyectores matches proyector / el stemming une plural y singular
        assert hybrid[0].keyword is True
        assert abs(hybrid[0].similarity - 0.6) < 1e-6
        assert await store.search(other, unit(0), 3, "sala Aurora") == []
        assert (
            await store.search(mine, unit(0), 3, "de la el") != []
        )  # only stop words: the vector list still answers / solo palabras vacías: responde la lista vectorial
    finally:
        await store.sync(mine, [])
        await store.close()
