import asyncio
import hashlib
import hmac
import json
import os
import secrets
import time
from collections import defaultdict, deque
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Annotated, Literal
from urllib.parse import quote, urlsplit
from uuid import UUID

import psycopg
from fastapi import Depends, FastAPI, HTTPException, Request, Response, WebSocket, WebSocketDisconnect
from fastapi.concurrency import run_in_threadpool
from fastapi.responses import FileResponse, JSONResponse
from fastapi.staticfiles import StaticFiles
from pydantic import AfterValidator, BaseModel, Field, StringConstraints

from . import db, push
from .hub import Conn, hub

WEB = Path(__file__).parent.parent / "web"
SESSION_DAYS = 60
SECURE = os.environ.get("COOKIE_SECURE", "1") == "1"
INVITE = os.environ.get("INVITE_CODE", "")        # set hai to signup sirf is code se
MAX_MEDIA = 10 * 1024 * 1024
MAX_MEMBERS = 256
PAGE = 50
IMAGES = {"image/jpeg", "image/png", "image/webp", "image/gif"}
AUDIO = {"audio/mp4", "audio/webm", "audio/ogg", "audio/mpeg"}


@asynccontextmanager
async def lifespan(_):
    hub.loop = asyncio.get_running_loop()
    await run_in_threadpool(db.open_pool)
    await run_in_threadpool(push.load_keys)
    yield
    db.pool.close()


app = FastAPI(lifespan=lifespan, docs_url=None, redoc_url=None, openapi_url=None)


@app.middleware("http")
async def guard(request: Request, call_next):
    # Doosri site ye header bina CORS preflight ke nahi bhej sakti, aur CORS band hai.
    if request.method not in ("GET", "HEAD") and request.headers.get("x-nandi") != "1":
        return JSONResponse({"detail": "Request allowed nahi hai"}, 403)
    r = await call_next(request)
    host = request.headers.get("host", "")
    r.headers["Content-Security-Policy"] = (
        f"default-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; connect-src 'self' ws://{host} wss://{host}; "
        "frame-ancestors 'none'; base-uri 'none'; form-action 'self'; object-src 'none'")
    r.headers["X-Content-Type-Options"] = "nosniff"
    r.headers["Referrer-Policy"] = "same-origin"
    r.headers["Permissions-Policy"] = "microphone=(self), camera=(self), geolocation=()"
    if SECURE:
        r.headers["Strict-Transport-Security"] = "max-age=31536000"
    if request.url.path.startswith("/api/"):
        r.headers.setdefault("Cache-Control", "no-store")
    else:
        r.headers["Cache-Control"] = "no-cache"
    return r


# ---------- login ----------

def hash_pw(pw, salt=None):
    salt = salt or secrets.token_bytes(16)
    h = hashlib.scrypt(pw.encode(), salt=salt, n=2**15, r=8, p=1, maxmem=2**26)
    return salt.hex() + "$" + h.hex()


def check_pw(pw, stored):
    return hmac.compare_digest(hash_pw(pw, bytes.fromhex(stored.split("$")[0])), stored)


DUMMY = hash_pw("x")
_tries = defaultdict(deque)


def throttle(key, limit, window):
    now, q = time.monotonic(), _tries[key]
    while q and q[0] < now - window:
        q.popleft()
    if len(q) >= limit:
        raise HTTPException(429, "Bahut jaldi jaldi ho raha hai. Thodi der baad try karein.")
    q.append(now)
    if len(_tries) > 50_000:
        _tries.clear()


def digest(tok):
    return hashlib.sha256((tok or "").encode()).digest()


def start_session(c, response, uid):
    tok = secrets.token_urlsafe(32)
    c.execute("DELETE FROM sessions WHERE expires_at < now()")
    c.execute("INSERT INTO sessions VALUES (%s, %s, now() + make_interval(days => %s))", (digest(tok), uid, SESSION_DAYS))
    response.set_cookie("nandi", tok, max_age=SESSION_DAYS * 86400, httponly=True, secure=SECURE, samesite="lax")


def session_user(tok):
    if not tok:
        return None
    with db.tx() as c:
        return c.execute("""SELECT u.id, u.username, u.name, u.about, u.avatar FROM sessions s JOIN users u ON u.id = s.user_id
                            WHERE token_hash = %s AND expires_at > now()""", (digest(tok),)).fetchone()


def current(request: Request):
    u = session_user(request.cookies.get("nandi"))
    if not u:
        raise HTTPException(401, "Login karein")
    return u


def clean(s):
    if "\0" in s:
        raise ValueError("galat character")
    return s


User = Annotated[dict, Depends(current)]
Handle = Annotated[str, StringConstraints(strip_whitespace=True, to_lower=True, pattern=r"^@?[A-Za-z0-9_.]{3,24}$"),
                   AfterValidator(lambda s: s.lstrip("@"))]
