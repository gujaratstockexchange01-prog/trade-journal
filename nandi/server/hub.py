"""Live connections. Ek hi server process ke andar chalta hai: do process chalane par Redis jaisa pub/sub chahiye."""
import asyncio
import json

from fastapi.encoders import jsonable_encoder


class Conn:
    def __init__(self, token):
        self.token = token
        self.visible = False        # app is waqt screen par khula hai
        self.queue = asyncio.Queue(maxsize=500)
        self.dead = asyncio.Event()

    def put(self, data):
        try:
            self.queue.put_nowait(data)
        except asyncio.QueueFull:       # bahut slow client: kaat do, wo reconnect karke sync kar lega
            self.dead.set()


class Hub:
    def __init__(self):
        self.loop = None
        self.conns: dict[int, set[Conn]] = {}

    def add(self, uid, conn):
        first = uid not in self.conns
        self.conns.setdefault(uid, set()).add(conn)
        return first

    def remove(self, uid, conn):
        s = self.conns.get(uid, set())
        s.discard(conn)
        if not s:
            self.conns.pop(uid, None)
        return not s

    def online(self, uid):
        return uid in self.conns

    def watching(self, uid):
        return any(c.visible for c in tuple(self.conns.get(uid, ())))

    def push(self, uids, event):
        """Kisi bhi thread se bula sakte hain."""
        data, uids = json.dumps(jsonable_encoder(event), ensure_ascii=False), list(uids)
        self.loop.call_soon_threadsafe(self._push, uids, data)

    def _push(self, uids, data):
        for u in uids:
            for conn in self.conns.get(u, ()):
                conn.put(data)

    def kick(self, uid, token=None):
        def go():
            for conn in self.conns.get(uid, ()):
                if token is None or conn.token == token:
                    conn.dead.set()
        self.loop.call_soon_threadsafe(go)


hub = Hub()
