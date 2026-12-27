import csv
import hashlib
import hmac
import io
import json
import os
import secrets
import time
import zipfile
from collections import defaultdict, deque
from contextlib import asynccontextmanager
from decimal import Decimal
from pathlib import Path
from typing import Annotated, Literal
from uuid import UUID

import psycopg
from fastapi import Depends, FastAPI, HTTPException, Request, Response
from fastapi.concurrency import run_in_threadpool
from fastapi.responses import JSONResponse, RedirectResponse
from fastapi.staticfiles import StaticFiles
from fastapi.templating import Jinja2Templates
from pydantic import BaseModel, Field, StringConstraints

from . import analysis, copy, db, importer

HERE = Path(__file__).parent
NOTICE = "2026-12-draft"
SESSION_DAYS = 14
SECURE = os.environ.get("COOKIE_SECURE", "1") == "1"
INVITE = os.environ.get("INVITE_CODE", "")        # set hai to signup sirf is code se
PAGE = 50
TAGS = ["Plan ke mutabik", "FOMO", "Gussa", "News", "Bore ho raha tha"]


@asynccontextmanager
async def lifespan(_):
    db.open_pool()
    yield
    db.pool.close()


app = FastAPI(lifespan=lifespan, docs_url=None, redoc_url=None, openapi_url=None)
app.mount("/static", StaticFiles(directory=HERE / "static"), name="static")
tpl = Jinja2Templates(directory=HERE / "templates")


def inr(x):
    """1234567.8 -> ₹12,34,568 (Indian grouping)"""
    if x is None:
        return "–"
    n = int(Decimal(x).to_integral_value(rounding="ROUND_HALF_UP"))
    s = str(abs(n)); head, tail = s[:-3], s[-3:]
    while head:
        tail, head = head[-2:] + "," + tail, head[:-2]
    return ("−" if n < 0 else "") + "₹" + tail


tpl.env.filters["inr"] = inr
tpl.env.filters["num"] = lambda x: f"{Decimal(x).normalize():f}"
tpl.env.globals.update(BUCKETS=copy.BUCKETS, STATUS=copy.STATUS, TAGS=TAGS)


@app.middleware("http")
async def guard(request: Request, call_next):
    # Doosri site ye header bina CORS preflight ke nahi bhej sakti, aur CORS band hai.
    if request.method not in ("GET", "HEAD") and request.headers.get("x-journal") != "1":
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
        r = c.execute("""SELECT u.id, u.email FROM sessions s JOIN users u ON u.id = s.user_id
                         WHERE token_hash=%s AND expires_at > now()""",
                      (hashlib.sha256(tok.encode()).digest(),)).fetchone()
    if not r:
        return None
    with db.tx(r["id"]) as c:
        r["account_id"] = c.execute("SELECT id FROM accounts ORDER BY id LIMIT 1").fetchone()["id"]
        r["consent"] = bool(c.execute("""SELECT 1 FROM consents WHERE purpose='trade_analysis'
                                         AND withdrawn_at IS NULL""").fetchone())
    return r


def current(request: Request):
    u = session_user(request)
    if not u:
        raise HTTPException(401, "Login karein")
    return u


def consented(u=Depends(current)):
    if not u["consent"]:
        raise HTTPException(403, "Trade analysis ki consent band hai. Settings me chalu kar sakte hain.")
    return u


User = Annotated[dict, Depends(current)]
Active = Annotated[dict, Depends(consented)]
Email = Annotated[str, StringConstraints(strip_whitespace=True, to_lower=True, max_length=254,
                                         pattern=r"^[^@\s]+@[^@\s]+\.[^@\s]+$")]


class Signup(BaseModel):
    email: Email
    password: str = Field(min_length=10, max_length=200)
    invite: str = Field("", max_length=200)
    adult: Literal[True]
    consent: Literal[True]


class Login(BaseModel):
    email: Email
    password: str = Field(max_length=200)


class Password(BaseModel):
    password: str = Field(max_length=200)


class Consent(BaseModel):
    granted: bool


Price = Annotated[Decimal, Field(ge=0, max_digits=18, decimal_places=4)]


class Opening(BaseModel):
    symbol: Annotated[str, StringConstraints(strip_whitespace=True, to_upper=True, min_length=1, max_length=60)]
    exchange: Literal["NSE", "BSE", "NFO", "BFO", "MCX", "CDS"]
    segment: Literal["EQ", "FO", "CDS", "COM"]
    signed_qty: Annotated[Decimal, Field(max_digits=18, decimal_places=4)]
    avg_price: Price