Name = Annotated[str, StringConstraints(strip_whitespace=True, min_length=1, max_length=50), AfterValidator(clean)]


class Signup(BaseModel):
    username: Handle
    name: Name
    password: str = Field(min_length=8, max_length=200)
    invite: str = Field("", max_length=200)


class Login(BaseModel):
    username: Handle
    password: str = Field(max_length=200)


class Password(BaseModel):
    password: str = Field(max_length=200)


class Profile(BaseModel):
    name: Name | None = None
    about: Annotated[str, StringConstraints(strip_whitespace=True, max_length=140), AfterValidator(clean)] | None = None
    avatar: UUID | None = None


class Direct(BaseModel):
    username: Handle


class Group(BaseModel):
    title: Name
    members: list[Handle] = Field(min_length=1, max_length=MAX_MEMBERS - 1)


class GroupEdit(BaseModel):
    title: Name | None = None
    avatar: UUID | None = None


class Meta(BaseModel):
    w: int | None = Field(None, ge=1, le=20000)
    h: int | None = Field(None, ge=1, le=20000)
    dur: int | None = Field(None, ge=0, le=36000)


class Send(BaseModel):
    client_id: UUID
    kind: Literal["text", "image", "audio", "file"] = "text"
    body: Annotated[str, StringConstraints(max_length=8000), AfterValidator(clean)] = ""
    media_id: UUID | None = None
    meta: Meta = Meta()
    reply_to: int | None = None
    forward_of: int | None = None


class Sub(BaseModel):
    endpoint: Annotated[str, StringConstraints(max_length=1000), AfterValidator(clean)]
    p256dh: str = Field(pattern=r"^[A-Za-z0-9_-]{87}$")
    auth: str = Field(pattern=r"^[A-Za-z0-9_-]{22}$")


class React(BaseModel):
    emoji: Annotated[str, StringConstraints(max_length=16), AfterValidator(clean)] = ""


@app.exception_handler(psycopg.errors.UniqueViolation)
async def dup(_, __):
    return JSONResponse({"detail": "Ye pehle se maujood hai"}, 409)


@app.get("/api/config")
def config():
    return {"invite": bool(INVITE)}


@app.post("/api/signup")
def signup(b: Signup, request: Request, response: Response):
    throttle(("signup", request.client.host), 20, 900)
    if INVITE and not hmac.compare_digest(b.invite.strip().encode(), INVITE.encode()):
        raise HTTPException(403, "Invite code galat hai")
    with db.tx() as c:
        r = c.execute("""INSERT INTO users (username, name, password_hash) VALUES (%s,%s,%s)
                         ON CONFLICT DO NOTHING RETURNING id""", (b.username, b.name, hash_pw(b.password))).fetchone()
        if not r:
            raise HTTPException(409, "Ye username kisi aur ne le liya hai")
        start_session(c, response, r["id"])
    return {"ok": True}


@app.post("/api/login")
def login(b: Login, request: Request, response: Response):
    throttle(("login", b.username), 10, 900); throttle(("ip", request.client.host), 50, 900)
    with db.tx() as c:
        u = c.execute("SELECT id, password_hash FROM users WHERE username = %s", (b.username,)).fetchone()
        if not check_pw(b.password, u["password_hash"] if u else DUMMY) or not u:
            raise HTTPException(401, "Username ya password galat hai")
        start_session(c, response, u["id"])
    return {"ok": True}


@app.post("/api/logout")
def logout(request: Request, response: Response, u: User):
    t = digest(request.cookies.get("nandi"))
    with db.tx() as c:
        c.execute("DELETE FROM sessions WHERE token_hash = %s", (t,))
    hub.kick(u["id"], t)
    response.delete_cookie("nandi")
    return {"ok": True}


# ---------- profile ----------

@app.get("/api/me")
def me(u: User):
    return u


def own_image(c, u, mid):
    if not c.execute("""SELECT 1 FROM media d WHERE id = %s AND owner_id = %s AND mime = ANY(%s)
                        AND NOT EXISTS (SELECT 1 FROM messages WHERE media_id = d.id)""", (mid, u["id"], list(IMAGES))).fetchone():
        raise HTTPException(422, "Photo nahi mili")


def set_avatar(c, u, table, row_id, mid):
    own_image(c, u, mid)
    old = c.execute(f"SELECT avatar FROM {table} WHERE id = %s FOR UPDATE", (row_id,)).fetchone()["avatar"]
    c.execute(f"UPDATE {table} SET avatar = %s WHERE id = %s", (mid, row_id))
    if old and old != mid:
        c.execute("DELETE FROM media WHERE id = %s", (old,))


