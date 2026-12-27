"""Fills se episodes, aur episodes se behaviour findings. Koi market price input nahi."""
from collections import defaultdict
from dataclasses import dataclass, field
from datetime import date, datetime
from decimal import Decimal
from math import exp, lgamma
from statistics import median

P = dict(size_window=30, min_baseline=20, size_pct=0.90, size_mult=1.25,
         gap_window=50, gap_pct=0.20, alpha=0.01, min_group=20,
         day_window=20, busy_pct=0.80, busy_extra=2,
         slice_secs=60, add_adverse=Decimal("0.01"), add_rate=0.20, hold_ratio=1.5)

@dataclass
class Fill:
    symbol: str; exchange: str; segment: str; side: str
    qty: Decimal; price: Decimal; at: datetime
    trade_id: str; order_id: str; expiry: date | None = None
    carried: bool = False      # file se pehle ki position, user ne bhari

@dataclass
class Episode:
    key: str; symbol: str; bucket: str; direction: int; opened_at: datetime
    expiry: date | None = None
    qty: Decimal = Decimal(0); avg: Decimal = Decimal(0)
    open_value: Decimal = Decimal(0); pnl: Decimal = Decimal(0)
    closed_at: datetime | None = None; status: str = "open"
    last_entry_at: datetime | None = None
    entry_orders: set = field(default_factory=set); adverse_adds: int = 0
    entry_qty: Decimal = Decimal(0); carried: bool = False

def bucket_of(f, direction):
    if f.segment.upper() == "EQ": return "EQ"
    if f.symbol.upper().endswith(("CE", "PE")):
        return "OPT_BUY" if direction > 0 else "OPT_SELL"
    return "FUT"

def build_episodes(fills, as_of):
    """as_of = import ki aakhri date. Opening positions synthetic pehli fill ban kar aati hain."""
    out, live = [], {}
    for f in sorted(fills, key=lambda f: (f.at, len(f.trade_id), f.trade_id)):
        # EQ NSE par kharidkar BSE par bik sakta hai, isliye exchange key me nahi.
        k = ("" if f.segment == "EQ" else f.exchange, f.segment, f.symbol)
        e = live.get(k)
        # EQ short raat bhar nahi rehta: iska matlab file se pehle ki holding biki thi.
        if e and e.bucket == "EQ" and e.direction < 0 and e.opened_at.date() < f.at.date():
            e.status = "unmatched"; live.pop(k); e = None
        sign, left = (1 if f.side == "buy" else -1), f.qty
        if e and sign != e.direction:                       # exit
            q = min(left, e.qty)
            e.pnl += (f.price - e.avg) * q * e.direction
            e.qty -= q; left -= q
            if e.qty == 0:
                e.closed_at, e.status = f.at, "closed"; live.pop(k); e = None
        if left == 0: continue
        if e is None:                                       # naya episode (ya flip)
            key = "|".join((*k, f.at.isoformat(), f.trade_id, f.order_id, f.side))
            e = Episode(key, f.symbol, bucket_of(f, sign), sign, f.at, f.expiry,
                        carried=f.carried)
            live[k] = e; out.append(e)
        elif f.order_id not in e.entry_orders:              # naya add order
            worse = (e.avg - f.price) * e.direction
            if ((f.at - e.last_entry_at).total_seconds() > P["slice_secs"]
                    and worse >= e.avg * P["add_adverse"]):
                e.adverse_adds += 1
        if (f.at - e.opened_at).total_seconds() <= P["slice_secs"]:
            e.open_value += left * f.price
        e.avg = (e.avg * e.qty + f.price * left) / (e.qty + left)
        e.qty += left; e.entry_qty += left; e.last_entry_at = f.at; e.entry_orders.add(f.order_id)
    for e in live.values():
        if e.bucket == "EQ" and e.direction < 0: e.status = "unmatched"
        elif e.expiry and e.expiry < as_of: e.status = "expired_unpriced"
    return out

def pct(xs, p):
    xs = sorted(xs); return xs[min(len(xs) - 1, int(p * len(xs)))]

