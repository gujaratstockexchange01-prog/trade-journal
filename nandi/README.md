# Nandi

WhatsApp jaisa chat app. Browser me chalta hai aur phone ki home screen par install hota hai.
Trade Journal se bilkul alag hai: apna server, apna database.

**Hai:** 1-se-1 chat, groups (admin, member jodna/hatana), photo, voice message, file (10 MB tak), reply, forward,
reactions, sabke liye delete, tick (bheja / pahuncha / padha), typing, online aur last seen, message search, block,
profile photo, invite link, dark mode, app band hone par notification
(iPhone par sirf Home Screen se kholne par, iOS 16.4+), internet jaane par message ruk kar apne aap bhejna.

**Abhi nahi hai:** voice/video call, status, end-to-end encryption
(server chalane wala messages padh sakta hai), phone number / OTP (login username aur password se hai),
password reset, Play Store app.

## Chalana

Python 3.12+ aur PostgreSQL 16 chahiye. Ye commands `nandi/` folder ke andar chalayein.

```sh
python3 -m venv .venv && .venv/bin/pip install -r requirements-dev.txt
createdb nandi
export DATABASE_URL=postgresql://USER:PASSWORD@localhost/nandi
export COOKIE_SECURE=0            # sirf local http par
.venv/bin/uvicorn server.main:app --ws-max-size 65536
```

http://localhost:8000 kholein. Do logon ki chat dekhne ke liye doosra account incognito window me banayein.

## Online (Render)

Render par **New > Blueprint**, ye repo chunein, aur **Blueprint Path** me `nandi/render.yaml` likhein.
Signup ka invite code **nandi > Environment > INVITE_CODE** me milega.

- Free database seemit samay ke baad delete hota hai, backup nahi hota, aur Render ek workspace me ek hi free
  database deta hai. Trade Journal pehle se free database le raha ho to Nandi ke liye paid plan chahiye.
- Photo aur voice bhi database me hain. Zyada users par inhe object storage (S3 jaisa) me le jaana hoga.
- Ek hi server process chalayein. Live connections memory me hain, zyada process ke liye Redis chahiye.

**Doosre app ka database share karna:** `server/setup_shared.py` ek baar chalane se usi database me `nandi` schema aur
`nandi_app` login banta hai, jise doosre app ki tables nahi dikhti. Tarika us file ke upar likha hai. Database band hua
to dono apps band honge.

## Tests

```sh
createdb nandi_test               # tests iska saara data mita dete hain
TEST_DATABASE_URL=postgresql://USER:PASSWORD@localhost/nandi_test .venv/bin/python -m pytest
```