@app.patch("/api/me")
def edit_me(b: Profile, u: User):
    with db.tx() as c:
        if b.name is not None:
            c.execute("UPDATE users SET name = %s WHERE id = %s", (b.name, u["id"]))
        if b.about is not None:
            c.execute("UPDATE users SET about = %s WHERE id = %s", (b.about, u["id"]))
        if b.avatar:
            set_avatar(c, u, "users", u["id"], b.avatar)
        peers = [r["user_id"] for r in c.execute("""SELECT DISTINCT o.user_id FROM members m JOIN members o USING (chat_id)
                                                    WHERE m.user_id = %s""", (u["id"],))]
        r = c.execute("SELECT id, username, name, about, avatar FROM users WHERE id = %s", (u["id"],)).fetchone()
    hub.push(peers, {"t": "chat"})
    return r


@app.delete("/api/me")
def delete_me(b: Password, response: Response, u: User):
    throttle(("login", u["username"]), 10, 900)
    with db.tx() as c:
        if not check_pw(b.password, c.execute("SELECT password_hash FROM users WHERE id = %s", (u["id"],)).fetchone()["password_hash"]):
            raise HTTPException(403, "Password galat hai")
        chats = c.execute("""SELECT c.id, c.kind FROM members m JOIN chats c ON c.id = m.chat_id
                             WHERE user_id = %s ORDER BY c.id""", (u["id"],)).fetchall()
        peers = {p for ch in chats for p in member_ids(c, ch["id"])} - {u["id"]}
        for ch in chats:
            drop_member(c, ch["id"], u["id"])
        if u["avatar"]:
            c.execute("DELETE FROM media WHERE id = %s", (u["avatar"],))
        c.execute("DELETE FROM users WHERE id = %s", (u["id"],))
    hub.kick(u["id"]); hub.push(peers, {"t": "chat"})
    response.delete_cookie("nandi")
    return {"ok": True}


@app.get("/api/push")
def push_key(u: User):
    return {"key": push.keys["public"]}


@app.put("/api/push")
def push_on(b: Sub, request: Request, u: User):
    throttle(("push", u["id"]), 30, 600)
    if not push.allowed(b.endpoint):
        raise HTTPException(422, "Is browser me notification nahi chalte")
    t = digest(request.cookies.get("nandi"))
    with db.tx() as c:
        # Ek login ka ek hi phone hota hai, purana subscription hata do
        c.execute("DELETE FROM push_subs WHERE token_hash = %s OR endpoint = %s", (t, b.endpoint))
        c.execute("INSERT INTO push_subs VALUES (%s,%s,%s,%s,%s)", (b.endpoint, t, u["id"], b.p256dh, b.auth))
    return {"ok": True}


@app.delete("/api/push")
def push_off(request: Request, u: User):
    with db.tx() as c:
        c.execute("DELETE FROM push_subs WHERE token_hash = %s", (digest(request.cookies.get("nandi")),))
    return {"ok": True}


def find_user(c, username):
    r = c.execute("SELECT id, username, name, about, avatar FROM users WHERE username = %s", (username,)).fetchone()
    if not r:
        raise HTTPException(404, f"@{username} Nandi par nahi mila")
    return r


@app.get("/api/users/{username}")
def lookup(username: Handle, u: User):
    """Sirf poora username. Adhoora search dene se koi bhi saare users ki list nikaal sakta hai."""
    throttle(("lookup", u["id"]), 60, 60)
    with db.tx() as c:
        return find_user(c, username)


@app.put("/api/blocks/{uid}")
def block(uid: int, u: User):
    if uid == u["id"]:
        raise HTTPException(422, "Khud ko block nahi kar sakte")
    with db.tx() as c:
        if not c.execute("SELECT 1 FROM users WHERE id = %s", (uid,)).fetchone():
            raise HTTPException(404, "User nahi mila")
        c.execute("INSERT INTO blocks VALUES (%s,%s) ON CONFLICT DO NOTHING", (u["id"], uid))
    hub.push([u["id"], uid], {"t": "chat"})
    return {"ok": True}


@app.delete("/api/blocks/{uid}")
def unblock(uid: int, u: User):
    with db.tx() as c:
        c.execute("DELETE FROM blocks WHERE user_id = %s AND blocked_id = %s", (u["id"], uid))
    hub.push([u["id"], uid], {"t": "chat"})
    return {"ok": True}


def blocked(c, a, b):
    return bool(c.execute("""SELECT 1 FROM blocks WHERE (user_id = %s AND blocked_id = %s) OR (user_id = %s AND blocked_id = %s)""",
                          (a, b, b, a)).fetchone())


# ---------- chats ----------

