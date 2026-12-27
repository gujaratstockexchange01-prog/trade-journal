# CSV Trade Journal: Phase 1 spec

Version 0.2, 27 Dec 2026. Code: `trade-journal/`. Public product, India. Broker: pehle sirf Zerodha.

## 1. Product kya hai

User apni Zerodha tradebook CSV upload karta hai. App uske **ho chuke trades** me behaviour patterns dikhata hai: loss ke baad size badhana, jaldi re-entry, loss wale din ke agle din zyada trading, averaging down, aur losers ko winners se zyada der hold karna.

**Phase 1 me hai:** signup, CSV import, trade grouping, 5 detectors, trade par notes/tags, data export aur delete.

**Phase 1 me nahi hai:** paper trading, live ya delayed market prices, charts, broker login, signals, stock tips, leaderboard, prizes, social sharing, XLSX upload, AI coach.

## 2. Compliance rules (product requirements ki tarah)

Ye legal opinion nahi hai. Section 10 ke sawal launch se pehle securities lawyer se clear karne hain.

| # | Rule | Kaise check hoga |
|---|---|---|
| C1 | Koi bhi simulated order ya virtual portfolio nahi | Schema aur API me order banane ka koi raasta nahi |
| C2 | Bahar se koi market price nahi. Prices sirf user ki file se | Kisi price source se network call nahi |
| C3 | Output sirf past ke baare me. "Kya kharidein, bechein, kab nikle" kabhi nahi | Saara copy fixed templates se. Free-form AI text nahi |
| C4 | Kisi security ya index par ranking nahi ("aap BANKNIFTY me achhe ho" nahi) | Findings me symbol field hi nahi hai |
| C5 | Symbol sirf user ke apne private trade list me | Public ya share URL hai hi nahi |
| C6 | Paise, prize ya ranking ka koi incentive nahi | Feature maujood nahi |

