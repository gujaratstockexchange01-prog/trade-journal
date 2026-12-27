"""Khaali test database chahiye: TEST_ADMIN_URL=postgresql://postgres@.../journal_test"""
import os

import psycopg
import pytest
from fastapi.testclient import TestClient
from psycopg.conninfo import make_conninfo

ADMIN = os.environ.get("TEST_ADMIN_URL")
if ADMIN:
    os.environ.update(ADMIN_DATABASE_URL=ADMIN, APP_DB_PASSWORD="test-only", COOKIE_SECURE="0",
                      DATABASE_URL=make_conninfo(ADMIN, user="journal_app", password="test-only"))
H = {"X-Journal": "1"}


@pytest.fixture(scope="session")
def server():
    if not ADMIN:
        pytest.skip("TEST_ADMIN_URL set nahi hai")
    from app import db, main
    with psycopg.connect(ADMIN) as c:
        assert c.info.dbname.endswith("_test"), "sirf _test database"
        c.execute("DROP SCHEMA public CASCADE; CREATE SCHEMA public; GRANT USAGE ON SCHEMA public TO public")
    db.migrate()
    with TestClient(main.app) as c:
        yield c


@pytest.fixture
def user(server):
    from app import main
    main._tries.clear()
    n = [0]
    def make():
        n[0] += 1
        c = TestClient(main.app, headers=H); c.email = f"{os.urandom(5).hex()}@example.com"
        r = c.post("/signup", json=dict(email=c.email, password="longpassword", adult=True, consent=True))
        assert r.status_code == 200, r.text
        import re
        c.aid = re.search(r'data-account="([^"]+)"', c.get("/import").text)[1]
        return c
    return make