class Annotation(BaseModel):
    tags: list[str] = []
    note: str = Field("", max_length=4000)
    excluded: bool = False
    final_price: Price | None = None


@app.exception_handler(psycopg.errors.UniqueViolation)
async def dup(_, __):
    return JSONResponse({"detail": "Ye pehle se maujood hai"}, 409)


@app.post("/signup")
def signup(body: Signup, request: Request, response: Response):
    throttle(("signup", request.client.host), 20)
    if INVITE and not hmac.compare_digest(body.invite.strip().encode(), INVITE.encode()):
        raise HTTPException(403, "Invite code galat hai")
    with db.tx() as c:
        uid = c.execute("INSERT INTO users (email, password_hash, is_adult) VALUES (%s,%s,true) RETURNING id",
                        (body.email, hash_pw(body.password))).fetchone()["id"]
        c.execute("SELECT set_config('app.user_id', %s, true)", (str(uid),))
        c.execute("INSERT INTO accounts (user_id, label) VALUES (%s, 'Zerodha')", (uid,))
        c.execute("INSERT INTO consents (user_id, purpose, notice_version) VALUES (%s,'trade_analysis',%s)", (uid, NOTICE))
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


# ---------- import ----------

async def read_csv(request: Request) -> bytes:
    """Raw body, multipart nahi: multipart badi file ko disk par likhta hai, aur filename bhi laata hai."""
    buf = bytearray()
    async for chunk in request.stream():
        buf += chunk
        if len(buf) > importer.MAX_BYTES:
            raise HTTPException(413, "File 10 MB se badi hai. Chhoti date range chunein.")
    return bytes(buf)


class Preview(Exception):
    pass


def do_import(u, data, commit):
    try:
        p = importer.parse(data)
    except importer.ImportError_ as e:
        raise HTTPException(422, str(e)) from None
    days = [r[8] for r in p.rows]
    out = dict(total=p.total, rejected=len(p.rejects), first=min(days, default=None), last=max(days, default=None),
               rejects=[dict(line=n, reason=r) for n, r in p.rejects[:50]])
    if commit and not p.rows:
        raise HTTPException(422, "Koi bhi row import nahi ho sakti.")
    try:
        with db.tx(u["id"]) as c:
            analysis.lock(c, u["account_id"])
            iid = c.execute("""INSERT INTO imports (user_id, account_id, status, rows_total, rows_rejected)
                               VALUES (%s,%s,'committed',%s,%s) RETURNING id""",
                            (u["id"], u["account_id"], p.total, len(p.rejects))).fetchone()["id"]
            added = db.bulk_insert(c, "fills", ("user_id", "account_id", "import_id", *importer.COLUMNS),
                                   ((u["id"], u["account_id"], iid, *r) for r in p.rows), "ON CONFLICT DO NOTHING")
            out |= dict(added=added, duplicate=len(p.rows) - added)
            if not commit:
                raise Preview               # rollback: preview kuch save nahi karta
            c.execute("UPDATE imports SET rows_added=%s, rows_duplicate=%s WHERE id=%s", (added, out["duplicate"], iid))
            analysis.run(c, u["id"], u["account_id"])
    except Preview:
        pass
    return out


@app.post("/imports/preview")
async def preview(request: Request, u: Active):
    return await run_in_threadpool(do_import, u, await read_csv(request), False)


@app.post("/imports")
async def commit(request: Request, u: Active):
    return await run_in_threadpool(do_import, u, await read_csv(request), True)


@app.delete("/imports/{iid}")
def delete_import(iid: UUID, u: User):
    with db.tx(u["id"]) as c:
        analysis.lock(c, u["account_id"])
        if not c.execute("DELETE FROM imports WHERE id=%s", (iid,)).rowcount:
            raise HTTPException(404, "Import nahi mila")
        c.execute("DELETE FROM analysis_runs WHERE account_id=%s", (u["account_id"],))
        if u["consent"]:
            analysis.run(c, u["id"], u["account_id"])
    return {"ok": True}


def own_account(aid, u):
    if aid != u["account_id"]:
        raise HTTPException(404, "Account nahi mila")


