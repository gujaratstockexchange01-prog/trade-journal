"""TEST_DATABASE_URL=postgresql://.../nandi_test python -m pytest (test database ka saara data mit jaata hai)"""
import os
import uuid

import psycopg
import pytest
from fastapi.testclient import TestClient
from starlette.websockets import WebSocketDisconnect

URL = os.environ.get("TEST_DATABASE_URL")
os.environ.update(DATABASE_URL=URL or "", COOKIE_SECURE="0", INVITE_CODE="")
pytestmark = pytest.mark.skipif(not URL, reason="TEST_DATABASE_URL set nahi hai")
H = {"X-Nandi": "1"}
PNG = b"\x89PNG\r\n\x1a\nfake"


@pytest.fixture(scope="module")
def portal():
    with psycopg.connect(URL) as c:
        assert c.info.dbname.endswith("_test"), "sirf _test database"
        c.execute("DROP SCHEMA public CASCADE; CREATE SCHEMA public")
    from server import main
    with TestClient(main.app) as c:
        yield c


@pytest.fixture
def user(portal):
    from server import main
    main._tries.clear()

    def make(name="Ravi"):
        c = TestClient(main.app, headers=H)
        c.portal = portal.portal                    # sab ek hi event loop par
        c.u = "u" + uuid.uuid4().hex[:10]
        r = c.post("/api/signup", json=dict(username="@" + c.u.upper(), name=name, password="longpassword"))
        assert r.status_code == 200, r.text
        c.id = c.get("/api/me").json()["id"]
        return c
    return make


def direct(a, b):
    return a.post("/api/chats/direct", json={"username": b.u}).json()["id"]


def say(a, cid, body="hi", **kw):
    return a.post(f"/api/chats/{cid}/messages", json=dict(client_id=str(uuid.uuid4()), body=body) | kw)


def live(c):
    return c.websocket_connect("/ws", headers={"origin": "http://testserver"})


def until(ws, t):
    while (e := ws.receive_json())["t"] != t:
        pass
    return e


def test_auth(portal, user):
    a = user()
    assert portal.get("/api/me").status_code == 401
    assert a.post("/api/login", json=dict(username=a.u, password="galat")).status_code == 401
    assert a.post("/api/logout", headers={"X-Nandi": "0"}).status_code == 403
    assert a.post("/api/logout").status_code == 200
    assert a.get("/api/me").status_code == 401
    assert a.post("/api/login", json=dict(username=a.u, password="longpassword")).status_code == 200


def test_direct_chat_and_retry(user):
    a, b = user(), user("Meera")
    cid = direct(a, b)
    assert direct(b, a) == cid
    k = str(uuid.uuid4())
    r = [say(a, cid, "ek", client_id=k).json()["id"] for _ in range(2)]
    assert r[0] == r[1]
    ch = b.get("/api/chats").json()[0]
    assert ch["unread"] == 1 and ch["last"]["body"] == "ek"
    assert len(b.get(f"/api/chats/{cid}/messages").json()) == 1


def test_outsider_sees_nothing(user):
    a, b, x = user(), user(), user()
    cid = direct(a, b)
    mid = a.post("/api/media", content=PNG, headers={"content-type": "image/png"}).json()["id"]
    assert x.get(f"/api/media/{mid}").status_code == 404
    m = say(a, cid, "raaz", kind="image", media_id=mid).json()
    assert b.get(f"/api/media/{mid}").content == PNG
    assert x.get(f"/api/media/{mid}").status_code == 404
    assert x.get(f"/api/chats/{cid}").status_code == 404
    assert x.get(f"/api/chats/{cid}/messages").status_code == 404
    assert say(x, cid).status_code == 404
    assert x.put(f"/api/messages/{m['id']}/reaction", json={"emoji": "👍"}).status_code == 404
    assert x.delete(f"/api/messages/{m['id']}").status_code == 404
    assert x.get("/api/search?q=raaz").json() == [] and len(b.get("/api/search?q=raaz").json()) == 1
    other = direct(x, b)
    assert say(x, other, forward_of=m["id"]).status_code == 404
    assert say(x, other, reply_to=m["id"]).status_code == 404
    assert say(x, other, kind="image", media_id=mid).status_code == 422


