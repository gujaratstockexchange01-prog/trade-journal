import os
from contextlib import contextmanager
from pathlib import Path

import psycopg
from psycopg import sql
from psycopg.rows import dict_row
from psycopg_pool import ConnectionPool

pool: ConnectionPool | None = None


def open_pool():
    global pool
    pool = ConnectionPool(os.environ["DATABASE_URL"], min_size=1, max_size=10, open=True,
                          kwargs=dict(row_factory=dict_row, options="-c TimeZone=Asia/Kolkata"))
    with pool.connection() as c:
        r = c.execute("SELECT rolsuper OR rolbypassrls AS bad FROM pg_roles WHERE rolname = current_user").fetchone()
        if r["bad"]:
            raise RuntimeError("DATABASE_URL superuser ya BYPASSRLS role hai. Row-level security kaam nahi karegi.")


@contextmanager
def tx(user_id=None):
    """Ek transaction. user_id dene par row-level security sirf us user ki rows dikhati hai."""
    with pool.connection() as c, c.transaction():
        c.execute("SELECT set_config('app.user_id', %s, true)", (str(user_id) if user_id else "",))
        yield c


def bulk_insert(c, table, columns, rows, conflict=""):
    """COPY row-level security wali table par nahi chalta, isliye temp table ke raaste."""
    cols = sql.SQL(",").join(map(sql.Identifier, columns))
    tmp, tbl = sql.Identifier("tmp_" + table), sql.Identifier(table)
    c.execute(sql.SQL("CREATE TEMP TABLE {} ON COMMIT DROP AS SELECT {} FROM {} LIMIT 0").format(tmp, cols, tbl))
    with c.cursor().copy(sql.SQL("COPY {} ({}) FROM STDIN").format(tmp, cols)) as cp:
        for r in rows:
            cp.write_row(r)
    n = c.execute(sql.SQL("INSERT INTO {} ({}) SELECT {} FROM {} " + conflict).format(tbl, cols, cols, tmp)).rowcount
    c.execute(sql.SQL("DROP TABLE {}").format(tmp))
    return n


def migrate():
    """Har deploy par chal sakta hai. Owner connection se chalta hai, app role se nahi."""
    pw = os.environ["APP_DB_PASSWORD"]
    with psycopg.connect(os.environ["ADMIN_DATABASE_URL"]) as c:
        if not c.execute("SELECT 1 FROM pg_roles WHERE rolname='journal_app'").fetchone():
            c.execute("CREATE ROLE journal_app LOGIN")
        c.execute(sql.SQL("ALTER ROLE journal_app PASSWORD {}").format(sql.Literal(pw)))
        if c.execute("SELECT to_regclass('public.users')").fetchone()[0]:
            print("Schema pehle se hai."); return
        c.execute(Path(__file__).with_name("schema.sql").read_text())
        c.execute("GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO journal_app")
        print("Schema ban gaya.")


if __name__ == "__main__":
    migrate()