MSG = """SELECT m.id, m.chat_id, m.sender_id, u.name AS sender_name, m.kind, m.body, m.media_id, m.meta, m.forwarded,
    m.client_id, m.created_at, m.deleted_at IS NOT NULL AS deleted, d.mime, d.name AS file_name, d.size,
    CASE WHEN r.id IS NOT NULL THEN json_build_object('id', r.id, 'sender_id', r.sender_id, 'name', ru.name, 'kind', r.kind,
        'body', left(r.body, 200), 'deleted', r.deleted_at IS NOT NULL) END AS reply,
    (SELECT json_agg(json_build_object('u', x.user_id, 'n', xu.name, 'e', x.emoji) ORDER BY x.user_id)
        FROM reactions x JOIN users xu ON xu.id = x.user_id WHERE x.message_id = m.id) AS reactions
    FROM messages m LEFT JOIN users u ON u.id = m.sender_id LEFT JOIN media d ON d.id = m.media_id
    LEFT JOIN messages r ON r.id = m.reply_to LEFT JOIN users ru ON ru.id = r.sender_id """


def member(c, cid, uid, lock=False):
    """Har chat endpoint yahin se guzarta hai. Lock se ek chat ke messages apni id ke kram me hi commit hote hain."""
    if lock:
        c.execute("SELECT 1 FROM chats WHERE id = %s FOR UPDATE", (cid,))
    r = c.execute("""SELECT m.*, c.kind, c.title FROM members m JOIN chats c ON c.id = m.chat_id
                     WHERE chat_id = %s AND user_id = %s""", (cid, uid)).fetchone()
    if not r:
        raise HTTPException(404, "Chat nahi mili")
    return r


def group_admin(c, cid, uid):
    m = member(c, cid, uid, lock=True)
    if m["kind"] != "group" or not m["is_admin"]:
        raise HTTPException(403, "Ye sirf group admin kar sakta hai")
    return m


def member_ids(c, cid):
    return [r["user_id"] for r in c.execute("SELECT user_id FROM members WHERE chat_id = %s", (cid,))]


def last_id(c, cid):
    return c.execute("SELECT coalesce(max(id), 0) AS n FROM messages WHERE chat_id = %s", (cid,)).fetchone()["n"]


def system(c, cid, text):
    mid = c.execute("INSERT INTO messages (chat_id, kind, body) VALUES (%s,'system',%s) RETURNING id", (cid, text)).fetchone()["id"]
    return c.execute(MSG + "WHERE m.id = %s", (mid,)).fetchone()


def drop_member(c, cid, uid):
    c.execute("SELECT 1 FROM chats WHERE id = %s FOR UPDATE", (cid,))
    c.execute("DELETE FROM members WHERE chat_id = %s AND user_id = %s", (cid, uid))
    if not member_ids(c, cid):
        c.execute("DELETE FROM chats WHERE id = %s", (cid,))
    elif not c.execute("SELECT 1 FROM members WHERE chat_id = %s AND is_admin", (cid,)).fetchone():
        c.execute("""UPDATE members SET is_admin = true WHERE chat_id = %s AND user_id =
                     (SELECT user_id FROM members WHERE chat_id = %s ORDER BY joined_at, user_id LIMIT 1)
                     AND EXISTS (SELECT 1 FROM chats WHERE id = %s AND kind = 'group')""", (cid, cid, cid))


def chat_list(c, uid, only=None):
    rows = c.execute("""SELECT c.id, c.kind, c.title, c.avatar, c.created_at, m.is_admin, m.read_id, m.since_id,
          (SELECT max(id) FROM messages x WHERE x.chat_id = c.id AND x.id > m.since_id) AS last_id,
          (SELECT count(*) FROM messages x WHERE x.chat_id = c.id AND x.id > greatest(m.read_id, m.since_id)
              AND x.sender_id IS DISTINCT FROM m.user_id AND x.kind <> 'system' AND x.deleted_at IS NULL) AS unread
        FROM members m JOIN chats c ON c.id = m.chat_id WHERE m.user_id = %s AND (%s::bigint IS NULL OR c.id = %s)""",
                     (uid, only, only)).fetchall()
    ids = [r["id"] for r in rows]
    last = {m["id"]: m for m in c.execute(MSG + "WHERE m.id = ANY(%s)", ([r["last_id"] for r in rows if r["last_id"]],))}
    people = defaultdict(list)
    for p in c.execute("""SELECT m.chat_id, m.is_admin, m.delivered_id, m.read_id, u.id, u.username, u.name, u.about, u.avatar, u.last_seen
                          FROM members m JOIN users u ON u.id = m.user_id WHERE chat_id = ANY(%s) ORDER BY u.name""", (ids,)):
        people[p.pop("chat_id")].append(p)
    mine, theirs = set(), set()
    for b in c.execute("SELECT * FROM blocks WHERE user_id = %s OR blocked_id = %s", (uid, uid)):
        (mine.add(b["blocked_id"]) if b["user_id"] == uid else theirs.add(b["user_id"]))
    out = []
    for r in rows:
        r["last"], r["members"] = last.get(r.pop("last_id")), people[r["id"]]
        seen = {p["id"]: p.pop("last_seen") for p in r["members"]}
        if r["kind"] == "direct":
            peer = next((p for p in r["members"] if p["id"] != uid), None)
            hide = not peer or peer["id"] in mine | theirs
            r |= dict(peer=peer and peer["id"], blocked=bool(peer and peer["id"] in mine),
                      online=not hide and hub.online(peer["id"]), last_seen=None if hide else seen[peer["id"]])
            if not r["last"] and only is None:
                continue                # khaali ya clear ki hui chat list me nahi
        out.append(r)
    return out


