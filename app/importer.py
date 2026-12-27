"""Zerodha tradebook CSV parser. Columns naam se pehchane jaate hain, position se nahi.

ASLI FILE SE CONFIRM KARNA BAAKI: Zerodha ka official header document nahi mila.
"""
import csv
import io
from dataclasses import dataclass, field
from datetime import date, datetime
from decimal import Decimal, InvalidOperation
from zoneinfo import ZoneInfo

IST = ZoneInfo("Asia/Kolkata")
MAX_BYTES = 10 * 1024 * 1024
MAX_ROWS = 200_000

ALIASES = {
    "symbol": ("symbol", "tradingsymbol"), "trade_date": ("trade_date",),
    "exchange": ("exchange",), "segment": ("segment",), "side": ("trade_type",),
    "quantity": ("quantity",), "price": ("price",), "trade_id": ("trade_id",),
    "order_id": ("order_id",), "executed_at": ("order_execution_time",),
    "isin": ("isin",), "auction": ("auction",), "expiry_date": ("expiry_date",),
}
OPTIONAL = {"isin", "auction", "expiry_date"}
SEGMENTS = {"EQ": "EQ", "FO": "FO", "F&O": "FO", "NFO": "FO", "BFO": "FO",
            "CD": "CDS", "CDS": "CDS", "COM": "COM", "CO": "COM", "MCX": "COM"}
DATES = ("%Y-%m-%d", "%d-%m-%Y", "%d/%m/%Y")
TIMES = ("%H:%M:%S", "%H:%M")
COLUMNS = ("symbol", "isin", "exchange", "segment", "expiry_date", "side", "quantity",
           "price", "trade_date", "executed_at", "trade_id", "order_id", "is_auction")


class ImportError_(ValueError):
    """Poori file reject. Message user ko dikhta hai."""


@dataclass
class Parsed:
    rows: list = field(default_factory=list)          # COLUMNS ke order me tuples
    rejects: list = field(default_factory=list)       # (line number, reason)
    total: int = 0


def _date(s: str) -> date:
    for f in DATES:
        try:
            return datetime.strptime(s, f).date()
        except ValueError:
            pass
    raise ValueError("date samajh nahi aayi")


def _datetime(s: str) -> datetime:
    try:
        d = datetime.fromisoformat(s)
        if len(s) > 10:
            return d.replace(tzinfo=IST) if d.tzinfo is None else d.astimezone(IST)
    except ValueError:
        pass
    for df in DATES:
        for tf in TIMES:
            try:
                return datetime.strptime(s, f"{df} {tf}").replace(tzinfo=IST)
            except ValueError:
                pass
    raise ValueError("order_execution_time me date aur time dono chahiye")


def _num(s: str, name: str) -> Decimal:
    try:
        d = Decimal(s.replace(",", ""))
    except InvalidOperation:
        raise ValueError(f"{name} number nahi hai") from None
    if not d.is_finite() or abs(d) >= Decimal(10) ** 14:
        raise ValueError(f"{name} number nahi hai")
    return d


def _id(s: str, name: str) -> str:
    if not s:
        raise ValueError(f"{name} khaali hai")
    if "E+" in s.upper():
        raise ValueError(f"{name} Excel ne badal diya hai. Console se seedha download ki hui file dalein")
    return s


def parse(data: bytes) -> Parsed:
    if len(data) > MAX_BYTES:
        raise ImportError_("File 10 MB se badi hai. Chhoti date range chunein.")
    try:
        text = data.decode("utf-8-sig")
    except UnicodeDecodeError:
        raise ImportError_("Ye UTF-8 CSV nahi hai. Console se CSV format chunein, XLSX nahi.") from None
    if "\0" in text:
        raise ImportError_("Ye CSV file nahi lagti.")
    reader = csv.reader(io.StringIO(text, newline=""))
    out = Parsed()
    try:
        header = [h.strip().lower() for h in next(reader, [])]
        idx = {f: next((header.index(n) for n in names if n in header), None)
               for f, names in ALIASES.items()}
        missing = [ALIASES[f][0] for f, i in idx.items() if i is None and f not in OPTIONAL]
        if missing:
            raise ImportError_("Ye columns nahi mile: " + ", ".join(missing))
        for raw in reader:
            if not any(c.strip() for c in raw):
                continue
            out.total += 1
            if out.total > MAX_ROWS:
                raise ImportError_("200,000 se zyada rows hain. Chhoti date range chunein.")
            get = lambda f: raw[idx[f]].strip() if idx[f] is not None and idx[f] < len(raw) else ""
            try:
                out.rows.append(_row(get))
            except ValueError as e:
                out.rejects.append((reader.line_num, str(e)))
    except csv.Error:
        raise ImportError_("CSV ka format toota hua hai.") from None
    if not out.total:
        raise ImportError_("File me koi trade nahi hai.")
    return out


def _row(get):
    segment = SEGMENTS.get(get("segment").upper())
    if not segment:
        raise ValueError("ye segment supported nahi hai")
    side = get("side").lower()
    if side not in ("buy", "sell"):
        raise ValueError("trade_type buy ya sell hona chahiye")
    symbol, exchange = get("symbol").upper(), get("exchange").upper()
    if not symbol or not exchange:
        raise ValueError("symbol ya exchange khaali hai")
    qty, price = _num(get("quantity"), "quantity"), _num(get("price"), "price")
    if qty <= 0 or price < 0:
        raise ValueError("quantity ya price galat hai")
    day, at = _date(get("trade_date")), _datetime(get("executed_at"))
    if at.date() != day:
        raise ValueError("trade_date aur order_execution_time alag din ke hain")
    expiry = _date(get("expiry_date")) if get("expiry_date") else None
    return (symbol, get("isin") or None, exchange, segment, expiry, side, qty, price, day, at,
            _id(get("trade_id"), "trade_id"), _id(get("order_id"), "order_id"),
            get("auction").lower() in ("true", "1", "yes", "y"))
