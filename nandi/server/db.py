import os
from contextlib import contextmanager
from pathlib import Path

from psycopg.rows import dict_row
from psycopg_pool import ConnectionPool

pool: ConnectionPool | None = None


def open_pool():
    global pool
    pool = ConnectionPool(os.environ["DATABASE_URL"], min_size=1, max_size=10, open=True,
                          kwargs=dict(row_factory=dict_row))
    with tx() as c:
        c.execute("SELECT pg_advisory_xact_lock(726354)")
        c.execute(Path(__file__).with_name("schema.sql").read_text())
        # Upload hua par bheja nahi gaya, ya delete hui chat ka media
        c.execute("""DELETE FROM media d WHERE created_at < now() - interval '1 day'
                     AND NOT EXISTS (SELECT 1 FROM messages WHERE media_id = d.id)
                     AND NOT EXISTS (SELECT 1 FROM users WHERE avatar = d.id)
                     AND NOT EXISTS (SELECT 1 FROM chats WHERE avatar = d.id)""")


@contextmanager
def tx():
    with pool.connection() as c, c.transaction():
        yield c
