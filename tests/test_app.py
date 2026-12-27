import io
import re
import zipfile
from pathlib import Path

import psycopg
import pytest

from app import db, importer
from tests.conftest import ADMIN

SAMPLES = Path(__file__).parent.parent / "samples"
EQ, FO = (SAMPLES / "sample-eq.csv").read_bytes(), (SAMPLES / "sample-fo.csv").read_bytes()
HEAD = "symbol,trade_date,exchange,segment,trade_type,quantity,price,trade_id,order_id,order_execution_time\n"
ROW = "ABC,2026-01-05,NSE,EQ,buy,10,100,0012,34,2026-01-05T10:00:00\n"


def up(c, data, path="/imports"):
    r = c.post(path, content=data); assert r.status_code == 200, r.text; return r.json()


def count(table, email=None):
    with psycopg.connect(ADMIN) as c:
        return c.execute(f"SELECT count(*) FROM {table}" + (" WHERE user_id=(SELECT id FROM users WHERE email=%s)" if email else ""),
                         (email,) if email else None).fetchone()[0]


# --- parser ---
def test_missing_column_is_named():
    with pytest.raises(importer.ImportError_, match="order_execution_time"):
        importer.parse(HEAD.replace(",order_execution_time", "").encode())


def test_alias_order_bom_and_leading_zero():
    p = importer.parse(("\ufeffTradingSymbol ," + HEAD[7:] + ROW).encode())
    assert p.rows[0][0] == "ABC" and p.rows[0][10] == "0012"


@pytest.mark.parametrize("old,new,why", [
    (",10,", ",0,", "quantity"), (",10,", ",NaN,", "quantity"), ("buy", "hold", "trade_type"), (",EQ,", ",MF,", "segment"),
    ("0012", "1.2E+15", "Excel"), ("T10:00:00", "", "time"), ("2026-01-05T", "2026-01-06T", "alag din")])
def test_bad_rows_rejected(old, new, why):
    p = importer.parse((HEAD + ROW.replace(old, new)).encode())
    assert not p.rows and why in p.rejects[0][1]


@pytest.mark.parametrize("data", [b"", b"PK\x03\x04\xff\xfe", HEAD.encode()])
def test_bad_files(data):
    with pytest.raises(importer.ImportError_): importer.parse(data)


# --- app ---
def test_import_twice_adds_nothing(user):
    c = user()
    pre = up(c, EQ, "/imports/preview"); assert pre["added"] > 500 and count("fills", c.email) == 0
    assert up(c, EQ)["added"] == pre["added"]
    again = up(c, EQ); assert again["added"] == 0 and again["duplicate"] == pre["added"]


def test_sample_patterns_and_no_symbol_in_findings(user):
    c = user(); up(c, EQ); up(c, FO)
    r = c.get(f"/accounts/{c.aid}/findings")
    v = {(x["detector"], x["scope"]): x["verdict"] for x in r.json()}
    assert v["size_up_after_loss", "all"] == v["fast_reentry_after_loss", "all"] == "pattern"
    assert "DEMO" not in r.text and "DEMO" not in c.get("/").text
    for p in ("/", "/trades", "/trades?finding=size_up_after_loss", "/import", "/settings", "/privacy"):
        assert c.get(p).status_code == 200, p


def test_opening_position_fixes_unmatched(user):
    c = user(); up(c, EQ); url = f"/accounts/{c.aid}/episodes?status=unmatched"
    assert [e["symbol"] for e in c.get(url).json()] == ["DEMOHOLD"]
    r = c.put(f"/accounts/{c.aid}/opening-positions", json=[dict(symbol="demohold", exchange="NSE", segment="EQ", signed_qty=10, avg_price=200)])
    assert r.status_code == 200 and c.get(url).json() == []
    assert c.put(f"/accounts/{c.aid}/opening-positions", json=[dict(symbol="A", exchange="NSE", segment="EQ", signed_qty=-1, avg_price=2)]).status_code == 422


def test_expired_value_exclude_and_note_survive_reimport(user):
    c = user(); up(c, FO)
    e, = c.get(f"/accounts/{c.aid}/episodes?status=expired_unpriced").json(); u = f"/episodes/{e['episode_key']}/annotation"
    assert c.patch(u, json=dict(final_price="0", note="<script>x", tags=["FOMO"])).status_code == 200
    up(c, EQ)
    closed = []
    for p in range(1, 30): closed += c.get(f"/accounts/{c.aid}/episodes?status=closed&page={p}").json()
    got = next(x for x in closed if x["episode_key"] == e["episode_key"])
    assert float(got["gross_pnl"]) == -600 and got["note"] == "<script>x"
    assert "<script>x" not in "".join(c.get(f"/trades?page_no={p}").text for p in range(1, 30))
    assert c.patch(u, json=dict(tags=["nope"])).status_code == 422