@app.get("/api/chats")
def chats(u: User):
    with db.tx() as c:
        moved = c.execute("""UPDATE members m SET delivered_id = x.n FROM
            (SELECT chat_id, max(id) AS n FROM messages WHERE chat_id IN (SELECT chat_id FROM members WHERE user_id = %s) GROUP BY 1) x
            WHERE m.chat_id = x.chat_id AND m.user_id = %s AND m.delivered_id < x.n
            RETURNING m.chat_id, m.delivered_id, m.read_id""", (u["id"], u["id"])).fetchall()
        to = {r["chat_id"]: member_ids(c, r["chat_id"]) for r in moved}
        out = chat_list(c, u["id"])
    for r in moved:
        hub.push(to[r["chat_id"]], dict(t="receipt", chat=r["chat_id"], user=u["id"], delivered=r["delivered_id"], read=r["read_id"]))
    return out


@app.get("/api/chats/{cid}")
def chat(cid: int, u: User):
    with db.tx() as c:
        member(c, cid, u["id"])
        return chat_list(c, u["id"], cid)[0]


@app.post("/api/chats/direct")
def direct(b: Direct, u: User):
    throttle(("lookup", u["id"]), 60, 60)
    with db.tx() as c:
        p = find_user(c, b.username)
        if p["id"] == u["id"]:
            raise HTTPException(422, "Ye aapka apna username hai")
        lo, hi = sorted((p["id"], u["id"]))
        c.execute("INSERT INTO chats (kind, direct_key) VALUES ('direct', %s) ON CONFLICT DO NOTHING", (f"{lo}:{hi}",))
        cid = c.execute("SELECT id FROM chats WHERE direct_key = %s", (f"{lo}:{hi}",)).fetchone()["id"]
        c.execute("INSERT INTO members (chat_id, user_id) VALUES (%s,%s),(%s,%s) ON CONFLICT DO NOTHING", (cid, lo, cid, hi))
        return chat_list(c, u["id"], cid)[0]


def add_members(c, cid, u, handles):
    """Naye member ko sirf judne ke baad ke messages dikhte hain."""
    at, names = last_id(c, cid), []
    for h in dict.fromkeys(handles):
        p = find_user(c, h)
        if p["id"] == u["id"]:
            continue
        if blocked(c, u["id"], p["id"]):
            raise HTTPException(403, f"@{h} ko add nahi kar sakte")
        if c.execute("""INSERT INTO members (chat_id, user_id, since_id, delivered_id, read_id) VALUES (%s,%s,%s,%s,%s)
                        ON CONFLICT DO NOTHING""", (cid, p["id"], at, at, at)).rowcount:
            names.append(p["name"])
    if len(member_ids(c, cid)) > MAX_MEMBERS:
        raise HTTPException(422, f"Group me {MAX_MEMBERS} se zyada log nahi")
    return names


@app.post("/api/groups")
def group(b: Group, u: User):
    throttle(("group", u["id"]), 20, 3600)
    with db.tx() as c:
        cid = c.execute("INSERT INTO chats (kind, title) VALUES ('group', %s) RETURNING id", (b.title,)).fetchone()["id"]
        c.execute("INSERT INTO members (chat_id, user_id, is_admin) VALUES (%s,%s,true)", (cid, u["id"]))
        add_members(c, cid, u, b.members)
        system(c, cid, f"{u['name']} ne group banaya")
        to, out = member_ids(c, cid), chat_list(c, u["id"], cid)[0]
    hub.push(to, {"t": "chat"})
    return out


def announce(to, msg):
    hub.push(to, {"t": "message", "m": msg}); hub.push(to, {"t": "chat"})


@app.patch("/api/chats/{cid}")
def edit_group(cid: int, b: GroupEdit, u: User):
    with db.tx() as c:
        group_admin(c, cid, u["id"])
        msg = None
        if b.title:
            c.execute("UPDATE chats SET title = %s WHERE id = %s", (b.title, cid))
            msg = system(c, cid, f"{u['name']} ne group ka naam “{b.title}” kiya")
        if b.avatar:
            set_avatar(c, u, "chats", cid, b.avatar)
            msg = system(c, cid, f"{u['name']} ne group ki photo badli")
        to = member_ids(c, cid)
    if msg:
        announce(to, msg)
    return {"ok": True}


