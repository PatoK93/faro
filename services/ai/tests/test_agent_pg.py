"""UC-135, NFR-72 with a real PostgreSQL: the checkpoint survives a restart (a second pool and a second service instance share only the database). Needs FARO_AI_TEST_PG; skipped otherwise.
Con PostgreSQL real: el punto de control sobrevive a un reinicio."""

import os

import pytest
from langgraph.checkpoint.postgres.aio import AsyncPostgresSaver
from psycopg.rows import dict_row
from psycopg_pool import AsyncConnectionPool

from conftest import NIDO, TODAY, FakeGateway, make_agent

pytestmark = pytest.mark.integration
DSN = os.environ.get("FARO_AI_TEST_PG", "")


async def saver() -> tuple[AsyncConnectionPool, AsyncPostgresSaver]:
    pool = AsyncConnectionPool(DSN, kwargs={"autocommit": True, "prepare_threshold": 0, "row_factory": dict_row}, open=False)
    await pool.open()
    s = AsyncPostgresSaver(pool)  # type: ignore[arg-type]
    await s.setup()
    return pool, s


@pytest.mark.skipif(not DSN, reason="FARO_AI_TEST_PG not set")
async def test_a_paused_thread_is_resumed_by_another_instance_and_books_once() -> None:
    gw = FakeGateway()
    pool1, s1 = await saver()
    first = await make_agent(gw, saver=s1).start(NIDO, "u1", None, "Reservá una sala para 2 personas el 2026-12-08 a las 09:00 por una hora", TODAY)
    await pool1.close()  # "the service restarts" / «el servicio se reinicia»

    pool2, s2 = await saver()
    try:
        done = await make_agent(gw, saver=s2).decide(NIDO, "u1", None, first.thread_id, approve=True)
        assert done.booking is not None
        assert len(gw.bookings) == 1
    finally:
        await pool2.close()
