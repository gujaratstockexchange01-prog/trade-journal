# AI chat app

Claude/ChatGPT jaisi chat website, aapke apne naam se. Jawab Claude API se aate hain. Trade Journal se bilkul alag:
apna database, apna login, apna deploy. Naam `APP_NAME` se badalta hai ("Saathi" sirf placeholder hai).

## Kya hai

- Signup, login, invite code, account delete
- Jawab likhte-likhte dikhta hai. Network toot jaye tab bhi poora jawab save hota hai.
- Purani chats, desktop aur mobile, light aur dark
- Kharche ki do limits: har user ki roz ki, aur poori site ki roz ki

## Chalana

Python 3.13 aur PostgreSQL 16 chahiye. Saari commands repo ke root se.

```sh
python3 -m venv .venv && .venv/bin/pip install -r chat/requirements-dev.txt
createdb chat

export ADMIN_DATABASE_URL=postgresql://OWNER@localhost/chat       # sirf schema banane ke liye
export APP_DB_PASSWORD=koi-lamba-password
.venv/bin/python -m chat.db

export DATABASE_URL=postgresql://chat_app:$APP_DB_PASSWORD@localhost/chat
export COOKIE_SECURE=0                                            # sirf local http par
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
.venv/bin/uvicorn chat.main:app --no-access-log
```

Bina API key ke UI dekhna ho: ek terminal me `python -m chat.tests.fake_claude` chalayein, aur app ko
`ANTHROPIC_BASE_URL=http://127.0.0.1:8099 ANTHROPIC_API_KEY=nakli` ke saath.

## Settings

| Variable | Default | Matlab |
|---|---|---|
| `USER_DAILY_USD` | 0.25 | Ek user ka roz ka kharcha. Aakhri message ise thoda paar kar sakta hai. |
| `SITE_DAILY_USD` | 5 | Sab users ka milakar roz ka kharcha. Iske baad site jawab dena band kar deti hai. |
| `INVITE_CODE` | khaali | Set ho to signup sirf is code se |
| `MODEL`, `EFFORT` | `chat/llm.py` me | Model aur kitna sochna hai. Sasta model kharcha ghatata hai. |

Kisi ek user ki limit badhana: `UPDATE users SET daily_micros = 2000000 WHERE email = '...'` ($2 roz).

App ki limit ke saath Claude Console me bhi monthly spend limit zaroor lagayein.

## Deploy (Render)

Naya Blueprint banayein, **Blueprint Path** me `chat/render.yaml` likhein. Render `ANTHROPIC_API_KEY` poochhega.
Invite code **chat-app > Environment > INVITE_CODE** me milega.

## Tests

```sh
createdb chat_test      # tests iska saara data mita dete hain
TEST_ADMIN_URL=postgresql://SUPERUSER@localhost/chat_test .venv/bin/python -m pytest chat
```

## Public launch se pehle baaki

- Email verification aur password reset. Bina iske ek aadmi kai accounts bana kar free limit kai baar le sakta hai.
- Payment (jaise Razorpay). `users.daily_micros` paid plan ke liye taiyaar hai.
- Privacy notice ka vakeel se review, aur terms of service.
- Paid database aur backups. Free database seemit samay ke baad delete hota hai.
- Login rate limit ek process ki memory me hai. Ek se zyada server par shared store chahiye.
