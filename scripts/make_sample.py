"""Nakli tradebook CSV banata hai. Symbols aur trades dono farzi hain, aur pattern jaanboojhkar dala gaya hai."""
import csv, random, sys
from datetime import date, datetime, timedelta
from pathlib import Path

HEAD = "symbol,isin,trade_date,exchange,segment,series,trade_type,auction,quantity,price,trade_id,order_id,order_execution_time".split(",")


def make(segment, days, seed, reactive=True):
    rng, rows, n = random.Random(seed), [], 0
    def add(sym, side, qty, price, t, exp):
        nonlocal n; n += 1
        rows.append([sym, "", t.date(), "NSE", segment, "EQ" if segment == "EQ" else "", side, "false", qty,
                     f"{price:.2f}", f"{seed}{n:07}", f"{seed}9{n:09}", t.isoformat()] + ([exp] if segment == "FO" else []))
    d = date(2025, 10, 1); lost_day = False
    for _ in range(days):
        while d.weekday() > 4: d += timedelta(1)
        exp = d + timedelta((1 - d.weekday()) % 7)
        t, lost, pnl = datetime(d.year, d.month, d.day, 9, 20), False, 0
        for _ in range(rng.randint(3, 6) + (3 if reactive and lost_day else 0)):
            hot = reactive and lost
            t += timedelta(seconds=int(rng.expovariate(1 / (150 if hot else 900))) + 5)
            qty = max(1, int(rng.lognormvariate(4, .35) * (1.9 if hot else 1)))
            if segment == "FO": qty *= 50
            sym = f"DEMO{exp:%y%b}{rng.choice([100, 200])}{rng.choice(['CE', 'PE'])}".upper() + f"" if segment == "FO" else rng.choice(["DEMOA", "DEMOB", "DEMOC"])
            p = rng.uniform(80, 200); lost = rng.random() < .52
            hold = timedelta(seconds=int(rng.expovariate(1 / (1300 if lost else 600))) + 10)
            add(sym, "buy", qty, p, t, exp); t += hold
            q = p * (1 - rng.uniform(.002, .02) if lost else 1 + rng.uniform(.002, .02))
            pnl += (q - p) * qty; add(sym, "sell", qty, q, t, exp)
        lost_day = pnl < 0; d += timedelta(1)
    return HEAD + (["expiry_date"] if segment == "FO" else []), rows


def write(path, segment, days, seed, extra=()):
    head, rows = make(segment, days, seed)
    with open(path, "w", newline="") as f:
        w = csv.writer(f); w.writerow(head); w.writerows([*extra, *rows])


if __name__ == "__main__":
    out = Path(__file__).parent.parent / "samples"
    write(out / "sample-eq.csv", "EQ", 90, 1, [["DEMOHOLD", "", "2025-10-01", "NSE", "EQ", "EQ", "sell", "false", 10, "250.00", "77", "77", "2025-10-01T09:16:00"]])
    write(out / "sample-fo.csv", "FO", 60, 2, [["DEMO25OCT900CE", "", "2025-10-01", "NSE", "FO", "", "buy", "false", 50, "12.00", "78", "78", "2025-10-01T09:17:00", "2025-10-07"]])
