import random
from datetime import date, datetime, timedelta
from decimal import Decimal as D
from math import comb

import pytest

from app.engine import Fill, build_episodes, detect, fisher_greater

T, AS_OF = datetime(2026, 1, 5, 10), date(2026, 12, 1)
_n = 0


def F(side, q, p, mins, sym="ABC", seg="EQ", exp=None, ex="NSE", at=None, **k):
    global _n; _n += 1
    return Fill(sym, ex, seg, side, D(q), D(str(p)), at or T + timedelta(minutes=mins), f"{_n}", f"o{_n}", exp, **k)


def shape(fills): return [(e.direction, e.pnl, e.status) for e in build_episodes(fills, AS_OF)]


def test_partial_exit_then_flip():
    assert shape([F("buy", 10, 100, 0), F("sell", 4, 110, 5), F("sell", 10, 90, 9), F("buy", 4, 80, 12)]) == [
        (1, D(-20), "closed"), (-1, D(40), "closed")]


def test_sell_without_buy_is_unmatched():
    assert [s for *_, s in shape([F("sell", 5, 100, 0), F("buy", 5, 90, 3000), F("sell", 5, 95, 6000)])] == ["unmatched", "closed"]


def test_equity_bought_nse_sold_bse():
    assert shape([F("buy", 5, 100, 0), F("sell", 5, 110, 2000, ex="BSE")]) == [(1, D(50), "closed")]


def test_opening_position():
    assert shape([F("buy", 5, 80, -600, carried=True), F("sell", 5, 100, 0)]) == [(1, D(100), "closed")]


def test_expired_option():
    assert shape([F("buy", 5, 100, 0, "X26JAN100CE", "FO", date(2026, 1, 29))])[0][2] == "expired_unpriced"


def test_averaging_down_ignores_slices_and_small_moves():
    e, = build_episodes([F("buy", 5, 100, 0), F("buy", 5, 90, .5), F("buy", 5, 94.9, 5), F("buy", 5, 80, 9), F("sell", 20, 95, 12)], AS_OF)
    assert (e.adverse_adds, e.open_value) == (1, 950)


def test_fisher_matches_exact_and_survives_big_n():
    a, n1, b, n2 = 12, 40, 5, 45; k = a + b
    exact = sum(comb(n1, i) * comb(n2, k - i) for i in range(a, k + 1)) / comb(n1 + n2, k)
    assert fisher_greater(a, n1, b, n2) == pytest.approx(exact)
    assert 0.3 < fisher_greater(5000, 50000, 5000, 50000) < 0.6


def sim(rng, reactive, days=100):
    fs, bad_day = [], False
    for d in range(days):
        t, lost, pnl = datetime(2025, 1, 1, 9, 20) + timedelta(d), False, 0
        for _ in range(rng.randint(3, 7) + (4 if reactive and bad_day else 0)):
            hot = reactive and lost
            t += timedelta(seconds=rng.expovariate(1 / (200 if hot else 1200)) + 1)
            q = int(rng.lognormvariate(4, .4) * (2 if hot else 1)) + 1
            fs.append(F("buy", q, 100, 0, at=t)); t += timedelta(seconds=rng.expovariate(1 / 900) + 1)
            lost = rng.random() < .5; pnl += -q if lost else q
            fs.append(F("sell", q, 99 if lost else 101, 0, at=t))
        bad_day = pnl < 0
    return fs


AFTER = ("size_up_after_loss", "fast_reentry_after_loss", "busy_after_loss_day")


def rate(reactive, n=150):
    hits = dict.fromkeys(AFTER, 0)
    for s in range(n):
        r = detect(build_episodes(sim(random.Random(s), reactive), AS_OF))
        for a in AFTER: hits[a] += r[a, "all"][0] == "pattern"
    return {k: v / n for k, v in hits.items()}


def test_neutral_trader_false_patterns(): assert max(rate(False, 1000).values()) < .02
def test_reactive_trader_found(): assert min(rate(True).values()) > .9


def test_future_trades_never_change_past_flags():
    compared = 0
    for s in range(20):
        fs = sim(random.Random(s), True)
        cut = build_episodes([f for f in fs if f.at.date() < date(2025, 3, 27)], AS_OF); keys = {e.key for e in cut}
        a, b = detect(build_episodes(fs, AS_OF)), detect(cut)
        for k in AFTER:
            if b[k, "all"][0] != "not_enough_data":
                compared += 1; assert {i for i in a[k, "all"][2] if i in keys} == set(b[k, "all"][2])
    assert compared > 40
