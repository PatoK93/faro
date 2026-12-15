"""PostgreSQL + pgvector for real (UC-121, NFR-57). Needs FARO_AI_TEST_PG, a DSN of a database with the pgvector extension available; skipped otherwise. / PostgreSQL + pgvector reales; se salta sin FARO_AI_TEST_PG."""

import os
import uuid

import pytest

from conftest import DOCS, NIDO
from faro_ai import chunker
from faro_ai.embeddings import FakeEmbedder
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