@app.post("/api/chats/{cid}/members")
def add_member(cid: int, b: Direct, u: User):
    throttle(("lookup", u["id"]), 60, 60)
    with db.tx() as c:
        group_admin(c, cid, u["id"])
        names = add_members(c, cid, u, [b.username])
        if not names:
            raise HTTPException(409, "Ye pehle se group me hain")
        msg, to = system(c, cid, f"{u['name']} ne {names[0]} ko joda"), member_ids(c, cid)
    announce(to, msg)
    return {"ok": True}


@app.put("/api/chats/{cid}/members/{uid}/admin")
def make_admin(cid: int, uid: int, u: User):
    with db.tx() as c:
        group_admin(c, cid, u["id"])
        if not c.execute("UPDATE members SET is_admin = true WHERE chat_id = %s AND user_id = %s", (cid, uid)).rowcount:
            raise HTTPException(404, "Member nahi mila")
        to = member_ids(c, cid)
    hub.push(to, {"t": "chat"})
    return {"ok": True}


@app.delete("/api/chats/{cid}/members/{uid}")
def remove_member(cid: int, uid: int, u: User):
    with db.tx() as c:
        m = member(c, cid, u["id"]) if uid == u["id"] else group_admin(c, cid, u["id"])
        if m["kind"] != "group":
            raise HTTPException(422, "Ye group nahi hai")
        p = c.execute("SELECT name FROM users JOIN members ON user_id = id WHERE chat_id = %s AND id = %s", (cid, uid)).fetchone()
        if not p:
            raise HTTPException(404, "Member nahi mila")
        drop_member(c, cid, uid)
        to, msg = member_ids(c, cid), None
        if to:
            msg = system(c, cid, f"{p['name']} group chhod gaye" if uid == u["id"] else f"{u['name']} ne {p['name']} ko hataya")
    hub.push([uid], {"t": "gone", "chat": cid})
    if msg:
        announce(to, msg)
    return {"ok": True}


@app.delete("/api/chats/{cid}/messages")
def clear(cid: int, u: User):
    """Sirf apni taraf se. Saamne wale ke messages rehte hain."""
    with db.tx() as c:
        member(c, cid, u["id"], lock=True)
        n = last_id(c, cid)
        c.execute("UPDATE members SET since_id = %s, read_id = %s, delivered_id = %s WHERE chat_id = %s AND user_id = %s",
                  (n, n, n, cid, u["id"]))
    hub.push([u["id"]], {"t": "cleared", "chat": cid})
    return {"ok": True}


# ---------- messages ----------

@app.get("/api/chats/{cid}/messages")
def messages(cid: int, u: User, before: int | None = None):
    with db.tx() as c:
        m = member(c, cid, u["id"])
        rows = c.execute(MSG + "WHERE m.chat_id = %s AND m.id > %s AND m.id < %s ORDER BY m.id DESC LIMIT %s",
                         (cid, m["since_id"], before or 2**62, PAGE)).fetchall()
    return rows[::-1]


def visible(c, mid, uid):
    r = c.execute("""SELECT m.* FROM messages m JOIN members x ON x.chat_id = m.chat_id AND x.user_id = %s
                     WHERE m.id = %s AND m.id > x.since_id AND m.deleted_at IS NULL AND m.kind <> 'system'""", (uid, mid)).fetchone()
    if not r:
        raise HTTPException(404, "Message nahi mila")
    return r


def can_talk(c, m, cid, uid):
    if m["kind"] == "direct":
        peer = [x for x in member_ids(c, cid) if x != uid]
        if not peer:
            raise HTTPException(403, "Is user ne account delete kar diya hai")
        if blocked(c, uid, peer[0]):
            raise HTTPException(403, "Is chat me message nahi bhej sakte")


