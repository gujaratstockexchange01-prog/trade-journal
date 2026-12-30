"""App band hone par notification (Web Push). Message browser ki key se encrypt hokar Google/Apple/Mozilla ke zariye jaata hai."""
import json
import logging
import os
from base64 import urlsafe_b64encode
from concurrent.futures import ThreadPoolExecutor
from urllib.parse import urlsplit

from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat
from pywebpush import WebPushException, webpush

from . import db

log = logging.getLogger("uvicorn.error")
pool = ThreadPoolExecutor(4, thread_name_prefix="push")
HOSTS = ("fcm.googleapis.com", "push.services.mozilla.com", "push.apple.com", "notify.windows.com")
keys = {}


def b64(b):
    return urlsafe_b64encode(b).rstrip(b"=").decode()


def load_keys():
    """Pehli baar key banti hai, phir hamesha wahi. Key badle to sabke notification band ho jayenge."""
    with db.tx() as c:
        n = ec.generate_private_key(ec.SECP256R1())
        c.execute("INSERT INTO settings VALUES ('vapid', %s) ON CONFLICT DO NOTHING",
                  (b64(n.private_numbers().private_value.to_bytes(32, "big")),))
        keys["private"] = c.execute("SELECT value FROM settings WHERE key = 'vapid'").fetchone()["value"]
    from py_vapid import Vapid
    pub = Vapid.from_string(keys["private"]).public_key
    keys["public"] = b64(pub.public_bytes(Encoding.X962, PublicFormat.UncompressedPoint))


def allowed(endpoint):
    """Server isi URL par request bhejta hai, isliye sirf asli push services."""
    try:
        u = urlsplit(endpoint)
        return (u.scheme == "https" and u.port is None and not u.username
                and any(u.hostname == h or (u.hostname or "").endswith("." + h) for h in HOSTS))
    except ValueError:
        return False


def subs(c, uids):
    return c.execute("""SELECT p.endpoint, p.p256dh, p.auth FROM push_subs p JOIN sessions s USING (token_hash)
                        WHERE p.user_id = ANY(%s) AND s.expires_at > now()""", (uids,)).fetchall()


def send(rows, payload):
    data = json.dumps(payload, ensure_ascii=False).encode()
    for r in rows:
        pool.submit(_send, r, data)


def _send(r, data):
    try:
        webpush(dict(endpoint=r["endpoint"], keys=dict(p256dh=r["p256dh"], auth=r["auth"])), data,
                vapid_private_key=keys["private"], ttl=86400, timeout=10, headers={"Urgency": "high"},
                vapid_claims={"sub": os.environ.get("RENDER_EXTERNAL_URL", "mailto:admin@example.com")})
    except Exception as e:
        code = getattr(getattr(e, "response", None), "status_code", None)
        if isinstance(e, WebPushException) and code in (404, 410):      # app hata diya ya permission band
            with db.tx() as c:
                c.execute("DELETE FROM push_subs WHERE endpoint = %s", (r["endpoint"],))
        else:
            log.warning("push nahi gaya: %s %s", type(e).__name__, code)
