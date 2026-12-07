"""Real REST/WebSocket transport + real OS-process restart, using controlled loopback data.
Run `dotnet build CryptoDash.sln` first. No third-party Python packages or exchange keys.
Set PAPER_TEST_CONNECTION to an empty disposable PostgreSQL DB; default is temporary SQLite.
This test host is compiled under tests/, never into the production API.
"""
import base64
import hashlib
import http.server
import json
import os
import pathlib
import socket
import struct
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from decimal import Decimal, ROUND_HALF_EVEN

ROOT = pathlib.Path(__file__).resolve().parents[1]
HOUR = 3_600_000
START = 1767270600000  # 2026-01-01 12:30 UTC, deliberately synthetic engineering data.


def bar(open_time, close, opening=None, low=None):
    opening = close if opening is None else opening
    return [open_time, str(opening), str(max(opening, close) + 1), str(min(opening, close) - 1 if low is None else low),
            str(close), "100", open_time + HOUR - 1, "10000", 10, "50", "5000", "0"]


def event(row, stamp, closed=False):
    return {"e": "kline", "E": stamp, "s": "BTCUSDT", "k": {"t": row[0], "T": row[6], "s": "BTCUSDT", "i": "1h",
            "x": closed, "o": row[1], "h": row[2], "l": row[3], "c": row[4], "v": row[5]}}


class Connection:
    def __init__(self, sock):
        self.socket, self.lock = sock, threading.Lock()

    def frame(self, opcode, payload, final=True):
        head = bytes([(128 if final else 0) | opcode])
        head += bytes([len(payload)]) if len(payload) < 126 else b"\x7e" + struct.pack("!H", len(payload))
        with self.lock:
            self.socket.sendall(head + payload)

    def send(self, value, fragmented=False):
        payload = json.dumps(value, separators=(",", ":")).encode()
        if fragmented:
            self.frame(9, b"paper-ping")
            self.frame(1, payload[:40], False)
            self.frame(0, payload[40:])
        else:
            self.frame(1, payload)