@app.post("/api/chats/{cid}/messages")
def send(cid: int, b: Send, u: User):
    throttle(("send", u["id"]), 60, 30)
    kind, body, media, meta = b.kind, b.body.strip(), b.media_id, b.meta.model_dump(exclude_none=True)
    with db.tx() as c:
        m = member(c, cid, u["id"], lock=True)
        old = c.execute(MSG + "WHERE m.sender_id = %s AND m.client_id = %s", (u["id"], b.client_id)).fetchone()
        if old:
            return old
        can_talk(c, m, cid, u["id"])
        if b.forward_of:
            f = visible(c, b.forward_of, u["id"])
            kind, body, meta, media = f["kind"], f["body"], f["meta"], None
            if f["media_id"]:
                media = c.execute("""INSERT INTO media (owner_id, mime, name, size, data)
                    SELECT %s, mime, name, size, data FROM media WHERE id = %s RETURNING id""", (u["id"], f["media_id"])).fetchone()["id"]
        elif kind == "text":
            if not body:
                raise HTTPException(422, "Khaali message nahi bhej sakte")
            media = None
        else:
            d = c.execute("""SELECT mime FROM media d WHERE id = %s AND owner_id = %s
                             AND NOT EXISTS (SELECT 1 FROM users WHERE avatar = d.id)
                             AND NOT EXISTS (SELECT 1 FROM chats WHERE avatar = d.id)""", (media, u["id"])).fetchone()
            if not d or (kind == "image" and d["mime"] not in IMAGES) or (kind == "audio" and d["mime"] not in AUDIO):
                raise HTTPException(422, "File nahi mili")
        if b.reply_to and visible(c, b.reply_to, u["id"])["chat_id"] != cid:
            raise HTTPException(422, "Reply isi chat ke message par ho sakta hai")
        mid = c.execute("""INSERT INTO messages (chat_id, sender_id, kind, body, media_id, meta, reply_to, forwarded, client_id)
                           VALUES (%s,%s,%s,%s,%s,%s,%s,%s,%s) RETURNING id""",
                        (cid, u["id"], kind, body, media, json.dumps(meta), b.reply_to, bool(b.forward_of), b.client_id)).fetchone()["id"]
        c.execute("UPDATE members SET read_id = %s, delivered_id = %s WHERE chat_id = %s AND user_id = %s", (mid, mid, cid, u["id"]))
        msg, to = c.execute(MSG + "WHERE m.id = %s", (mid,)).fetchone(), member_ids(c, cid)
        away = push.subs(c, [x for x in to if x != u["id"] and not hub.watching(x)])
    hub.push(to, {"t": "message", "m": msg})
    text = msg["body"][:200] or {"image": "Photo", "audio": "Voice message", "file": msg["file_name"] or "File"}.get(kind, "")
    group = m["kind"] == "group"
    push.send(away, dict(chat=cid, title=m["title"] if group else u["name"], body=f"{u['name']}: {text}" if group else text))
    return msg


@app.delete("/api/messages/{mid}")
def delete_message(mid: int, u: User):
    with db.tx() as c:
        m = visible(c, mid, u["id"])
        if m["sender_id"] != u["id"]:
            raise HTTPException(403, "Sirf apna message delete kar sakte hain")
        c.execute("UPDATE messages SET deleted_at = now(), body = '', media_id = NULL, meta = '{}', reply_to = NULL WHERE id = %s", (mid,))
        c.execute("DELETE FROM media WHERE id = %s", (m["media_id"],))
        c.execute("DELETE FROM reactions WHERE message_id = %s", (mid,))
        msg, to = c.execute(MSG + "WHERE m.id = %s", (mid,)).fetchone(), member_ids(c, m["chat_id"])
    hub.push(to, {"t": "update", "m": msg})
    return msg


@app.put("/api/messages/{mid}/reaction")
def react(mid: int, b: React, u: User):
    throttle(("react", u["id"]), 60, 30)
    with db.tx() as c:
        m = visible(c, mid, u["id"])
        can_talk(c, member(c, m["chat_id"], u["id"]), m["chat_id"], u["id"])
        c.execute("DELETE FROM reactions WHERE message_id = %s AND user_id = %s", (mid, u["id"]))
        if b.emoji:
            c.execute("INSERT INTO reactions VALUES (%s,%s,%s) ON CONFLICT DO NOTHING", (mid, u["id"], b.emoji))
        msg, to = c.execute(MSG + "WHERE m.id = %s", (mid,)).fetchone(), member_ids(c, m["chat_id"])
    hub.push(to, {"t": "update", "m": msg})
    return msg


@app.get("/api/search")
def search(q: Annotated[str, Field(min_length=2, max_length=100), AfterValidator(clean)], u: User):
    throttle(("search", u["id"]), 60, 60)
    like = "%" + q.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_") + "%"
    with db.tx() as c:
        return c.execute(MSG + """JOIN members me ON me.chat_id = m.chat_id AND me.user_id = %s AND m.id > me.since_id
                                  WHERE m.kind <> 'system' AND m.body ILIKE %s ORDER BY m.id DESC LIMIT 30""", (u["id"], like)).fetchall()


# ---------- media ----------

@app.post("/api/media")
async def upload(request: Request, u: User, name: Annotated[str, Field(max_length=200)] = ""):
    """Raw body, taaki badi file disk par na likhe."""
    throttle(("media", u["id"]), 40, 600)
    buf = bytearray()
    async for chunk in request.stream():
        buf += chunk
        if len(buf) > MAX_MEDIA:
            raise HTTPException(413, "File 10 MB se badi hai")
    if not buf:
        raise HTTPException(422, "File khaali hai")
    mime = request.headers.get("content-type", "").split(";")[0].strip().lower()
    if mime not in IMAGES | AUDIO:
        mime = "application/octet-stream"
    name = "".join(ch for ch in name if ch.isprintable() and ch not in '/\\"')

    def save():
        with db.tx() as c:
            return c.execute("INSERT INTO media (owner_id, mime, name, size, data) VALUES (%s,%s,%s,%s,%s) RETURNING id",
                             (u["id"], mime, name, len(buf), bytes(buf))).fetchone()
    return await run_in_threadpool(save)


