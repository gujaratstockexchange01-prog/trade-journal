"""User ko dikhne wala saara findings text. Sirf fixed templates: koi advice, symbol ya AI text nahi."""
BUCKETS = {"EQ": "Equity", "FUT": "Futures", "OPT_BUY": "Options (kharide hue)", "OPT_SELL": "Options (beche hue)"}
STATUS = {"open": "Open", "closed": "Closed", "unmatched": "Match nahi hua", "expired_unpriced": "Expired, value nahi pata"}
TITLES = {
    "size_up_after_loss": "Loss ke baad size",
    "fast_reentry_after_loss": "Loss ke baad agli entry",
    "busy_after_loss_day": "Loss wale din ke baad activity",
    "averaging_down": "Averaging down",
    "holding_losers": "Losers kitni der hold hue",
}
WHAT = {
    "size_up_after_loss": "trades aapki normal size se kaafi bade the",
    "fast_reentry_after_loss": "trades aapke normal gap se jaldi khule",
    "busy_after_loss_day": "din aapke normal se zyada trades wale the",
}


def card(f):
    d, v, m = f["detector"], f["verdict"], f["metrics"]
    pc = lambda x: f"{x * 100:.0f}%"
    title = TITLES[d] + (f": {BUCKETS[f['scope']]}" if d == "holding_losers" else "")
    if d in WHAT:
        unit = "din" if d == "busy_after_loss_day" else "trades"
        a, b = ("Loss wale din ke baad", "Win wale din ke baad") if unit == "din" else ("Loss ke baad", "Win ke baad")
        n = f"{m['n_loss']} aur {m['n_win']} {unit} par"
        if v == "not_enough_data":
            text = f"{a} ke {m['n_loss']} aur {b.lower()} ke {m['n_win']} {unit} mile. Dono 20 hone chahiye."
        elif v == "pattern":
            text = f"{a} {pc(m['rate_loss'])} {WHAT[d]}. {b} {pc(m['rate_win'])}. ({n})"
        else:
            text = f"Loss aur win ke baad saaf farak nahi dikha: {pc(m['rate_loss'])} aur {pc(m['rate_win'])}. ({n})"
    elif d == "averaging_down":
        text = (f"{m['n']} closed trades hain. Kam se kam 20 chahiye." if v == "not_enough_data" else
                f"{m['n']} me se {m['with_adds']} trades me aapne average cost se kharab price par aur quantity jodi.")
    else:
        text = (f"{m['n_loss']} loss aur {m['n_win']} win wale trades mile. Dono 20 hone chahiye."
                if v == "not_enough_data" else
                f"Loss wale trades ka median hold time, win wale trades ka {m['ratio']:.1f} guna tha. "
                f"({m['n_loss']} aur {m['n_win']} trades par)")
    return dict(detector=d, scope=f["scope"], title=title, text=text, verdict=v, trades=len(f["episode_keys"]))
