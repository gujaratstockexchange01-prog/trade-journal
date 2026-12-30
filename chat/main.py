import asyncio
import hashlib
import hmac
import json
import logging
import os
import secrets
import time
from collections import defaultdict, deque
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Annotated, Literal
from uuid import UUID

import anthropic
import psycopg
from fastapi import Depends, FastAPI, HTTPException, Request, Response
from fastapi.responses import JSONResponse, RedirectResponse, StreamingResponse
from fastapi.staticfiles import StaticFiles
from fastapi.templating import Jinja2Templates
from pydantic import BaseModel, Field, StringConstraints

from . import db, llm

HERE = Path(__file__).parent
log = logging.getLogger("uvicorn.error")
APP_NAME = os.environ.get("APP_NAME", "Saathi")
SESSION_DAYS = 14
SECURE = os.environ.get("COOKIE_SECURE", "1") == "1"
INVITE = os.environ.get("INVITE_CODE", "")             # set hai to signup sirf is code se
USER_DAILY = round(float(os.environ.get("USER_DAILY_USD", "0.25")) * 1e6)
SITE_DAILY = round(float(os.environ.get("SITE_DAILY_USD", "5")) * 1e6)
MAX_CHAT_BYTES = 60_000                                # poori chat har baar bheji jaati hai, isliye had zaroori hai


@asynccontextmanager
async def lifespan(_):
    db.open_pool()
    llm.open_client()
    yield
    await llm.client.close()
    db.pool.close()


app = FastAPI(lifespan=lifespan, docs_url=None, redoc_url=None, openapi_url=None)
app.mount("/static", StaticFiles(directory=HERE / "static"), name="static")
tpl = Jinja2Templates(directory=HERE / "templates")
tpl.env.globals.update(app_name=APP_NAME, invite=bool(INVITE))


@app.middleware("http")
async def guard(request: Request, call_next):
    # Doosri site ye header bina CORS preflight ke nahi bhej sakti, aur CORS band hai.
    if request.method not in ("GET", "HEAD") and request.headers.get("x-chat") != "1":
        return JSONResponse({"detail": "Request allowed nahi hai"}, 403)
    r = await call_next(request)
    r.headers["Content-Security-Policy"] = ("default-src 'self'; frame-ancestors 'none'; "
                                            "base-uri 'none'; form-action 'self'")
    r.headers["X-Content-Type-Options"] = "nosniff"
    if SECURE:
        r.headers["Strict-Transport-Security"] = "max-age=31536000"
    r.headers["Referrer-Policy"] = "same-origin"
    if not request.url.path.startswith("/static"):
        r.headers["Cache-Control"] = "no-store"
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


def throttle(key, limit=10, window=900):
    """Ek process ke andar. Multiple server hone par ise shared store me le jaana hoga."""
    now, q = time.monotonic(), _tries[key]
    while q and q[0] < now - window:
        q.popleft()
    if len(q) >= limit:
        raise HTTPException(429, "Bahut zyada koshish ho gayi. 15 minute baad try karein.")
    q.append(now)
    if len(_tries) > 50_000:
        _tries.clear()


def start_session(c, response, user_id):
    tok = secrets.token_urlsafe(32)
    c.execute("DELETE FROM sessions WHERE expires_at < now()")
    c.execute("INSERT INTO sessions VALUES (%s, %s, now() + make_interval(days => %s))",
              (hashlib.sha256(tok.encode()).digest(), user_id, SESSION_DAYS))
    response.set_cookie("sid", tok, max_age=SESSION_DAYS * 86400, httponly=True, secure=SECURE, samesite="lax")


def session_user(request: Request):
    tok = request.cookies.get("sid")
    if not tok:
        return None
    with db.tx() as c:
        return c.execute("""SELECT u.id, u.email, u.daily_micros FROM sessions s JOIN users u ON u.id = s.user_id
                            WHERE token_hash=%s AND expires_at > now()""",
                         (hashlib.sha256(tok.encode()).digest(),)).fetchone()


def current(request: Request):
    u = session_user(request)
    if not u:
        raise HTTPException(401, "Login karein")
    return u


User = Annotated[dict, Depends(current)]
Email = Annotated[str, StringConstraints(strip_whitespace=True, to_lower=True, max_length=254,
                                         pattern=r"^[^@\s]+@[^@\s]+\.[^@\s]+$")]


class Signup(BaseModel):
    email: Email
    password: str = Field(min_length=10, max_length=200)
    invite: str = Field("", max_length=200)
    adult: Literal[True]


class Login(BaseModel):
    email: Email
    password: str = Field(max_length=200)


class Password(BaseModel):
    password: str = Field(max_length=200)


class Ask(BaseModel):
    chat_id: UUID | None = None
    text: Annotated[str, StringConstraints(strip_whitespace=True, min_length=1, max_length=20_000)]


@app.exception_handler(psycopg.errors.UniqueViolation)
async def dup(_, __):
    return JSONResponse({"detail": "Is email se account pehle se hai. Login karein."}, 409)