def test_users_are_isolated(user):
    a, b = user(), user(); up(a, EQ)
    key = a.get(f"/accounts/{a.aid}/episodes").json()[0]["episode_key"]
    iid = re.search(r"/imports/([0-9a-f-]{36})", a.get("/import").text)[1]
    assert b.get(f"/accounts/{a.aid}/findings").status_code == 404
    assert b.get(f"/accounts/{a.aid}/episodes").status_code == 404
    assert b.put(f"/accounts/{a.aid}/opening-positions", json=[]).status_code == 404
    assert b.patch(f"/episodes/{key}/annotation", json={}).status_code == 404
    assert b.delete(f"/imports/{iid}").status_code == 404
    with psycopg.connect(ADMIN) as c: bid = c.execute("SELECT id FROM users WHERE email=%s", (b.email,)).fetchone()[0]
    with db.tx(bid) as c:
        for t in ("fills", "episodes", "findings", "imports", "analysis_runs"):
            assert c.execute(f"SELECT count(*) AS n FROM {t}").fetchone()["n"] == 0
    with db.tx() as c: assert c.execute("SELECT count(*) AS n FROM fills").fetchone()["n"] == 0


def test_consent_withdrawal(user):
    c = user(); up(c, EQ); c.post("/me/consent", json=dict(granted=False))
    assert count("findings", c.email) == 0 and c.post("/imports", content=EQ).status_code == 403
    assert c.get("/me/export").status_code == 200
    c.post("/me/consent", json=dict(granted=True)); assert count("findings", c.email) > 0


def test_export_escapes_formulas(user):
    c = user(); up(c, (HEAD + ROW.replace("ABC", "=1+1")).encode())
    z = zipfile.ZipFile(io.BytesIO(c.get("/me/export").content))
    assert "'=1+1" in z.read("fills.csv").decode()


def test_delete_import_and_account(user):
    c = user(); up(c, EQ); up(c, FO)
    for i in set(re.findall(r"/imports/([0-9a-f-]{36})", c.get("/import").text)): assert c.delete(f"/imports/{i}").status_code == 200
    assert count("fills", c.email) == count("episodes", c.email) == 0
    up(c, EQ)
    with psycopg.connect(ADMIN) as d: uid = d.execute("SELECT id FROM users WHERE email=%s", (c.email,)).fetchone()[0]
    assert c.request("DELETE", "/me", json=dict(password="wrong")).status_code == 401
    assert c.request("DELETE", "/me", json=dict(password="longpassword")).status_code == 200
    with psycopg.connect(ADMIN) as d:
        for t in "sessions consents accounts imports fills opening_positions analysis_runs episodes findings annotations".split():
            assert d.execute(f"SELECT count(*) FROM {t} WHERE user_id=%s", (uid,)).fetchone()[0] == 0, t


def test_auth_guards(user, server):
    c = user()
    assert server.get(f"/accounts/{c.aid}/findings").status_code == 401
    assert server.post("/login", json={}).status_code == 403                      # header ke bina
    H = {"X-Journal": "1"}
    assert server.post("/signup", headers=H, json=dict(email="k@example.com", password="longpassword", adult=False, consent=True)).status_code == 422
    assert server.post("/signup", headers=H, json=dict(email=c.email, password="longpassword", adult=True, consent=True)).status_code == 409
    codes = [server.post("/login", headers=H, json=dict(email=c.email, password="bad")).status_code for _ in range(11)]
    assert codes[0] == 401 and codes[-1] == 429


def test_invite_code(server, monkeypatch):
    from app import main
    monkeypatch.setattr(main, "INVITE", "beta-1"); main._tries.clear()
    body = dict(email="invited@example.com", password="longpassword", adult=True, consent=True)
    go = lambda code: server.post("/signup", headers={"X-Journal": "1"}, json=body | dict(invite=code)).status_code
    assert (go(""), go("nope"), go(" beta-1 ")) == (403, 403, 200)
    server.cookies.clear()


def test_no_order_or_price_feed():
    """C1 aur C2: order banane ka route nahi, bahar jaane wala network client nahi."""
    from app import main
    assert not any("order" in getattr(r, "path", "") for r in main.app.routes)
    src = "".join(p.read_text() for p in (Path(main.__file__).parent).glob("*.py"))
    assert not re.search(r"import (requests|httpx|aiohttp|websockets|socket)|urllib\.request", src)
