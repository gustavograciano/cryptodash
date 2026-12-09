"""UTC bounds from the public Binance clock, without changing the PC clock."""
from datetime import UTC, datetime, timedelta
import json
import time
import urllib.request


TIME_URL = "https://data-api.binance.vision/api/v3/time"


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        raise ValueError("Unexpected redirect from the public exchange clock")


class ExchangeClock:
    def __init__(self, server_ms, sent, received, wall_received, monotonic=time.monotonic):
        self.server = datetime.fromtimestamp(server_ms / 1000, UTC)
        self.rtt = received - sent
        if not 0 <= self.rtt <= 5:
            raise ValueError("Exchange clock round trip exceeds five seconds")
        self.received = received
        self.monotonic = monotonic
        self.wall_received = wall_received

    @classmethod
    def sample(cls):
        request = urllib.request.Request(TIME_URL, headers={"Cache-Control": "no-cache", "Pragma": "no-cache"})
        client = urllib.request.build_opener(NoRedirect())
        sent = time.monotonic()
        with client.open(request, timeout=5) as response:
            data = response.read(1025)
            if len(data) > 1024 or int(response.headers.get("Age", "0")) > 0:
                raise ValueError("Unexpected or cached exchange clock response")
        received = time.monotonic()
        stamp = json.loads(data)["serverTime"]
        if type(stamp) is not int:
            raise ValueError("Invalid Binance UTC timestamp")
        return cls(stamp, sent, received, datetime.now(UTC))

    def bounds(self):
        elapsed = self.monotonic() - self.received
        if not 0 <= elapsed <= 90:
            raise ValueError("Exchange clock sample expired")
        # Server timestamp lies somewhere inside the round trip. Include time
        # quantization, plus 200 ppm of monotonic drift over the short lease.
        margin = .002 + elapsed * .0002
        lower = self.server + timedelta(seconds=elapsed - margin)
        upper = self.server + timedelta(seconds=elapsed + self.rtt + margin)
        return lower, upper

    def lower(self):
        return self.bounds()[0]

    def upper(self):
        return self.bounds()[1]

    def now(self):
        lower, upper = self.bounds()
        return lower + (upper - lower) / 2

    def evidence(self):
        return {
            "source": TIME_URL, "server_utc": self.server.isoformat(),
            "local_received_utc": self.wall_received.isoformat(),
            "round_trip_seconds": self.rtt,
        }