@app.get("/api/media/{mid}")
def media(mid: UUID, u: User):
    with db.tx() as c:
        r = c.execute("""SELECT mime, name, data FROM media d WHERE id = %(m)s AND (owner_id = %(u)s
              OR EXISTS (SELECT 1 FROM users WHERE avatar = d.id)
              OR EXISTS (SELECT 1 FROM chats c JOIN members x ON x.chat_id = c.id AND x.user_id = %(u)s WHERE c.avatar = d.id)
              OR EXISTS (SELECT 1 FROM messages m JOIN members x ON x.chat_id = m.chat_id AND x.user_id = %(u)s
                         WHERE m.media_id = d.id AND m.id > x.since_id))""", {"m": mid, "u": u["id"]}).fetchone()
    if not r:
        raise HTTPException(404, "File nahi mili")
    how = "inline" if r["mime"] in IMAGES | AUDIO else "attachment"
    return Response(r["data"], media_type=r["mime"], headers={
        "Cache-Control": "private, max-age=86400", "Content-Disposition": f"{how}; filename*=UTF-8''{quote(r['name'] or 'nandi-file')}"})


# ---------- live ----------

def direct_peers(c, uid):
    return [r["user_id"] for r in c.execute("""SELECT o.user_id FROM members m JOIN chats c ON c.id = m.chat_id AND c.kind = 'direct'
        JOIN members o ON o.chat_id = c.id AND o.user_id <> m.user_id WHERE m.user_id = %s AND NOT EXISTS (SELECT 1 FROM blocks
        WHERE (user_id = m.user_id AND blocked_id = o.user_id) OR (user_id = o.user_id AND blocked_id = m.user_id))""", (uid,))]


def presence(uid, online):
    with db.tx() as c:
        r = c.execute("UPDATE users SET last_seen = now() WHERE id = %s RETURNING last_seen", (uid,)).fetchone()
        if not r:
            return
        to = direct_peers(c, uid)
    hub.push(to, dict(t="presence", user=uid, online=online, last_seen=r["last_seen"]))


def client_event(u, e):
    uid, cid = u["id"], int(e["chat"])
    with db.tx() as c:
        m = member(c, cid, uid)
        to = member_ids(c, cid)
        if e["t"] == "typing":
            can_talk(c, m, cid, uid)
            ev, to = dict(t="typing", chat=cid, user=uid, name=u["name"]), [x for x in to if x != uid]
        elif e["t"] in ("read", "delivered"):
            n = min(int(e["id"]), last_id(c, cid))
            r = c.execute("""UPDATE members SET delivered_id = greatest(delivered_id, %s), read_id = greatest(read_id, %s)
                WHERE chat_id = %s AND user_id = %s RETURNING delivered_id, read_id""",
                          (n, n if e["t"] == "read" else 0, cid, uid)).fetchone()
            ev = dict(t="receipt", chat=cid, user=uid, delivered=r["delivered_id"], read=r["read_id"])
        else:
            return
    hub.push(to, ev)


@app.websocket("/ws")
async def ws(sock: WebSocket):
    if urlsplit(sock.headers.get("origin", "")).netloc != sock.headers.get("host"):
        return await sock.close(4403)
    tok = sock.cookies.get("nandi")
    u = await run_in_threadpool(session_user, tok)
    await sock.accept()
    if not u:
        return await sock.close(4401)
    conn = Conn(digest(tok))
    if hub.add(u["id"], conn):
        await run_in_threadpool(presence, u["id"], True)

    async def writer():
        while True:
            await sock.send_text(await conn.queue.get())

    async def reader():
        while True:
            raw = await sock.receive_text()
            if raw == "ping":
                conn.put('{"t":"pong"}')
                continue
            if raw in ("visible", "hidden"):
                conn.visible = raw == "visible"
                continue
            try:
                throttle(("ws", u["id"]), 200, 10)
                await run_in_threadpool(client_event, u, json.loads(raw))
            except (HTTPException, ValueError, KeyError, TypeError, psycopg.DataError):
                pass                    # galat ya purana event: chhod do

    tasks = [asyncio.create_task(t) for t in (writer(), reader(), conn.dead.wait())]
    try:
        await asyncio.wait(tasks, return_when=asyncio.FIRST_COMPLETED)
    finally:
        for t in tasks:
            t.cancel()
        res = await asyncio.gather(*tasks, return_exceptions=True)
        if hub.remove(u["id"], conn):
            await run_in_threadpool(presence, u["id"], False)
        if not any(isinstance(x, WebSocketDisconnect) for x in res):
            try:
                await sock.close(1012)
            except RuntimeError:
                pass


@app.get("/healthz")
def healthz():
    with db.tx() as c:
        c.execute("SELECT 1")
    return {"ok": True}


@app.get("/u/{username}")
def invite_link(username: str):
    return FileResponse(WEB / "index.html")


app.mount("/", StaticFiles(directory=WEB, html=True), name="web")
