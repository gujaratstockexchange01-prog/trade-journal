from concurrent.futures import ThreadPoolExecutor

import pytest

from . import fake_claude as fake


def total():
    from chat import db
    with db.tx() as c:
        return c.execute("SELECT coalesce(sum(cost_micros),0)::int AS n, count(*) FILTER (WHERE pending) AS p FROM usage").fetchone()


def test_answer_streams_saves_and_continues(user):
    u = user()
    r, out = u.ask("  Kaise ho?  ")
    assert "".join(m.get("text", "") for m in out) == fake.state["text"]
    cid = out[-1]["done"]
    assert u.get("/api/chats").json()["chats"] == [{"id": cid, "title": "Kaise ho?"}]
    u.ask("Aur batao", cid)
    assert [m["content"] for m in fake.seen[1]["messages"]] == ["Kaise ho?", fake.state["text"], "Aur batao"]
    assert len(u.get(f"/api/chats/{cid}").json()) == 4
    assert u.email not in str(fake.seen)


def test_users_are_isolated(user):
    a, b = user(), user()
    cid = a.ask("raaz")[1][-1]["done"]
    assert b.get(f"/api/chats/{cid}").status_code == 404
    assert b.delete(f"/api/chats/{cid}").status_code == 404
    assert b.ask("batao", cid)[0].status_code == 404
    assert b.get("/api/chats").json()["chats"] == []
    assert len(a.get(f"/api/chats/{cid}").json()) == 2


def test_cost(user):
    user().ask("hi")
    assert total() == {"n": 1000 * 4 + 100 * 20, "p": 0}


def test_cost_with_fallback_counts_every_model(user):
    it = dict(input_tokens=1000, output_tokens=100, cache_creation_input_tokens=0, cache_read_input_tokens=0)
    fake.state["iterations"] = [dict(it, type="message", model="claude-opus-5-6"),
                                dict(it, type="fallback_message", model="koi-aur-model")]
    user().ask("hi")
    assert total()["n"] == 6000 + 1000 * 5 + 100 * 25


def test_daily_limits(user, monkeypatch):
    from chat import main
    a, b = user(), user()
    monkeypatch.setattr(main, "USER_DAILY", 6000)
    assert a.ask("hi")[0].status_code == 200
    assert a.get("/api/chats").json()["used"] == 100
    assert a.ask("hi")[0].status_code == 429
    assert b.ask("hi")[0].status_code == 200
    monkeypatch.setattr(main, "USER_DAILY", 10**9)
    monkeypatch.setattr(main, "SITE_DAILY", 100_000)
    assert b.ask("hi")[0].status_code == 503
    assert len(fake.seen) == 2


def test_deleting_account_keeps_site_spend(user):
    u = user(); u.ask("hi")
    assert u.post("/me/delete", json=dict(password="galat")).status_code == 403
    assert u.post("/me/delete", json=dict(password="longpassword")).status_code == 200
    assert u.get("/api/chats").status_code == 401
    assert total()["n"] == 6000


def test_one_answer_at_a_time(user):
    u = user(); fake.state["delay"] = 0.2
    with ThreadPoolExecutor(4) as ex:
        codes = sorted(r.status_code for r, _ in ex.map(lambda _: u.ask("hi"), range(4)))
    assert codes == [200, 409, 409, 409]
    assert total()["p"] == 0


@pytest.mark.parametrize("change,cost", [(dict(status=400), 0), (dict(stop="refusal"), 6000), (dict(text=""), 6000)])
def test_failures_save_nothing_and_release(user, change, cost):
    u = user(); fake.state.update(change)
    assert "error" in u.ask("hi")[1][-1]
    assert u.get("/api/chats").json()["chats"] == []
    assert total() == {"n": cost, "p": 0}


def test_long_chat_and_bad_input(user):
    u = user()
    assert u.ask("   ")[0].status_code == 422
    assert u.ask("\0")[0].status_code == 422
    assert u.ask("क" * 20_000)[0].status_code == 200       # 60,000 bytes: theek had par
    cid = u.get("/api/chats").json()["chats"][0]["id"]
    assert u.ask("aur", cid)[0].status_code == 422


def test_auth_pages_and_csrf(user):
    u = user()
    assert u.get("/").status_code == 200 and u.email in u.get("/").text
    for p in ("/login", "/signup", "/privacy", "/healthz"):
        assert u.c.get(p).status_code == 200
    assert u.c.get("/", follow_redirects=False).status_code == 303
    assert u.c.post("/api/ask", json=dict(text="hi")).status_code == 401
    assert u.c.post("/api/ask", json=dict(text="hi"), headers={"X-Chat": "0"}).status_code == 403
    assert u.c.post("/signup", json=dict(email=u.email, password="longpassword", adult=True)).status_code == 409
    assert u.c.post("/login", json=dict(email=u.email, password="galat")).status_code == 401


def test_invite(user, monkeypatch):
    from chat import main
    u = user(); monkeypatch.setattr(main, "INVITE", "khul-ja")
    body = dict(email="naya@example.com", password="longpassword", adult=True)
    assert u.c.post("/signup", json=body).status_code == 403
    assert u.c.post("/signup", json=body | dict(invite="khul-ja")).status_code == 200
    u.c.cookies.clear()
