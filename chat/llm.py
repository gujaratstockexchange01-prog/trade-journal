"""Claude API se baat: ek jawab stream karna aur uska kharcha ginna."""
import os

import anthropic

MODEL = os.environ.get("MODEL", "claude-opus-5-6")
EFFORT = os.environ.get("EFFORT", "medium")
MAX_TOKENS = 8000          # ek jawab ki had. Yahi ek message ka sabse bada kharcha bhi tay karta hai.

# USD per 10 lakh tokens = micro-USD per token: (input, output). Model badlein to price yahan check karein.
PRICES = {"claude-opus-5-6": (4, 20), "claude-sonnet-5-6": (2, 10), "claude-haiku-5-5": (0.1, 0.5)}
UNKNOWN = (5, 25)          # fallback model: thoda zyada ginna kam ginne se behtar hai
if MODEL not in PRICES:
    raise RuntimeError(f"MODEL={MODEL} ka price chat/llm.py ke PRICES me nahi hai. Uske bina limit galat ginegi.")

# Default model kabhi-kabhi safety check par sahi sawaal bhi rok deta hai. Tab API khud doosra model try karti hai.
FALLBACK = {} if "haiku" in MODEL else dict(betas=["server-side-fallback-2026-07-01"], fallbacks="default")

SYSTEM = """You are the assistant inside {app}, a general-purpose chat app used mostly by people in India.

Reply in the language and script the user writes in. Hindi typed in Roman letters gets a reply in Roman letters.

Answer the question first, then add only the detail that helps. Say so when you are unsure. You have no internet \
access and no live data such as prices, news or scores, so tell the user when a question needs them.

For health, legal, tax and investment questions, give general information and say when a qualified professional is \
needed. Don't recommend buying or selling specific securities.

The app displays headings, lists, bold, inline code and code blocks. It does not display tables, images or LaTeX."""

client: anthropic.AsyncAnthropic | None = None


def open_client():
    global client
    client = anthropic.AsyncAnthropic(timeout=180.0)


def stream(app_name, history, user_id):
    return client.beta.messages.stream(
        model=MODEL, max_tokens=MAX_TOKENS, output_config={"effort": EFFORT},
        cache_control={"type": "ephemeral"},          # lambi chat me purana hissa sasta padta hai
        system=SYSTEM.format(app=app_name), messages=history,
        metadata={"user_id": str(user_id)},           # random UUID, email nahi
        **FALLBACK)


def _cost(u, model):
    i, o = PRICES.get(model, UNKNOWN)
    return (i * (u.input_tokens + 1.25 * (u.cache_creation_input_tokens or 0) + 0.1 * (u.cache_read_input_tokens or 0))
            + o * u.output_tokens)


def cost(msg):
    """micro-USD. Fallback chala ho to har model ka apna hissa iterations me hota hai."""
    parts = [(x, getattr(x, "model", None) or MODEL) for x in msg.usage.iterations or []]
    return round(sum(_cost(u, m) for u, m in parts or [(msg.usage, msg.model)]))


def worst_cost(history):
    """Bhejne se pehle ka andaza: har byte ko ek token maan lo, aur jawab poora lamba."""
    i, o = PRICES[MODEL]
    size = len(SYSTEM) + sum(len(m["content"].encode()) for m in history)
    return round(i * 1.25 * size + o * MAX_TOKENS)