def test_delete_react_forward(user):
    a, b, d = user(), user(), user()
    cid = direct(a, b)
    mid = a.post("/api/media", content=PNG, headers={"content-type": "image/png"}).json()["id"]
    m = say(a, cid, kind="image", media_id=mid).json()
    f = say(b, direct(b, d), forward_of=m["id"]).json()
    assert f["forwarded"] and f["media_id"] != mid
    assert b.put(f"/api/messages/{m['id']}/reaction", json={"emoji": "👍"}).json()["reactions"][0]["e"] == "👍"
    assert b.delete(f"/api/messages/{m['id']}").status_code == 403
    r = a.delete(f"/api/messages/{m['id']}").json()
    assert r["deleted"] and r["body"] == "" and r["reactions"] is None
    assert b.get(f"/api/media/{mid}").status_code == 404
    assert d.get(f"/api/media/{f['media_id']}").content == PNG


def test_group_rules(user):
    a, b, d = user(), user(), user()
    g = a.post("/api/groups", json=dict(title="Parivaar", members=[b.u])).json()["id"]
    say(a, g, "purana")
    assert b.post(f"/api/chats/{g}/members", json={"username": d.u}).status_code == 403
    assert a.post(f"/api/chats/{g}/members", json={"username": d.u}).status_code == 200
    assert "purana" not in [m["body"] for m in d.get(f"/api/chats/{g}/messages").json()]
    assert b.delete(f"/api/chats/{g}/members/{d.id}").status_code == 403
    assert a.delete(f"/api/chats/{g}/members/{a.id}").status_code == 200
    assert a.get(f"/api/chats/{g}").status_code == 404
    assert b.get(f"/api/chats/{g}").json()["is_admin"]              # admin gaya to sabse purana member admin
    assert b.delete(f"/api/chats/{g}/members/{d.id}").status_code == 200
    assert say(d, g).status_code == 404


def test_block_clear_delete_account(user):
    a, b = user(), user()
    cid = direct(a, b); say(a, cid)
    b.put(f"/api/blocks/{a.id}")
    assert say(a, cid).status_code == 403
    assert a.get(f"/api/chats/{cid}").json()["last_seen"] is None
    assert a.post("/api/groups", json=dict(title="x", members=[b.u])).status_code == 403
    b.delete(f"/api/blocks/{a.id}")
    assert say(a, cid, "do").status_code == 200
    b.delete(f"/api/chats/{cid}/messages")
    assert b.get("/api/chats").json() == [] and len(a.get(f"/api/chats/{cid}/messages").json()) == 2
    assert a.request("DELETE", "/api/me", json={"password": "galat"}).status_code == 403
    assert a.request("DELETE", "/api/me", json={"password": "longpassword"}).status_code == 200
    assert a.get("/api/me").status_code == 401
    assert b.get(f"/api/chats/{cid}").json()["peer"] is None and say(b, cid).status_code == 403


def test_html_upload_is_download_only(user):
    a = user()
    mid = a.post("/api/media?name=x.html", content=b"<script>", headers={"content-type": "text/html"}).json()["id"]
    r = a.get(f"/api/media/{mid}")
    assert r.headers["content-type"] == "application/octet-stream" and r.headers["content-disposition"].startswith("attachment")


def test_live(user):
    a, b = user(), user()
    cid = direct(a, b); say(a, cid)
    with live(b) as wb:
        with live(a) as wa:
            assert until(wb, "presence")["online"]
            m = say(a, cid, "live").json()
            assert until(wb, "message")["m"]["body"] == "live"
            wb.send_json(dict(t="typing", chat=cid)); assert until(wa, "typing")["user"] == b.id
            wb.send_text("kachra"); wb.send_json(dict(t="read", chat=cid, id=2**62))
            while (e := until(wa, "receipt"))["user"] != b.id:
                pass
            assert e["read"] == m["id"]
        assert until(wb, "presence")["online"] is False
    with pytest.raises(WebSocketDisconnect):
        with a.websocket_connect("/ws", headers={"origin": "https://evil.example"}):
            pass