class MarketFixture:
    def __init__(self):
        self.hour = START // HOUR * HOUR
        self.rows = [bar(self.hour - (5 - i) * HOUR, 95 + i) for i in range(5)]
        self.last = event(bar(self.hour, 100), START)
        self.connections, self.paths = [], []
        self.accepting, self.pongs, self.connects = True, 0, 0
        self.lock = threading.Lock()
        fixture = self

        class Handler(http.server.BaseHTTPRequestHandler):
            protocol_version = "HTTP/1.1"

            def handle(self):
                try:
                    super().handle()
                except ConnectionError:
                    pass  # Expected when the acceptance deliberately kills its HTTP client process.

            def log_message(self, *_):
                pass

            def do_GET(self):
                parsed = urllib.parse.urlparse(self.path)
                fixture.paths.append(parsed.path)
                assert self.headers.get("Authorization") is None  # Public client never sends credentials.
                if parsed.path == "/api/v3/klines":
                    query = urllib.parse.parse_qs(parsed.query)
                    start, end = int(query["startTime"][0]), int(query["endTime"][0])
                    result = [r for r in fixture.rows if start <= r[0] <= end][:int(query["limit"][0])]
                    payload = json.dumps(result).encode()
                    self.send_response(200); self.send_header("Content-Type", "application/json"); self.send_header("Content-Length", str(len(payload))); self.end_headers(); self.wfile.write(payload)
                    return
                if parsed.path != "/ws/btcusdt@kline_1h" or not fixture.accepting:
                    self.send_response(503); self.send_header("Content-Length", "0"); self.end_headers(); return
                key = self.headers["Sec-WebSocket-Key"]
                accept = base64.b64encode(hashlib.sha1((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").encode()).digest()).decode()
                self.send_response(101); self.send_header("Upgrade", "websocket"); self.send_header("Connection", "Upgrade"); self.send_header("Sec-WebSocket-Accept", accept); self.end_headers()
                conn = Connection(self.connection)
                with fixture.lock:
                    fixture.connections.append(conn); fixture.connects += 1
                try:
                    conn.send(fixture.last)
                    self.connection.settimeout(.2)
                    while True:
                        try:
                            first = self.connection.recv(2)
                        except socket.timeout:
                            continue
                        if not first or len(first) != 2:
                            break
                        opcode, length = first[0] & 15, first[1] & 127
                        if length == 126:
                            length = struct.unpack("!H", self.rfile.read(2))[0]
                        mask = self.rfile.read(4) if first[1] & 128 else None
                        payload = self.rfile.read(length)
                        if mask:
                            payload = bytes(x ^ mask[i % 4] for i, x in enumerate(payload))
                        if opcode == 10:
                            fixture.pongs += 1
                        if opcode == 8:
                            break
                except (OSError, ValueError):
                    pass
                finally:
                    with fixture.lock:
                        if conn in fixture.connections:
                            fixture.connections.remove(conn)
                    self.close_connection = True

        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.server.daemon_threads = True
        self.port = self.server.server_address[1]
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def publish(self, value, fragmented=False):
        self.last = value
        with self.lock:
            connections = list(self.connections)
        for conn in connections:
            try:
                conn.send(value, fragmented)
            except OSError:
                pass

    def disconnect(self):
        self.accepting = False
        with self.lock:
            connections = list(self.connections)
        for conn in connections:
            try:
                conn.frame(8, b"\x03\xe8"); conn.socket.shutdown(socket.SHUT_RDWR)
            except OSError:
                pass


def request(base, path, data=None, token="paper-fixture"):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    req = urllib.request.Request(base + path, data=None if data is None else json.dumps(data).encode(), headers=headers)
    with urllib.request.urlopen(req, timeout=20) as response:
        return json.load(response, parse_float=Decimal)


def wait(check, description, seconds=30):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        try:
            value = check()
            if value:
                return value
        except (urllib.error.URLError, OSError):
            pass
        time.sleep(.1)
    raise AssertionError("Timed out: " + description)


def ledger(detail):
    return sorted([(o["side"], f["time"], Decimal(f["price"]), Decimal(f["quantity"]), Decimal(f["commission"]),
                    Decimal(f["cashDelta"]), Decimal(f["assetDelta"]), Decimal(f["realizedPnl"]))
                   for d in detail["decisions"] for o in d["orders"] for f in o["fills"]], key=lambda row: row[1])


def independent(detail):
    cash, quantity, fees = Decimal(detail["parameters"]["initialCash"]), Decimal(0), Decimal(0)
    for side, _, price, qty, fee, dcash, dqty, _ in ledger(detail):
        gross = (price * qty).quantize(Decimal(".000000000001"), rounding=ROUND_HALF_EVEN)
        assert fee == (gross * detail["parameters"]["feeRate"]).quantize(Decimal(".000000000001"), rounding=ROUND_HALF_EVEN)
        assert dcash == (-gross - fee if side == "BUY" else gross - fee)
        assert dqty == (qty if side == "BUY" else -qty)
        cash += dcash; quantity += dqty; fees += fee
    assert detail["freeCash"] + detail["lockedCash"] == cash
    assert detail["freeQuantity"] + detail["lockedQuantity"] == quantity
    assert detail["summary"]["fees"] == fees and detail["reconciled"]
    assert detail["summary"]["equity"] == (cash + quantity * detail["paper"]["lastPrice"]).quantize(Decimal(".000000000001"))


def main():
    dll = ROOT / "tests/CryptoDash.PaperHarness/bin/Debug/net8.0/CryptoDash.PaperHarness.dll"
    if not dll.is_file():
        raise SystemExit("Build the acceptance host first: dotnet build tests/CryptoDash.PaperHarness/CryptoDash.PaperHarness.csproj")
    market = MarketFixture()
    try:
        with tempfile.TemporaryDirectory(prefix="criptodash-paper-") as folder:
            folder = pathlib.Path(folder)
            clock_file = folder / "clock.txt"

            def set_clock(stamp):
                temporary = folder / "clock.next"
                temporary.write_text(str(stamp), encoding="utf-8"); temporary.replace(clock_file)

            set_clock(START)
            with socket.socket() as sock:
                sock.bind(("127.0.0.1", 0)); port = sock.getsockname()[1]
            base = f"http://127.0.0.1:{port}"
            env = {**os.environ, "ASPNETCORE_ENVIRONMENT": "Testing", "ASPNETCORE_URLS": base, "PAPER_TEST_CLOCK_FILE": str(clock_file),
                   "Database__Provider": "Npgsql" if os.getenv("PAPER_TEST_CONNECTION") else "Sqlite",
                   "ConnectionStrings__Default": os.getenv("PAPER_TEST_CONNECTION", f"Data Source={folder}/paper.db"), "Jobs__Enabled": "false", "OfficeAgents__Enabled": "false",
                   "PaperTrading__Enabled": "true", "PaperTrading__RestBaseUrl": f"http://127.0.0.1:{market.port}",
                   "PaperTrading__StreamUrl": f"ws://127.0.0.1:{market.port}/ws/btcusdt@kline_1h",
                   "PaperTrading__IdlePollSeconds": "1", "PaperTrading__ReceiveTimeoutSeconds": "3", "PaperTrading__RetryMaxSeconds": "2"}
            process = None
            with open(folder / "host.log", "w", encoding="utf-8") as log:
                def start():
                    nonlocal process
                    process = subprocess.Popen(["dotnet", str(dll)], cwd=ROOT, env=env, stdout=log, stderr=log,
                                               creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
                    wait(lambda: request(base, "/health"), "acceptance host")

                def kill():
                    nonlocal process
                    if process:
                        process.kill(); process.wait(timeout=10); process = None

                try:
                    start()
                    created = request(base, "/api/v1/trading/paper", {"environment": "Live", "parameters": {"fastPeriod": 2, "slowPeriod": 3}})
                    assert created["summary"]["environment"] == "Paper"
                    path = "/api/v1/trading/wallets/" + created["summary"]["walletId"]
                    wallets = request(base, "/api/v1/trading/wallets")
                    assert len(wallets) == 2 and len({w["accountId"] for w in wallets}) == 1
                    trend = next(w for w in wallets if w["strategyVersion"] == "trend-sma-v1")
                    path = "/api/v1/trading/wallets/" + trend["walletId"]
                    get = lambda: request(base, path)
                    wait(lambda: get()["paper"]["state"] == "Ready", "initial window recovery")
                    closed_time = market.hour + HOUR + 1
                    row = bar(market.hour, 106, opening=100, low=99); market.rows.append(row)
                    set_clock(closed_time); market.publish(event(row, closed_time, True))
                    wait(lambda: get()["lockedCash"] > 0, "authorized pending virtual entry")
                    assert not ledger(get())
                    stamp = closed_time + 2000
                    tick = event(bar(market.hour + HOUR, 106.2, opening=150, low=80), stamp)
                    set_clock(stamp); market.publish(tick, fragmented=True)
                    wait(lambda: len(ledger(get())) == 1, "later observed-price fill")
                    filled = get(); independent(filled)
                    fill = next(f for d in filled["decisions"] for o in d["orders"] for f in o["fills"])
                    assert fill["referencePrice"] == Decimal("106.2") and fill["time"] == stamp
                    proof = request(base, path + "/observations/" + fill["observationId"])
                    assert json.loads(proof["rawPayload"])["E"] == stamp
                    market.publish(tick)
                    wait(lambda: get()["paper"]["duplicateEvents"] >= 1, "duplicate suppression")
                    before = ledger(get())
                    kill(); set_clock(stamp + 2000); start()
                    wait(lambda: get()["paper"]["state"] == "Ready", "process restart with open position")
                    assert ledger(get()) == before; independent(get())
                    market.disconnect()
                    wait(lambda: get()["paper"]["state"] == "Disconnected", "forced socket disconnect")
                    market.rows += [bar(market.hour + HOUR, 130, opening=150, low=80), bar(market.hour + 2 * HOUR, 80)]
                    resumed = market.hour + 3 * HOUR + 300_000
                    set_clock(resumed); market.last = event(bar(market.hour + 3 * HOUR, 80), resumed); market.accepting = True
                    wait(lambda: len(ledger(get())) == 2, "REST catchup and first fresh stop price")
                    after = get(); independent(after)
                    assert ledger(after)[-1][2] < 80 and after["freeQuantity"] == 0
                    assert ledger(after)[-1][1] == resumed  # No retroactive fill during the missing candles.
                    assert after["paper"]["reconnections"] >= 1
                    request(base, path + "/pause", {"paused": True})
                    final_ledger = ledger(get()); kill(); set_clock(resumed + 2000); start()
                    wait(lambda: get()["paper"]["state"] == "Ready", "second process restart")
                    final = get(); assert final["summary"]["paused"] and ledger(final) == final_ledger
                    independent(final)
                    for token, suffix, body, code in [(None, "", None, 401), ("other-fixture", "", None, 404),
                                                       ("paper-fixture", "/replay", {"events": 1}, 422),
                                                       ("paper-fixture", "/feed-test", {"disconnected": False}, 422)]:
                        try:
                            request(base, path + suffix, body, token); raise AssertionError("Expected rejection")
                        except urllib.error.HTTPError as exc:
                            assert exc.code == code
                    wait(lambda: market.pongs > 0, "automatic websocket pong")
                    assert set(market.paths) <= {"/api/v3/klines", "/ws/btcusdt@kline_1h"}
                    result = {"source": "controlled-loopback-fixture", "provider": env["Database__Provider"], "strategies": 2,
                              "fills": 2, "observedBuyReference": str(fill["referencePrice"]), "restCatchup": "passed",
                              "socketReconnect": "passed", "processRestartWithPosition": "passed", "pauseSurvivesRestart": "passed",
                              "duplicates": "passed", "fragmentedWebSocket": "passed", "pong": "passed", "independentLedger": "passed", "realMoneyEnabled": False}
                    print(json.dumps(result, indent=2))
                    if os.getenv("PAPER_VERIFICATION_OUTPUT"):
                        pathlib.Path(os.environ["PAPER_VERIFICATION_OUTPUT"]).write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
                except Exception:
                    log.flush(); print((folder / "host.log").read_text(encoding="utf-8", errors="replace")[-8000:]); raise
                finally:
                    kill()
    finally:
        market.disconnect(); market.server.shutdown(); market.server.server_close()


if __name__ == "__main__":
    main()