Kyun:
- C1: SEBI ki [Nov 2024 advisory](https://www.sebi.gov.in/sebi_data/attachdocs/nov-2024/1730717924773.pdf) listed stocks ke price data par public paper trading ko SCRA aur SEBI Act ka violation batati hai.
- C2 se C5: SEBI ka [May 2026 circular](https://www.sebi.gov.in/sebi_data/attachdocs/may-2026/1778242522289.pdf) education me pichhle 30 din ke price data ke saath security ka naam lekar future price, advice ya recommendation dene se rokta hai.

## 3. User flow

1. Signup: email, 18+ confirmation, alag se data consent.
2. "Console > Reports > Tradebook" se CSV download karne ki guide. Zerodha ek baar me [365 din tak](https://support.zerodha.com/category/console/reports/articles/where-can-i-see-all-the-trades-i-ve-taken-for-a-particular-period) deta hai, isliye multiple files allowed hain.
3. Upload, phir **preview**: kitni rows, date range, kitni duplicate, kitni reject aur kyun.
4. Sawal: "File ki start date par koi position open thi?" Haan ho to user instrument, quantity aur average price bharta hai.
5. Confirm, phir analysis.
6. Dashboard: har pattern ka card, uske peeche ke trades, aur "itna data kaafi nahi" wali state.
7. Trade par note ya tag (plan ke mutabik, FOMO, gussa, news).
8. Settings: export, ek import delete, poora account delete.

## 4. CSV import

### Columns

Zerodha ka official header document nahi mila, aur third-party sources aapas me match nahi karte. Isliye mapping **column ke naam se** hogi, position se nahi. **Build ka pehla kaam: asli EQ aur F&O files se ye table confirm karna.**

| Field | Accepted names | Zaroori |
|---|---|---|
| symbol | `symbol`, `tradingsymbol` | Haan |
| trade_date | `trade_date` | Haan |
| exchange, segment | `exchange`, `segment` | Haan |
| side | `trade_type` (`buy`/`sell`) | Haan |
| quantity, price | `quantity`, `price` | Haan |
| trade_id, order_id | `trade_id`, `order_id` | Haan |
| executed_at | `order_execution_time` | Haan. Iske bina gap wale detectors nahi chalte |
| isin, series, auction, expiry_date | same naam | Nahi |

### Rules

- Header trim aur lowercase. Zaroori column na ho to poori file reject, missing column ka naam batakar.
- IDs hamesha text, taaki leading zero ya bade number kharab na hon. Quantity aur price `Decimal`, float nahi.
- Time ko IST maana jaye.
- `auction` true wali rows store hon, par analysis se bahar rahein.
- **Duplicate:** overlapping date ranges normal hain. Unique key (section 5) par `ON CONFLICT DO NOTHING`.
- Limits: 10 MB, 200,000 rows, sirf UTF-8 CSV.
- Raw file memory me parse ho aur **save na ho**. Filename bhi store ya log na karein, usme client ID ho sakta hai.
- Export me `=`, `+`, `-`, `@` se shuru hone wale text cells escape hon (spreadsheet formula injection).

### File se kya pata nahi chal sakta

| Kami | Product kya karega |
|---|---|
| MIS/CNC column kisi source me nahi mila | EQ me same-day square-off ko intraday maana jayega. Holding bechkar usi din wapas kharidna galti se short dikhega, UI me ye limitation likhi ho |
| File se pehle ki position | User se poocho. Bina match ka EQ sell `unmatched`, P&L se bahar |
| Option expiry par bina trade ke khatam | `expired_unpriced`, P&L se bahar. User final value khud bhar sakta hai |
| Split, bonus | Quantity match nahi karegi. User us trade ko exclude kar sake |
| Brokerage aur taxes | P&L har jagah "gross, charges se pehle" label ho |
| Stop-loss ya plan | "Rule toda" kabhi claim na karein. User tag se bataye |

## 5. DB schema (PostgreSQL 16)

```sql
CREATE TABLE users (
  id          uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  email       text NOT NULL,
  password_hash text NOT NULL,
  is_adult    boolean NOT NULL CHECK (is_adult),
  created_at  timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX users_email_uq ON users (lower(email));

CREATE TABLE sessions (
  token_hash  bytea PRIMARY KEY,
  user_id     uuid NOT NULL REFERENCES users ON DELETE CASCADE,
  expires_at  timestamptz NOT NULL
);

CREATE TABLE consents (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        uuid NOT NULL REFERENCES users ON DELETE CASCADE,
  purpose        text NOT NULL CHECK (purpose IN ('trade_analysis','product_email')),
  notice_version text NOT NULL,
  granted_at     timestamptz NOT NULL DEFAULT now(),
  withdrawn_at   timestamptz
);

-- Broker client ID store nahi hota, sirf user ka diya label.
CREATE TABLE accounts (
  id       uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id  uuid NOT NULL REFERENCES users ON DELETE CASCADE,
  broker   text NOT NULL DEFAULT 'zerodha' CHECK (broker = 'zerodha'),
  label    text NOT NULL,
  UNIQUE (id, user_id)
);

CREATE TABLE imports (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        uuid NOT NULL,
  account_id     uuid NOT NULL,
  status         text NOT NULL CHECK (status IN ('previewed','committed','failed')),
  rows_total     int NOT NULL,
  rows_added     int NOT NULL DEFAULT 0,
  rows_duplicate int NOT NULL DEFAULT 0,
  rows_rejected  int NOT NULL DEFAULT 0,
  created_at     timestamptz NOT NULL DEFAULT now(),
  UNIQUE (id, user_id),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

CREATE TABLE fills (
  id          bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  user_id     uuid NOT NULL,
  account_id  uuid NOT NULL,
  import_id   uuid NOT NULL,
  symbol      text NOT NULL,
  isin        text,
  exchange    text NOT NULL,
  segment     text NOT NULL,
  expiry_date date,
  side        text NOT NULL CHECK (side IN ('buy','sell')),
  quantity    numeric(18,4) NOT NULL CHECK (quantity > 0),
  price       numeric(18,4) NOT NULL CHECK (price >= 0),
  trade_date  date NOT NULL,
  executed_at timestamptz NOT NULL,
  trade_id    text NOT NULL,
  order_id    text NOT NULL,
  is_auction  boolean NOT NULL DEFAULT false,
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE,
  FOREIGN KEY (import_id, user_id) REFERENCES imports (id, user_id) ON DELETE CASCADE,
  UNIQUE (account_id, exchange, segment, trade_date, symbol, trade_id, order_id, side)
);
CREATE INDEX fills_replay_idx ON fills (account_id, symbol, executed_at);

CREATE TABLE opening_positions (
  account_id uuid NOT NULL,
  user_id    uuid NOT NULL,
  exchange   text NOT NULL,
  segment    text NOT NULL,
  symbol     text NOT NULL,
  signed_qty numeric(18,4) NOT NULL CHECK (signed_qty <> 0),
  avg_price  numeric(18,4) NOT NULL CHECK (avg_price >= 0),
  as_of      date NOT NULL,
  PRIMARY KEY (account_id, exchange, segment, symbol),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

-- Derived: har import ya delete ke baad poora dobara banta hai.
CREATE TABLE analysis_runs (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        uuid NOT NULL,
  account_id     uuid NOT NULL,
  engine_version text NOT NULL,
  params         jsonb NOT NULL,
  created_at     timestamptz NOT NULL DEFAULT now(),
  UNIQUE (id, user_id),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

CREATE TABLE episodes (
  run_id      uuid NOT NULL,
  user_id     uuid NOT NULL,
  episode_key text NOT NULL,          -- opening fill se bana stable hash
  symbol      text NOT NULL,
  bucket      text NOT NULL CHECK (bucket IN ('EQ','FUT','OPT_BUY','OPT_SELL')),
  direction   smallint NOT NULL CHECK (direction IN (1,-1)),
  opened_at   timestamptz NOT NULL,
  closed_at   timestamptz,
  open_value  numeric(20,4) NOT NULL,
  entry_qty   numeric(20,4) NOT NULL,
  avg_price   numeric(20,4) NOT NULL,
  gross_pnl   numeric(20,4),
  carried     boolean NOT NULL DEFAULT false,
  status      text NOT NULL CHECK (status IN ('open','closed','unmatched','expired_unpriced')),
  PRIMARY KEY (run_id, episode_key),
  FOREIGN KEY (run_id, user_id) REFERENCES analysis_runs (id, user_id) ON DELETE CASCADE
);

-- symbol column jaan-boojhkar nahi hai (rule C4).
CREATE TABLE findings (
  run_id       uuid NOT NULL,
  user_id      uuid NOT NULL,
  detector     text NOT NULL,
  scope        text NOT NULL DEFAULT 'all',
  verdict      text NOT NULL CHECK (verdict IN ('pattern','no_pattern','not_enough_data')),
  metrics      jsonb NOT NULL,
  episode_keys text[] NOT NULL DEFAULT '{}',
  PRIMARY KEY (run_id, detector, scope),
  FOREIGN KEY (run_id, user_id) REFERENCES analysis_runs (id, user_id) ON DELETE CASCADE
);

-- run se juda nahi, taaki re-analysis me notes na khoyein.
CREATE TABLE annotations (
  account_id  uuid NOT NULL,
  user_id     uuid NOT NULL,
  episode_key text NOT NULL,
  tags        text[] NOT NULL DEFAULT '{}',
  note        text CHECK (length(note) <= 4000),
  excluded    boolean NOT NULL DEFAULT false,
  final_price numeric(18,4) CHECK (final_price >= 0),   -- expired option ki user-bhari value
  PRIMARY KEY (account_id, episode_key),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['consents','accounts','imports','fills','opening_positions',
                           'analysis_runs','episodes','findings','annotations'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
    EXECUTE format($p$CREATE POLICY own_rows ON %I USING
      (user_id = nullif(current_setting('app.user_id', true), '')::uuid)$p$, t);
  END LOOP;
END $$;
```

App har transaction me `SET LOCAL app.user_id = ...` kare aur non-superuser DB role use kare. Superuser par row-level security lagu nahi hoti.

## 6. Trade grouping aur detectors

**Episode** = ek instrument me position zero se khulne se wapas zero hone tak. Detectors isi par chalte hain, individual fills par nahi, kyunki ek order kai fills me bhar sakta hai.

**Do principles:**
1. **Apna baseline, fixed 1.5x nahi.** "Badi size" aur "jaldi entry" user ke apne pichhle trades se tay hoti hai. Sirf us waqt tak ka data use hota hai, future ka nahi.
2. **Loss ke baad vs win ke baad.** Har trader ke kuch trades bade hote hain. Pattern tabhi hai jab ye loss ke baad win ke mukable zyada ho.

| Detector | Kya dekhta hai | Kab "pattern" |
|---|---|---|
| `size_up_after_loss` | Opening value apne pichhle 30 trades ke p90 aur 1.25x median, dono se zyada | Loss ke baad rate win ke baad se zyada, Fisher p < 0.01 |
| `fast_reentry_after_loss` | Exit se agli entry ka gap apne p20 ya kam | Same test |
| `busy_after_loss_day` | Us din ke trades pichhle 20 trading days ke p80 se zyada, aur median se kam se kam 2 zyada | Loss wale din ke agle trading day par rate, win wale din ke baad se zyada. Same test |
| `averaging_down` | Naya order average cost se 1%+ kharab price par, pichhli entry ke 60 sec baad | Kam se kam 20% trades me |
| `holding_losers` | Losers ka median hold time / winners ka | 1.5x ya zyada, har bucket me alag |

Ye saare numbers **starting guesses** hain aur `params` me save hote hain. Beta data par tune karne hain.

### Reference logic (runnable Python)

```python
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
```

DB me `episode_key` is key ka SHA-256 ho. User ne jo episodes exclude kiye hain, unhe `detect` se pehle hatayein.

### Copy templates

- **Pattern:** "Loss ke baad aapke {rate_loss} trades apni normal size se kaafi bade the. Win ke baad {rate_win}. ({n_loss} aur {n_win} trades par)"
- **No pattern:** "Is data me loss ke baad size badhane ka saaf pattern nahi dikha."
- **Kam data:** "Abhi {n_loss} trades hain, kam se kam 20 chahiye."
- **Kabhi nahi:** "revenge trader", "addiction", "itna paisa bach jaata", ya kisi agle trade ki salah.

### Ab tak ki testing

Ye synthetic data par hai, asli traders par nahi. Har simulated trader ke 100 trading days. Neutral 1,000 traders (v0.2 engine), pattern wale 300 (v0.1 engine):

| Detector | Neutral trader par galat pattern | Pattern wale trader par pakda |
|---|---|---|
| `size_up_after_loss` | 0.7% | 300/300 |
| `fast_reentry_after_loss` | 0.7% | 300/300 |
| `busy_after_loss_day` | 0.4% | 297/300 |

Partial exit, flip, unmatched sell, expired option aur averaging down ke basic cases bhi pass hue. Schema PostgreSQL 16 par chala: duplicate fill skip hui, doosre user ko row nahi dikhi, aur account delete par test ki 0 rows bachi.

Bade number ka matlab sirf itna hai ki logic seedhe, saaf patterns pakad leta hai. Asli data kam saaf hoga.

`averaging_down` aur `holding_losers` ke thresholds par statistical test nahi hai, unhe beta me sabse dhyaan se dekhna hai.

## 7. API

| Method | Path | Kaam |
|---|---|---|
| POST | `/imports/preview` | CSV parse, counts aur rejects. Trades abhi save nahi |
| POST | `/imports` | Same file dobara bhejkar commit. Analysis usi request me chalta hai |
| DELETE | `/imports/{id}` | Us import ki fills hatao, re-analyse |
| PUT | `/accounts/{id}/opening-positions` | Pehle se open positions |
| GET | `/accounts/{id}/findings` | Latest run ke cards |
| GET | `/accounts/{id}/episodes?finding=` | Private trade list |
| PATCH | `/episodes/{key}/annotation` | Note, tag, exclude |
| GET | `/me/export` | User ka saara data |
| DELETE | `/me` | Account aur saara data delete |

Preview ke baad file dobara bhejni padti hai, kyunki server raw file nahi rakhta. Overlapping import delete karne par kuch common rows bhi jaati hain, isliye UI doosri file dobara upload karne ko bole.

**Stack:** FastAPI, PostgreSQL 16, server-rendered pages. Background worker abhi nahi hai: 107,615 rows ka import aur analysis 6.6 second me hua. Hosting India region me.

## 8. Privacy aur security

DPDP Rules November 2025 me notify hue. Notice, consent, breach aur user rights wali main duties [18 mahine baad](https://www.tcsa.in/resources/dpdp-rules-2025-implementation-roadmap), yaani May 2027 se hain. January 2026 me ise 12 mahine karne par consultation hua tha, uska result confirm nahi hai. Isliye shuru se comply karein.

- **Kam data:** PAN, client ID, phone, broker password, raw file, filename: kuch nahi lena.
- **Consent:** trade analysis aur marketing email alag-alag. Pre-ticked box nahi. Withdraw karna utna hi aasan jitna dena.
- **Delete:** live DB se turant, backups se 30 din me. Dono baatein notice me likhi hon.
- **Isolation:** row-level security aur API me ownership check, dono.
- **Logs:** trade rows, symbols, notes aur email log me nahi. Error tracker me request body band.
- **Third parties:** trade data kisi analytics, ads ya AI service ko nahi. Data bechna nahi.
- **Baaki:** TLS, encryption at rest, staff access par MFA aur audit log, breach response plan.

## 9. Acceptance tests aur build order

1. **Asli files:** kam se kam 3 logon ki EQ aur F&O files (consent ke saath). Header table confirm. *Iske bina aage nahi.*
2. **Importer:** same file do baar dalne par doosri baar 0 nayi rows. Missing column par saaf error.
3. **Episodes:** partial exit, flip, multi-day, unmatched sell, expired option. P&L Console ke gross realised P&L se match kare. Console ka cost method alag ho (jaise FIFO), to partial exits ka farak samjhakar document karein.
4. **Detectors:** neutral synthetic trader par false pattern 2% se kam. Future trades jodne se purane flags na badlein (poore dinon par check karein, adhe din par nahi).
5. **Isolation:** user A, user B ka koi row API ya DB role se na dekh sake.
6. **UI, export, delete:** delete ke baad user ki 0 rows.
7. **Closed beta:** 20 se 50 users, "ye finding sahi lagi?" feedback, phir thresholds tune.
8. **Lawyer sign-off**, phir public launch.

## 10. Lawyer ke liye sawal

1. Kya sirf user ke apne past trades ka behaviour analysis Investment Adviser ya Research Analyst registration maangta hai?
2. User ki file me pichhle 30 din ke trades ho sakte hain. Kya unhe usi user ko symbol ke saath dikhana May 2026 circular ke against hai?
3. Nov 2024 advisory unregistered platforms ko trading data dene se savdhaan karti hai. Kaunsa disclosure chahiye?
4. Paid subscription lene se in jawabon me kya badalta hai?
5. Phase 2 broker sync ke liye broker agreement ya exchange approval chahiye?

## 11. Abhi tak confirm nahi

- Zerodha CSV ka exact header, aur kya expired options tradebook me aate hain.
- DPDP ki final enforcement date.
- Detector thresholds asli traders par sahi hain ya nahi.
