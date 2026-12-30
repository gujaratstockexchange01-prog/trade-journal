"""Nakli Claude API: asli SDK isse asli jaisi streaming karta hai. Tests aur bina API key ke UI dekhne ke liye."""
import json
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

seen = []                  # aayi hui requests
state = dict(text="Namaste! **Theek** hoon.", stop="end_turn", status=200, delay=0.0, iterations=None)
USAGE = dict(input_tokens=1000, output_tokens=0, cache_creation_input_tokens=0, cache_read_input_tokens=0)


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_POST(self):
        req = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        seen.append(req)
        s = dict(state)
        if s["status"] != 200:
            data = json.dumps(dict(type="error", error=dict(type="invalid_request_error", message="nakli"))).encode()
            self.send_response(s["status"]); self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data))); self.end_headers(); self.wfile.write(data)
            return
        self.send_response(200); self.send_header("Content-Type", "text/event-stream"); self.end_headers()

        def ev(type, **k):
            self.wfile.write(f"event: {type}\ndata: {json.dumps(dict(type=type, **k))}\n\n".encode()); self.wfile.flush()
        ev("message_start", message=dict(id="msg_1", type="message", role="assistant", model=req["model"], content=[],
                                         stop_reason=None, stop_sequence=None, usage=USAGE))
        ev("content_block_start", index=0, content_block=dict(type="text", text=""))
        for i in range(0, len(s["text"]), 8):
            time.sleep(s["delay"])
            ev("content_block_delta", index=0, delta=dict(type="text_delta", text=s["text"][i:i + 8]))
        ev("content_block_stop", index=0)
        usage = USAGE | dict(output_tokens=100) | (dict(iterations=s["iterations"]) if s["iterations"] else {})
        ev("message_delta", delta=dict(stop_reason=s["stop"], stop_sequence=None), usage=usage)
        ev("message_stop")


def start(port=0):
    srv = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return f"http://127.0.0.1:{srv.server_port}"


if __name__ == "__main__":
    state.update(delay=0.05, text="## GST kya hai\n\nYe ek **tax** hai jo saamaan aur service par lagta hai.\n\n"
                 "1. CGST: kendra ka hissa\n2. SGST: rajya ka hissa\n   - Dono barabar hote hain\n\n"
                 "```python\ntotal = 1000 * 1.18\nprint(total)\n```\n\n<img src=x onerror=alert(1)> sirf text hai.")
    print(start(8099)); threading.Event().wait()
