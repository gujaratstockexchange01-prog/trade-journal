"""DB aur engine ke beech ka hissa. Har run poora dobara banta hai."""
from datetime import datetime, time
from hashlib import sha256

from psycopg.types.json import Jsonb

from . import engine
from .db import bulk_insert
from .importer import IST

VERSION = "1"


def lock(c, account_id):
    c.execute("SELECT pg_advisory_xact_lock(hashtextextended(%s, 0))", (str(account_id),))


def run(c, user_id, account_id):
    lock(c, account_id)
    rows = c.execute("""SELECT symbol, exchange, segment, side, quantity, price, executed_at, trade_id,
                        order_id, expiry_date, trade_date FROM fills
                        WHERE account_id=%s AND NOT is_auction""", (account_id,)).fetchall()
    c.execute("DELETE FROM analysis_runs WHERE account_id=%s", (account_id,))
    if not rows:
        return
    fills = [engine.Fill(r["symbol"], r["exchange"], r["segment"], r["side"], r["quantity"], r["price"],
                         r["executed_at"], r["trade_id"], r["order_id"], r["expiry_date"]) for r in rows]
    first, last = min(r["trade_date"] for r in rows), max(r["trade_date"] for r in rows)
    expiry = {(r["exchange"], r["symbol"]): r["expiry_date"] for r in rows if r["expiry_date"]}
    stale = 0
    for o in c.execute("SELECT * FROM opening_positions WHERE account_id=%s", (account_id,)).fetchall():
        if first < o["as_of"]:          # baad me purani file aa gayi, ab ye position double count hogi
            stale += 1
            continue
        fills.append(engine.Fill(o["symbol"], o["exchange"], o["segment"],
                                 "buy" if o["signed_qty"] > 0 else "sell", abs(o["signed_qty"]), o["avg_price"],
                                 datetime.combine(o["as_of"], time(0), IST), "opening", "opening",
                                 expiry.get((o["exchange"], o["symbol"])), carried=True))
    eps = engine.build_episodes(fills, last)
    for e in eps:
        e.key = sha256(e.key.encode()).hexdigest()
    notes = {r["episode_key"]: r for r in c.execute(
        "SELECT episode_key, excluded, final_price FROM annotations WHERE account_id=%s", (account_id,))}
    for e in eps:
        n = notes.get(e.key)
        if n and n["final_price"] is not None and e.status == "expired_unpriced":
            e.pnl += (n["final_price"] - e.avg) * e.qty * e.direction
            e.status, e.closed_at = "closed", datetime.combine(e.expiry, time(15, 30), IST)
    found = engine.detect([e for e in eps if not (e.key in notes and notes[e.key]["excluded"])])
    params = {k: float(v) for k, v in engine.P.items()} | {"stale_openings": stale}
    run_id = c.execute("""INSERT INTO analysis_runs (user_id, account_id, engine_version, params)
                          VALUES (%s,%s,%s,%s) RETURNING id""",
                       (user_id, account_id, VERSION, Jsonb(params))).fetchone()["id"]
    bulk_insert(c, "episodes", ("run_id", "user_id", "episode_key", "symbol", "bucket", "direction", "opened_at",
                                "closed_at", "open_value", "entry_qty", "avg_price", "gross_pnl", "carried", "status"),
                [(run_id, user_id, e.key, e.symbol, e.bucket, e.direction, e.opened_at, e.closed_at,
                  round(e.open_value, 4), e.entry_qty, round(e.avg, 4),
                  round(e.pnl, 4) if e.status == "closed" else None, e.carried, e.status) for e in eps])
    with c.cursor() as cur:
        cur.executemany("""INSERT INTO findings (run_id, user_id, detector, scope, verdict, metrics, episode_keys)
                           VALUES (%s,%s,%s,%s,%s,%s,%s)""",
                        [(run_id, user_id, d, s, v, Jsonb(m), keys) for (d, s), (v, m, keys) in found.items()])