@app.post("/signup")
def signup(body: Signup, request: Request, response: Response):
    throttle(("signup", request.client.host), 20)
    if INVITE and not hmac.compare_digest(body.invite.strip().encode(), INVITE.encode()):
        raise HTTPException(403, "Invite code galat hai")
    with db.tx() as c:
        uid = c.execute("INSERT INTO users (email, password_hash, is_adult) VALUES (%s,%s,true) RETURNING id",
                        (body.email, hash_pw(body.password))).fetchone()["id"]
        start_session(c, response, uid)
    return {"ok": True}


@app.post("/login")
def login(body: Login, request: Request, response: Response):
    throttle(("login", body.email)); throttle(("ip", request.client.host), 50)
    with db.tx() as c:
        u = c.execute("SELECT id, password_hash FROM users WHERE lower(email)=%s", (body.email,)).fetchone()
        if not check_pw(body.password, u["password_hash"] if u else DUMMY) or not u:
            raise HTTPException(401, "Email ya password galat hai")
        start_session(c, response, u["id"])
    return {"ok": True}


@app.post("/logout")
def logout(request: Request, response: Response):
    with db.tx() as c:
        c.execute("DELETE FROM sessions WHERE token_hash=%s",
                  (hashlib.sha256(request.cookies.get("sid", "").encode()).digest(),))
    response.delete_cookie("sid")
    return {"ok": True}


@app.post("/me/delete")
def delete_me(body: Password, u: User, response: Response):
    throttle(("delete", u["id"]))
    with db.tx(u["id"]) as c:
        if not check_pw(body.password, c.execute("SELECT password_hash FROM users WHERE id=%s",
                                                 (u["id"],)).fetchone()["password_hash"]):
            raise HTTPException(403, "Password galat hai")
        c.execute("DELETE FROM users WHERE id=%s", (u["id"],))
    response.delete_cookie("sid")
    return {"ok": True}


# ---------- limit ----------

def spent_today(c, user_id=None):
    return int(c.execute("""SELECT coalesce(sum(cost_micros), 0) AS n FROM usage
                            WHERE created_at >= date_trunc('day', now()) AND (%s::uuid IS NULL OR user_id = %s)""",
                         (user_id, user_id)).fetchone()["n"])


def user_limit(u):
    return USER_DAILY if u["daily_micros"] is None else u["daily_micros"]


def used_percent(c, u):
    return min(100, round(100 * spent_today(c, u["id"]) / max(user_limit(u), 1)))


def reserve(u, chat_id, text):
    """History laao aur sabse zyada sambhav kharcha pehle hi likh do, taaki ek saath aayi requests limit paar na karein."""
    with db.tx(u["id"]) as c:
        c.execute("SELECT pg_advisory_xact_lock(1)")
        history = []
        if chat_id:
            if not c.execute("SELECT 1 FROM chats WHERE id=%s", (chat_id,)).fetchone():
                raise HTTPException(404, "Chat nahi mili")
            history = c.execute("SELECT role, content FROM messages WHERE chat_id=%s ORDER BY id", (chat_id,)).fetchall()
        history.append({"role": "user", "content": text})
        if sum(len(m["content"].encode()) for m in history) > MAX_CHAT_BYTES:
            raise HTTPException(422, "Ye chat bahut lambi ho gayi hai. Nayi chat shuru karein." if chat_id
                                else "Message bahut lamba hai. Thoda chhota karein.")
        if c.execute("SELECT 1 FROM usage WHERE user_id=%s AND pending AND created_at > now() - interval '5 minutes'",
                     (u["id"],)).fetchone():
            raise HTTPException(409, "Pichhla jawab abhi ban raha hai. Uske baad bhejein.")
        if spent_today(c, u["id"]) >= user_limit(u):
            raise HTTPException(429, "Aaj ki limit poori ho gayi. Raat 12 baje ke baad phir try karein.")
        worst = llm.worst_cost(history)
        if spent_today(c) + worst > SITE_DAILY:
            log.error("SITE_DAILY_USD ki limit poori ho gayi")
            raise HTTPException(503, "Aaj bahut zyada log use kar rahe hain. Kal phir try karein.")
        uid = c.execute("INSERT INTO usage (user_id, cost_micros) VALUES (%s,%s) RETURNING id",
                        (u["id"], worst)).fetchone()["id"]
    return history, uid


def settle(usage_id, micros=None):
    """micros=None: asli kharcha pata nahi, to sabse zyada wala andaza hi rehne do."""
    with db.tx() as c:
        c.execute("UPDATE usage SET pending=false, cost_micros=coalesce(%s, cost_micros) WHERE id=%s", (micros, usage_id))


