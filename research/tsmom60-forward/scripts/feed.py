"""Read-only BTCUSDT UTC daily market observations from Binance Spot."""
import hashlib
import json
from datetime import UTC, datetime, time, timedelta
from decimal import Decimal
from http.client import HTTPException
import re
from urllib.error import URLError
from urllib.parse import urlencode
from urllib.request import HTTPRedirectHandler, Request, build_opener


ORIGIN = 'https://data-api.binance.vision'
DAY = timedelta(days=1)
SYMBOL = 'BTCUSDT'


class Unavailable(RuntimeError):
    """Missing, malformed or mistimed source response. Never substitute a market price."""


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def midnight(day):
    return datetime.combine(day, time.min, UTC)


def start_ms(day):
    return int(midnight(day).timestamp()) * 1000


def source_number(value):
    if (not isinstance(value, str) or len(value) > 48
            or re.fullmatch(r'-?[0-9]+(?:\.[0-9]+)?', value) is None):
        raise Unavailable('Invalid numerical field')
    try:
        number = Decimal(value)
    except ArithmeticError as exc:
        raise Unavailable('Malformed decimal') from exc
    if not number.is_finite():
        raise Unavailable('Nonfinite decimal')
    return number


def candles_hash(fields):
    encoded = json.dumps(fields, sort_keys=True, separators=(',', ':')).encode('utf-8')
    return hashlib.sha256(encoded).hexdigest()


def candle_payload(day, row, collected_at):
    if len(row) != 12 or row[0] != start_ms(day) or row[6] != start_ms(day + DAY) - 1:
        raise Unavailable('Unexpected UTC candle identity')
    if collected_at < midnight(day + DAY):
        raise Unavailable('Candle has not closed')
    fields = dict(zip(('o', 'h', 'l', 'c', 'v'), row[1:6]))
    for value in fields.values():
        source_number(value)
    fields.update(day=day.isoformat(), close_time_ms=row[6])
    return {**fields, 'sha256': candles_hash(fields), 'collected_at': collected_at.isoformat()}


def valid_bar(candle):
    o, h, l, c, v = (Decimal(candle[k]) for k in ('o', 'h', 'l', 'c', 'v'))
    return v > 0 and 0 < l <= min(o, c) and h >= max(o, c)


class Feed:
    def __init__(self, clock=lambda: datetime.now(UTC)):
        self.clock = clock
        self.client = build_opener(NoRedirect())

    def _get(self, endpoint, **params):
        url = ORIGIN + '/api/v3/' + endpoint
        if params:
            url += '?' + urlencode(params)
        request = Request(url, headers={'Accept': 'application/json', 'User-Agent': 'CriptoDash-forward-paper/1'})
        try:
            with self.client.open(request, timeout=4) as response:
                raw = response.read(131073)
            if len(raw) > 131072:
                raise Unavailable('Oversized market response')
            return json.loads(raw)
        except (OSError, URLError, ValueError, HTTPException) as exc:
            raise Unavailable('Binance market data unavailable') from exc

    def closed(self, first, last):
        """Bound the response to fully closed days; never fetch the execution-day open here."""
        if not 0 <= (last - first).days < 61:
            raise ValueError('A request may contain 1..61 closed candles')
        if self.clock() < midnight(last + DAY):
            raise Unavailable('Requested candle has not closed')
        rows = self._get('klines', symbol=SYMBOL, interval='1d', startTime=start_ms(first),
                         endTime=start_ms(last + DAY)-1, limit=(last-first).days+1)
        if not isinstance(rows, list) or len(rows) != (last-first).days+1:
            raise Unavailable('Incomplete closed candle range')
        observed = self.clock()
        result = {}
        for index, row in enumerate(rows):
            if not isinstance(row, list):
                raise Unavailable('Invalid kline schema')
            day = first + index*DAY
            result[day] = candle_payload(day, row, observed)
        return result

    def opening(self, day):
        if self.clock() < midnight(day):
            raise Unavailable('Opening is in the future')
        rows = self._get('klines', symbol=SYMBOL, interval='1d', startTime=start_ms(day),
                         endTime=start_ms(day+DAY)-1, limit=1)
        if not isinstance(rows, list) or len(rows) != 1 or not isinstance(rows[0], list):
            raise Unavailable('Missing official opening')
        row = rows[0]
        if len(row) != 12 or row[0] != start_ms(day) or row[6] != start_ms(day+DAY)-1:
            raise Unavailable('Wrong execution candle')
        if source_number(row[1]) <= 0:
            raise Unavailable('Invalid opening')
        return {'price': row[1], 'collected_at': self.clock().isoformat()}

    def book(self):
        row = self._get('ticker/bookTicker', symbol=SYMBOL)
        if not isinstance(row, dict) or row.get('symbol') != SYMBOL:
            raise Unavailable('Unexpected book')
        bid, ask = (source_number(row.get(k)) for k in ('bidPrice', 'askPrice'))
        if not 0 < bid <= ask:
            raise Unavailable('Crossed or invalid book')
        return {'bid': row['bidPrice'], 'ask': row['askPrice'], 'observed_at': self.clock().isoformat()}
