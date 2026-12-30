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


def test_push(user, monkeypatch):
    import http_ece
    import requests
    from cryptography.hazmat.primitives.asymmetric import ec
    from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat
    from server import push
    k, secret, got = ec.generate_private_key(ec.SECP256R1()), os.urandom(16), []
    status = [201]

    def post(url, data=None, headers=None, **_):
        got.append((url, http_ece.decrypt(data, private_key=k, auth_secret=secret, version="aes128gcm").decode(), headers))
        r = requests.Response(); r.status_code = status[0]
        return r
    monkeypatch.setattr(requests, "post", post)
    monkeypatch.setattr(push.pool, "submit", lambda f, *a: f(*a))
    a, b = user("Asha"), user()
    cid = direct(a, b)
    sub = dict(endpoint="https://fcm.googleapis.com/fcm/send/" + b.u, auth=push.b64(secret),
               p256dh=push.b64(k.public_key().public_bytes(Encoding.X962, PublicFormat.UncompressedPoint)))
    for bad in ("http://fcm.googleapis.com/x", "https://169.254.169.254/", "https://evil.com/fcm.googleapis.com",
                "https://evilpush.apple.com.x.in/", "https://fcm.googleapis.com:8080/", "https://notpush.apple.com/"):
        assert b.put("/api/push", json=sub | {"endpoint": bad}).status_code == 422, bad
    assert b.put("/api/push", json=sub).status_code == 200
    say(a, cid, "band app me bhi")
    assert '"title": "Asha"' in got[0][1] and "band app me bhi" in got[0][1]
    assert any(x.lower() == "authorization" for x in got[0][2])
    say(b, cid, "apna message"); assert len(got) == 1           # khud ko nahi
    with live(b) as wb:
        say(a, cid, "hidden"); assert len(got) == 2             # app khula par screen par nahi
        wb.send_text("visible"); wb.send_text("ping"); until(wb, "pong")
        say(a, cid, "saamne"); assert len(got) == 2             # screen par hai, notification nahi
    status[0] = 410
    say(a, cid, "gaya"); assert len(got) == 3
    say(a, cid, "phir"); assert len(got) == 3                   # mara hua subscription hat gaya
    status[0] = 201
    b.put("/api/push", json=sub); b.post("/api/logout")
    say(a, cid, "logout ke baad"); assert len(got) == 3