def save(u, chat_id, text, answer):
    with db.tx(u["id"]) as c:
        if chat_id:
            # Jawab bante waqt chat delete ho gayi ho to use wapas mat banao.
            if not c.execute("UPDATE chats SET updated_at=now() WHERE id=%s", (chat_id,)).rowcount:
                return None
        else:
            title = " ".join(text.split())
            chat_id = c.execute("INSERT INTO chats (user_id, title) VALUES (%s,%s) RETURNING id",
                                (u["id"], title[:60] + ("…" if len(title) > 60 else ""))).fetchone()["id"]
        for role, content in (("user", text), ("assistant", answer)):
            c.execute("INSERT INTO messages (chat_id, user_id, role, content) VALUES (%s,%s,%s,%s)",
                      (chat_id, u["id"], role, content))
    return chat_id


# ---------- chat ----------

_running = set()


async def generate(u, chat_id, text, history, usage_id, out: asyncio.Queue):
    """Browser ke connection se alag chalta hai: phone ka network toot jaye tab bhi jawab save hota hai."""
    micros, started = None, False
    try:
        async with llm.stream(APP_NAME, history, u["id"]) as s:
            started = True
            async for piece in s.text_stream:
                out.put_nowait({"text": piece})
            msg = await s.get_final_message()
        micros = llm.cost(msg)
        answer = "".join(b.text for b in msg.content if b.type == "text").replace("\0", "")
        if msg.stop_reason == "refusal":
            return out.put_nowait({"error": "Is sawaal ka jawab nahi diya ja sakta. Ise alag tarike se poochhein."})
        if not answer.strip():
            return out.put_nowait({"error": "Jawab nahi ban paya. Phir se bhejein."})
        cid = await asyncio.to_thread(save, u, chat_id, text, answer)
        out.put_nowait({"done": str(cid) if cid else None, "cut": msg.stop_reason == "max_tokens"})
    except anthropic.APIError as e:
        if not started:
            micros = 0
        # Sirf type aur request ID. User ka message log me nahi jaana chahiye.
        log.error("Claude API: %s status=%s request=%s", type(e).__name__, getattr(e, "status_code", None),
                  getattr(e, "request_id", None))
        out.put_nowait({"error": "AI service se jawab nahi aaya. Thodi der me phir try karein."})
    except Exception as e:
        log.error("Jawab banane me gadbad: %s", type(e).__name__)
        out.put_nowait({"error": "Kuch gadbad ho gayi. Phir se bhejein."})
    finally:
        try:
            await asyncio.to_thread(settle, usage_id, micros)
        finally:
            out.put_nowait(None)


@app.post("/api/ask")
async def ask(body: Ask, u: User):
    text = body.text.replace("\0", "")
    if not text:
        raise HTTPException(422, "Message khaali hai")
    history, usage_id = await asyncio.to_thread(reserve, u, body.chat_id, text)
    out = asyncio.Queue()
    task = asyncio.create_task(generate(u, body.chat_id, text, history, usage_id, out))
    _running.add(task); task.add_done_callback(_running.discard)

    async def lines():
        while True:
            try:
                item = await asyncio.wait_for(out.get(), 15)
            except TimeoutError:
                item = {}                       # sochne me der lage to proxy connection band na kare
            if item is None:
                return
            yield json.dumps(item, ensure_ascii=False) + "\n"
    return StreamingResponse(lines(), media_type="application/x-ndjson", headers={"X-Accel-Buffering": "no"})


@app.get("/api/chats")
def chats(u: User):
    with db.tx(u["id"]) as c:
        return dict(chats=c.execute("SELECT id, title FROM chats ORDER BY updated_at DESC LIMIT 200").fetchall(),
                    used=used_percent(c, u))


@app.get("/api/chats/{cid}")
def chat(cid: UUID, u: User):
    with db.tx(u["id"]) as c:
        if not c.execute("SELECT 1 FROM chats WHERE id=%s", (cid,)).fetchone():
            raise HTTPException(404, "Chat nahi mili")
        return c.execute("SELECT role, content FROM messages WHERE chat_id=%s ORDER BY id", (cid,)).fetchall()


@app.delete("/api/chats/{cid}")
def delete_chat(cid: UUID, u: User):
    with db.tx(u["id"]) as c:
        if not c.execute("DELETE FROM chats WHERE id=%s", (cid,)).rowcount:
            raise HTTPException(404, "Chat nahi mili")
    return {"ok": True}


# ---------- pages ----------

@app.get("/")
@app.get("/c/{cid}")
def home(request: Request):
    u = session_user(request)
    if not u:
        return RedirectResponse("/login", 303)
    return tpl.TemplateResponse(request, "chat.html", {"u": u})


@app.get("/login")
def login_page(request: Request):
    return tpl.TemplateResponse(request, "auth.html", {"mode": "login"})


@app.get("/signup")
def signup_page(request: Request):
    return tpl.TemplateResponse(request, "auth.html", {"mode": "signup"})


@app.get("/privacy")
def privacy(request: Request):
    return tpl.TemplateResponse(request, "privacy.html", {})


@app.get("/healthz")
def healthz():
    with db.tx() as c:
        c.execute("SELECT 1")
    return {"ok": True}
