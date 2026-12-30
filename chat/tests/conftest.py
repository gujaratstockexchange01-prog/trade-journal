"""Khaali test database chahiye: TEST_ADMIN_URL=postgresql://postgres@.../chat_test"""
import os

import psycopg
import pytest
from fastapi.testclient import TestClient
from psycopg.conninfo import make_conninfo

from . import fake_claude

ADMIN = os.environ.get("TEST_ADMIN_URL")
os.environ.update(ANTHROPIC_API_KEY="nakli", ANTHROPIC_BASE_URL=fake_claude.start(), COOKIE_SECURE="0")
if ADMIN:
    os.environ.update(ADMIN_DATABASE_URL=ADMIN, APP_DB_PASSWORD="test-only",
                      DATABASE_URL=make_conninfo(ADMIN, user="chat_app", password="test-only"))
DEFAULT = dict(fake_claude.state)


@pytest.fixture(scope="session")
def server():
    if not ADMIN:
        pytest.skip("TEST_ADMIN_URL set nahi hai")
    from chat import db, main
    with psycopg.connect(ADMIN) as c:
        assert c.info.dbname.endswith("_test"), "sirf _test database"
        c.execute("DROP SCHEMA public CASCADE; CREATE SCHEMA public; GRANT USAGE ON SCHEMA public TO public")
    db.migrate()
    with TestClient(main.app, headers={"X-Chat": "1"}) as c:
        yield c


@pytest.fixture
def user(server):
    from chat import db, main
    main._tries.clear(); fake_claude.seen.clear(); fake_claude.state.update(DEFAULT)
    with db.tx() as c:
        c.execute("DELETE FROM usage")

    def make():
        # Wahi client dobara: async Claude client ek hi event loop me chalna chahiye.
        email = f"{os.urandom(5).hex()}@example.com"
        server.cookies.clear()
        r = server.post("/signup", json=dict(email=email, password="longpassword", adult=True))
        assert r.status_code == 200, r.text
        sid = server.cookies["sid"]; server.cookies.clear()
        return Who(server, sid, email)
    return make


class Who:
    def __init__(self, c, sid, email):
        self.c, self.h, self.email = c, {"Cookie": f"sid={sid}"}, email

    def __getattr__(self, method):
        return lambda path, **k: getattr(self.c, method)(path, headers=self.h, **k)

    def ask(self, text, chat_id=None):
        import json
        r = self.c.post("/api/ask", json=dict(text=text, chat_id=chat_id), headers=self.h)
        return r, [json.loads(x) for x in r.text.splitlines()] if r.status_code == 200 else None