@app.put("/accounts/{aid}/opening-positions")
def put_openings(aid: UUID, body: list[Opening], u: Active):
    own_account(aid, u)
    if len(body) > 500:
        raise HTTPException(422, "500 se zyada positions nahi")
    for o in body:
        if o.signed_qty == 0 or (o.segment == "EQ" and o.signed_qty < 0):
            raise HTTPException(422, f"{o.symbol}: quantity galat hai. Equity me short position raat bhar nahi rehti.")
    with db.tx(u["id"]) as c:
        analysis.lock(c, aid)
        first = c.execute("SELECT min(trade_date) AS d FROM fills WHERE account_id=%s", (aid,)).fetchone()["d"]
        if body and not first:
            raise HTTPException(422, "Pehle tradebook import karein")
        c.execute("DELETE FROM opening_positions WHERE account_id=%s", (aid,))
        for o in body:
            c.execute("INSERT INTO opening_positions VALUES (%s,%s,%s,%s,%s,%s,%s,%s)",
                      (aid, u["id"], o.exchange, o.segment, o.symbol, o.signed_qty, o.avg_price, first))
        analysis.run(c, u["id"], aid)
    return {"ok": True}


# ---------- findings aur trades ----------

def get_findings(c, aid):
    order = list(copy.TITLES)
    rows = c.execute("""SELECT f.* FROM findings f JOIN analysis_runs r ON r.id=f.run_id
                        WHERE r.account_id=%s""", (aid,)).fetchall()
    rank = {"pattern": 0, "no_pattern": 1, "not_enough_data": 2}
    return sorted(map(copy.card, rows), key=lambda x: (rank[x["verdict"]], order.index(x["detector"]), x["scope"]))


def get_episodes(c, aid, finding, status, page):
    where, args = "r.account_id=%s", [aid]
    if finding:
        where += (" AND e.episode_key IN (SELECT unnest(episode_keys) FROM findings f"
                  " WHERE f.run_id=e.run_id AND f.detector=%s)")
        args.append(finding)
    if status:
        where += " AND e.status=%s"; args.append(status)
    return c.execute(f"""SELECT e.*, a.tags, a.note, a.excluded, a.final_price, count(*) OVER () AS total
        FROM episodes e JOIN analysis_runs r ON r.id=e.run_id
        LEFT JOIN annotations a ON a.account_id=r.account_id AND a.episode_key=e.episode_key
        WHERE {where} ORDER BY e.opened_at DESC, e.episode_key LIMIT %s OFFSET %s""",
                     (*args, PAGE, (page - 1) * PAGE)).fetchall()


@app.get("/accounts/{aid}/findings")
def findings(aid: UUID, u: Active):
    own_account(aid, u)
    with db.tx(u["id"]) as c:
        return get_findings(c, aid)


PageNo = Annotated[int, Field(ge=1, le=100_000)]


@app.get("/accounts/{aid}/episodes")
def episodes(aid: UUID, u: Active, finding: str = "", status: str = "", page: PageNo = 1):
    own_account(aid, u)
    with db.tx(u["id"]) as c:
        rows = get_episodes(c, aid, finding, status, page)
    return [{k: v for k, v in r.items() if k not in ("user_id", "run_id")} for r in rows]


@app.patch("/episodes/{key}/annotation")
def annotate(key: str, body: Annotation, u: Active):
    if set(body.tags) - set(TAGS):
        raise HTTPException(422, "Ye tag nahi hai")
    with db.tx(u["id"]) as c:
        analysis.lock(c, u["account_id"])
        if not c.execute("SELECT 1 FROM episodes WHERE episode_key=%s", (key,)).fetchone():
            raise HTTPException(404, "Trade nahi mila")
        old = c.execute("SELECT excluded, final_price FROM annotations WHERE account_id=%s AND episode_key=%s",
                        (u["account_id"], key)).fetchone() or dict(excluded=False, final_price=None)
        c.execute("""INSERT INTO annotations (account_id, user_id, episode_key, tags, note, excluded, final_price)
                     VALUES (%s,%s,%s,%s,%s,%s,%s) ON CONFLICT (account_id, episode_key) DO UPDATE SET
                     tags=excluded.tags, note=excluded.note, excluded=excluded.excluded, final_price=excluded.final_price""",
                  (u["account_id"], u["id"], key, body.tags, body.note.replace("\0", ""), body.excluded, body.final_price))
        if (old["excluded"], old["final_price"]) != (body.excluded, body.final_price):
            analysis.run(c, u["id"], u["account_id"])
    return {"ok": True}


# ---------- user ka data ----------

@app.post("/me/consent")
def set_consent(body: Consent, u: User):
    with db.tx(u["id"]) as c:
        analysis.lock(c, u["account_id"])
        if body.granted and not u["consent"]:
            c.execute("INSERT INTO consents (user_id, purpose, notice_version) VALUES (%s,'trade_analysis',%s)", (u["id"], NOTICE))
            analysis.run(c, u["id"], u["account_id"])
        elif not body.granted:
            c.execute("UPDATE consents SET withdrawn_at=now() WHERE purpose='trade_analysis' AND withdrawn_at IS NULL")
            c.execute("DELETE FROM analysis_runs WHERE account_id=%s", (u["account_id"],))
    return {"ok": True}