def fisher_greater(a, n1, b, n2):
    """P(group 1 me a ya zyada events), agar dono groups ka asli rate same ho."""
    lc = lambda n, r: lgamma(n + 1) - lgamma(r + 1) - lgamma(n - r + 1)   # log(nCr)
    k, n = a + b, n1 + n2
    return min(1.0, sum(exp(lc(n1, i) + lc(n2, k - i) - lc(n, k))
                        for i in range(a, min(k, n1) + 1) if k - i <= n2))

def after_loss_vs_win(rows):
    """rows: (event hua?, pichhla trade ya din loss tha?, episode key ya date)"""
    loss = [r for r in rows if r[1]]; win = [r for r in rows if not r[1]]
    m = dict(n_loss=len(loss), n_win=len(win))
    if min(len(loss), len(win)) < P["min_group"]:
        return "not_enough_data", m, []
    a, b = sum(r[0] for r in loss), sum(r[0] for r in win)
    p = fisher_greater(a, len(loss), b, len(win))
    m.update(rate_loss=a / len(loss), rate_win=b / len(win), p=p)
    return ("pattern" if p < P["alpha"] else "no_pattern"), m, [r[2] for r in loss if r[0]]

def detect(episodes):
    eps = sorted((e for e in episodes if e.status != "unmatched"), key=lambda e: e.opened_at)
    closed = sorted((e for e in eps if e.status == "closed"), key=lambda e: e.closed_at)
    size_rows, gap_rows, sizes, gaps = [], [], defaultdict(list), []
    i, prev = 0, None
    for e in eps:
        while i < len(closed) and closed[i].closed_at <= e.opened_at:
            prev = closed[i]; i += 1                        # is entry se pehle ka aakhri exit
        if e.carried: continue                              # iski entry ka time pata nahi
        base = sizes[e.bucket][-P["size_window"]:]
        if prev and prev.closed_at.date() == e.opened_at.date():
            gap = (e.opened_at - prev.closed_at).total_seconds()
            if prev.pnl != 0:
                if len(base) >= P["min_baseline"]:
                    big = (e.open_value > pct(base, P["size_pct"])
                           and float(e.open_value) > P["size_mult"] * float(median(base)))
                    size_rows.append((big, prev.pnl < 0, e.key))
                recent = gaps[-P["gap_window"]:]
                if len(recent) >= P["min_baseline"]:
                    gap_rows.append((gap <= pct(recent, P["gap_pct"]), prev.pnl < 0, e.key))
            gaps.append(gap)
        sizes[e.bucket].append(e.open_value)
    res = {("size_up_after_loss", "all"): after_loss_vs_win(size_rows),
           ("fast_reentry_after_loss", "all"): after_loss_vs_win(gap_rows)}

    days, day_pnl = defaultdict(list), defaultdict(Decimal)
    for e in eps:
        if not e.carried: days[e.opened_at.date()].append(e.key)
    for e in closed: day_pnl[e.closed_at.date()] += e.pnl
    counts, day_rows, prev_day = [], [], None
    for d in sorted(days):
        past, n = counts[-P["day_window"]:], len(days[d])
        if len(past) == P["day_window"] and day_pnl[prev_day] != 0:
            busy = n > pct(past, P["busy_pct"]) and n >= median(past) + P["busy_extra"]
            day_rows.append((busy, day_pnl[prev_day] < 0, d))
        counts.append(n); prev_day = d
    v, m, hit = after_loss_vs_win(day_rows)
    res["busy_after_loss_day", "all"] = (v, m, [k for d in hit for k in days[d]])

    closed = [e for e in closed if not e.carried]
    adds = [e.key for e in closed if e.adverse_adds]
    v = ("not_enough_data" if len(closed) < P["min_group"]
         else "pattern" if len(adds) / len(closed) >= P["add_rate"] else "no_pattern")
    res["averaging_down", "all"] = (v, dict(n=len(closed), with_adds=len(adds)), adds)

    for b in sorted({e.bucket for e in closed}):
        hold = lambda s: [(e.closed_at - e.opened_at).total_seconds()
                          for e in closed if e.bucket == b and e.pnl * s > 0]
        L, W = hold(-1), hold(1); m = dict(n_loss=len(L), n_win=len(W)); v = "not_enough_data"
        if min(len(L), len(W)) >= P["min_group"]:
            m["ratio"] = median(L) / max(median(W), 1)
            v = "pattern" if m["ratio"] >= P["hold_ratio"] else "no_pattern"
        res["holding_losers", b] = (v, m, [])
    return res
