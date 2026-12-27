# Trade Journal (Phase 1)

Zerodha tradebook CSV se user ke purane trades ke behaviour patterns. Paper trading, live prices, tips: kuch nahi.
Poora design `csv-trade-journal-phase1-spec.md` me hai.

## Chalana

Python 3.12+ aur PostgreSQL 16 chahiye.

```sh
python3 -m venv .venv && .venv/bin/pip install -r requirements-dev.txt
createdb journal

export ADMIN_DATABASE_URL=postgresql://OWNER@localhost/journal    # sirf schema banane ke liye
export APP_DB_PASSWORD=koi-lamba-password
.venv/bin/python -m app.db

export DATABASE_URL=postgresql://journal_app:$APP_DB_PASSWORD@localhost/journal
export COOKIE_SECURE=0                                            # sirf local http par
.venv/bin/uvicorn app.main:app --no-access-log
```

http://127.0.0.1:8000 kholein aur `samples/` ki files import karein. Unke symbols aur trades farzi hain.

## Online (closed beta, Render)

[Render par deploy karein](https://render.com/deploy?repo=https://github.com/gujaratstockexchange01-prog/trade-journal).
`render.yaml` app aur database dono banata hai. Signup ke liye invite code Render dashboard me
**trade-journal > Environment > INVITE_CODE** me milega.

- Server Singapore me hai. Spec India region bolta hai, public launch se pehle ye faisla karna hai.
- Free database seemit samay ke baad delete hota hai aur uska backup nahi hota.

## Tests

```sh
createdb journal_test      # tests iska saara data mita dete hain
TEST_ADMIN_URL=postgresql://SUPERUSER@localhost/journal_test .venv/bin/python -m pytest
```

Isse `journal_app` role pehli baar bane to uska password `test-only` hoga. Dev aur test ke liye alag Postgres rakhna behtar hai.

## Files

| File | Kaam |
|---|---|
| `app/importer.py` | CSV padhna, rows reject karna |
| `app/engine.py` | Trades banana aur 5 detectors |
| `app/analysis.py` | DB se engine chalana |
| `app/copy.py` | User ko dikhne wala findings text |
| `app/main.py` | API, login, pages |
| `app/schema.sql` | Database, row-level security |

## Public launch se pehle baaki

- Asli Zerodha EQ aur F&O files par importer confirm karna, P&L ko Console se milana.
- Securities lawyer ke jawab (spec section 10) aur privacy notice ka review.
- Email verification aur password reset (email service chahiye).
- Login rate limit ek process ki memory me hai. Ek se zyada server par shared store chahiye.
- Hosting, TLS, encrypted backups, 30 din me backup delete.
- Detector thresholds asli users par tune karna.