def safe(v):
    """Text cell spreadsheet formula na ban jaye."""
    return "'" + v if isinstance(v, str) and v[:1] in ("=", "+", "-", "@", "\t", "\r") else v


@app.get("/me/export")
def export(u: User):
    buf = io.BytesIO()
    with db.tx(u["id"]) as c, zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        for t in ("fills", "imports", "opening_positions", "episodes", "annotations", "consents"):
            cur = c.execute(psycopg.sql.SQL("SELECT * FROM {}").format(psycopg.sql.Identifier(t)))
            s = io.StringIO(); w = csv.writer(s)
            w.writerow([d.name for d in cur.description])
            for r in cur:
                w.writerow([safe("; ".join(v) if isinstance(v, list) else v) for v in r.values()])
            z.writestr(t + ".csv", s.getvalue())
        z.writestr("findings.json", json.dumps(get_findings(c, u["account_id"]), ensure_ascii=False, indent=1))
        z.writestr("account.json", json.dumps({"email": u["email"]}))
    return Response(buf.getvalue(), media_type="application/zip",
                    headers={"Content-Disposition": 'attachment; filename="trade-journal-export.zip"'})


@app.delete("/me")
def delete_me(body: Password, response: Response, u: User):
    throttle(("login", u["email"]))
    with db.tx(u["id"]) as c:
        h = c.execute("SELECT password_hash FROM users WHERE id=%s", (u["id"],)).fetchone()["password_hash"]
        if not check_pw(body.password, h):
            raise HTTPException(401, "Password galat hai")
        c.execute("DELETE FROM users WHERE id=%s", (u["id"],))
    response.delete_cookie("sid")
    return {"ok": True}


# ---------- pages ----------

@app.get("/healthz")
def healthz():
    with db.tx() as c:
        c.execute("SELECT 1")
    return {"ok": True}


def page(request, name, u=None, **kw):
    return tpl.TemplateResponse(request, name, dict(u=u, path=request.url.path, **kw))


@app.get("/")
def home(request: Request):
    u = session_user(request)
    if not u:
        return page(request, "welcome.html")
    if not u["consent"]:
        return RedirectResponse("/settings", 303)
    with db.tx(u["id"]) as c:
        s = c.execute("""SELECT count(*) AS n, count(*) FILTER (WHERE status='closed') AS closed,
            sum(gross_pnl) AS pnl, min(opened_at) AS first, max(opened_at) AS last,
            count(*) FILTER (WHERE status='unmatched') AS unmatched,
            count(*) FILTER (WHERE status='expired_unpriced') AS expired FROM episodes""").fetchone()
        r = c.execute("SELECT params FROM analysis_runs WHERE account_id=%s", (u["account_id"],)).fetchone()
        return page(request, "dashboard.html", u, s=s, cards=get_findings(c, u["account_id"]),
                    stale=int(r["params"]["stale_openings"]) if r else 0)


@app.get("/login")
def login_page(request: Request):
    return page(request, "login.html")


@app.get("/signup")
def signup_page(request: Request):
    return page(request, "signup.html", invite=bool(INVITE))


@app.get("/privacy")
def privacy(request: Request):
    return page(request, "privacy.html", session_user(request))


@app.get("/import")
def import_page(request: Request):
    u = session_user(request)
    if not u or not u["consent"]:
        return RedirectResponse("/settings" if u else "/login", 303)
    with db.tx(u["id"]) as c:
        return page(request, "import.html", u,
                    imports=c.execute("SELECT * FROM imports ORDER BY created_at DESC").fetchall(),
                    openings=c.execute("SELECT * FROM opening_positions ORDER BY symbol").fetchall())


@app.get("/trades")
def trades(request: Request, finding: str = "", status: str = "", page_no: PageNo = 1):
    u = session_user(request)
    if not u or not u["consent"]:
        return RedirectResponse("/settings" if u else "/login", 303)
    if finding not in copy.TITLES:
        finding = ""
    if status not in copy.STATUS:
        status = ""
    with db.tx(u["id"]) as c:
        rows = get_episodes(c, u["account_id"], finding, status, page_no)
    total = rows[0]["total"] if rows else 0
    return page(request, "trades.html", u, rows=rows, total=total, finding=finding, status=status,
                title=copy.TITLES.get(finding), page_no=page_no, more=page_no * PAGE < total)


@app.get("/settings")
def settings(request: Request):
    u = session_user(request)
    return page(request, "settings.html", u) if u else RedirectResponse("/login", 303)
