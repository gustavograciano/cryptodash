"""Controlled matching-engine fixture, real HTTP adapter/API/database and OS-process restart.
Build tests/CryptoDash.PaperHarness first. No external Binance connection or real credentials.
Set SPOT_TEST_CONNECTION for an empty disposable PostgreSQL DB, otherwise temporary SQLite.
"""
import hashlib
import hmac
import http.server
import importlib.util
import json
import os
import pathlib
import socket
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.parse
from decimal import Decimal

ROOT = pathlib.Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("paper_acceptance", ROOT / "scripts/verify-paper.py")
paper = importlib.util.module_from_spec(spec); spec.loader.exec_module(paper)


class MatchingEngine:
    def __init__(self):
        self.orders, self.trades = {}, []
        self.balances = {"BTC": Decimal(0), "USDT": Decimal(10000), "BNB": Decimal(1)}
        self.posts, self.signed = 0, 0
        self.lose, self.hide, self.partial, self.reject = True, True, True, False
        engine = self

        class Handler(http.server.BaseHTTPRequestHandler):
            def log_message(self, *_): pass
            def do_GET(self): self.handle_api()
            def do_POST(self): self.handle_api()
            def do_DELETE(self): self.handle_api()
            def reply(self, value, code=200):
                body = json.dumps(value).encode(); self.send_response(code)
                self.send_header("Content-Type", "application/json"); self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)
            def handle_api(self):
                url = urllib.parse.urlsplit(self.path)
                payload = self.rfile.read(int(self.headers.get("Content-Length", "0"))).decode() if self.command == "POST" else url.query
                args = dict(urllib.parse.parse_qsl(payload))
                if url.path in ["/api/v3/account", "/api/v3/order", "/api/v3/openOrders", "/api/v3/myTrades"]:
                    assert self.headers["X-MBX-APIKEY"] == "fixture-testnet-key"
                    plain = payload.rsplit("&signature=", 1)[0]
                    assert hmac.compare_digest(args["signature"], hmac.new(b"fixture-testnet-secret", plain.encode(), hashlib.sha256).hexdigest())
                    assert abs(int(args["timestamp"]) - int(time.time() * 1000)) < 5000
                    engine.signed += 1
                if url.path == "/api/v3/time": return self.reply({"serverTime": int(time.time() * 1000)})
                if url.path == "/api/v3/ticker/price": return self.reply({"symbol": "BTCUSDT", "price": "50000"})
                if url.path == "/api/v3/exchangeInfo": return self.reply({"symbols": [{"symbol": "BTCUSDT", "status": "TRADING", "baseAsset": "BTC", "quoteAsset": "USDT", "orderTypes": ["LIMIT", "MARKET", "STOP_LOSS", "TAKE_PROFIT"], "filters": [
                    {"filterType": "PRICE_FILTER", "minPrice": "0.01", "maxPrice": "1000000", "tickSize": "0.01"},
                    {"filterType": "LOT_SIZE", "minQty": "0.00001", "maxQty": "100", "stepSize": "0.00001"},
                    {"filterType": "MARKET_LOT_SIZE", "minQty": "0", "maxQty": "100", "stepSize": "0"},
                    {"filterType": "MIN_NOTIONAL", "minNotional": "5"}]}]})
                if url.path == "/api/v3/account": return self.reply({"accountType": "SPOT", "canTrade": True, "balances": [{"asset": k, "free": str(v), "locked": "0"} for k, v in engine.balances.items()]})
                if url.path == "/api/v3/openOrders": return self.reply([o for o in engine.orders.values() if o["status"] in ["NEW", "PARTIALLY_FILLED"]])
                if url.path == "/api/v3/myTrades": return self.reply([t for t in engine.trades if t["orderId"] == int(args["orderId"]) and t["id"] >= int(args["fromId"])])
                if url.path == "/api/v3/order" and self.command == "POST":
                    engine.posts += 1
                    if engine.reject:
                        engine.reject = False; return self.reply({"code": -2010}, 400)
                    key = args["newClientOrderId"]
                    assert key not in engine.orders, "An accepted POST was sent twice"
                    o = {"symbol": "BTCUSDT", "clientOrderId": key, "orderId": len(engine.orders) + 1, "side": args["side"], "type": args["type"], "status": "NEW", "origQty": args["quantity"], "executedQty": "0", "updateTime": int(time.time() * 1000)}
                    engine.orders[key] = o
                    if engine.partial or args["type"] == "MARKET": engine.fill(o, Decimal(args["quantity"]) / (2 if engine.partial else 1))
                    if engine.lose:
                        engine.lose = False; return self.reply({"code": -1007}, 504)
                    return self.reply(o)
                if url.path == "/api/v3/order":
                    order = engine.orders.get(args["origClientOrderId"])
                    if engine.hide or order is None: return self.reply({"code": -2013}, 400)
                    if self.command == "DELETE": order["status"] = "CANCELED"
                    return self.reply(order)
                self.reply({"code": -1}, 404)

        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.port = self.server.server_port
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def fill(self, order, qty):
        quote, fee = qty * 50000, qty * 50000 * Decimal(".001")
        self.trades.append({"id": len(self.trades) + 1, "orderId": order["orderId"], "price": "50000", "qty": str(qty), "quoteQty": str(quote), "commission": str(fee), "commissionAsset": "USDT", "time": int(time.time() * 1000), "isBuyer": order["side"] == "BUY"})
        self.balances["BTC"] += qty if order["side"] == "BUY" else -qty
        self.balances["USDT"] += (-quote if order["side"] == "BUY" else quote) - fee
        order["executedQty"] = str(Decimal(order["executedQty"]) + qty)
        order["status"] = "FILLED" if order["executedQty"] == order["origQty"] or Decimal(order["executedQty"]) == Decimal(order["origQty"]) else "PARTIALLY_FILLED"


def main():
    dll = ROOT / "tests/CryptoDash.PaperHarness/bin/Debug/net8.0/CryptoDash.PaperHarness.dll"
    if not dll.is_file(): raise SystemExit("Build the acceptance host first")
    engine = MatchingEngine()
    try:
        with tempfile.TemporaryDirectory(prefix="cryptodash-testnet-") as folder:
            folder = pathlib.Path(folder); clock = folder / "clock.txt"; clock.write_text(str(int(time.time() * 1000)))
            with socket.socket() as sock: sock.bind(("127.0.0.1", 0)); port = sock.getsockname()[1]
            base = f"http://127.0.0.1:{port}"; endpoint = f"http://127.0.0.1:{engine.port}"
            env = {**os.environ, "ASPNETCORE_ENVIRONMENT": "Testing", "ASPNETCORE_URLS": base, "PAPER_TEST_CLOCK_FILE": str(clock), "Jobs__Enabled": "false", "OfficeAgents__Enabled": "false",
                   "Database__Provider": "Npgsql" if os.getenv("SPOT_TEST_CONNECTION") else "Sqlite", "ConnectionStrings__Default": os.getenv("SPOT_TEST_CONNECTION", f"Data Source={folder}/spot.db"),
                   "PaperTrading__Enabled": "false", "PaperTrading__RestBaseUrl": endpoint, "PaperTrading__StreamUrl": endpoint.replace("http:", "ws:") + "/ws/btcusdt@kline_1h",
                   "BinanceSpotTestnet__Enabled": "true", "BinanceSpotTestnet__ApiKey": "fixture-testnet-key", "BinanceSpotTestnet__ApiSecret": "fixture-testnet-secret", "SPOT_TEST_FIXTURE_URL": endpoint}
            process = None
            with open(folder / "api.log", "w", encoding="utf-8") as log:
                def start():
                    nonlocal process
                    process = subprocess.Popen(["dotnet", str(dll)], cwd=ROOT, env=env, stdout=log, stderr=log, creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
                    paper.wait(lambda: paper.request(base, "/health"), "testnet acceptance host")
                def kill():
                    nonlocal process
                    if process: process.kill(); process.wait(timeout=10); process = None
                def call(suffix="", body=None, token="paper-fixture"): return paper.request(base, "/api/v1/trading/testnet" + suffix, body, token)
                def order(key, side="BUY", kind="LIMIT", qty=".001", price=50000, trigger=0):
                    return call("/orders", {"idempotencyKey": key, "environment": "Live", "side": side, "type": kind, "quantity": float(qty), "price": price if kind == "LIMIT" else 0, "stopPrice": trigger})
                try:
                    start(); assert call()["state"] == "NotConnected"
                    assert call("/connect", {})["paused"]
                    call("/pause", {"paused": False})
                    uncertain = order("accepted-then-lost-001")
                    assert uncertain["paused"] and uncertain["orders"][0]["status"] == "Unknown"
                    assert engine.posts == 1 and not uncertain["realMoneyEnabled"]
                    kill(); engine.hide = False; engine.partial = False; start()
                    recovered = call("/reconcile", {}); first = recovered["orders"][0]
                    assert first["status"] == "CANCELED" and len(first["trades"]) == 1 and recovered["managedBtc"] == Decimal(".0005")
                    risk = json.loads(first["riskSnapshotJson"], parse_float=Decimal)
                    assert risk["rules"]["symbol"] == "BTCUSDT" and risk["approvedQuote"] == Decimal(50) and risk["MaxOrderQuote"] == Decimal(100)
                    order("accepted-then-lost-001"); assert engine.posts == 1
                    call("/pause", {"paused": True}); canceled = call(); assert canceled["orders"][0]["status"] == "CANCELED"
                    stop = order("stop-protection-001", "SELL", "STOP_LOSS", ".0005", trigger=49000)["orders"][0]
                    call("/pause", {"paused": True}); assert next(o for o in call()["orders"] if o["id"] == stop["id"])["status"] == "NEW"
                    call(f"/orders/{stop['id']}/cancel", {})
                    target = order("target-protection-001", "SELL", "TAKE_PROFIT", ".0005", trigger=52000)["orders"][0]
                    call(f"/orders/{target['id']}/cancel", {})
                    closed = order("reduce-position-001", "SELL", "MARKET", ".0005")
                    assert closed["managedBtc"] == 0 and closed["state"] == "Ready"
                    fills = [t for o in closed["orders"] for t in o["trades"]]
                    assert len(fills) == 2
                    assert next(b for b in closed["balances"] if b["asset"] == "USDT")["free"] == Decimal("9999.9500000")
                    kill(); start(); persisted = call(); assert persisted["paused"] and persisted["managedBtc"] == 0
                    call("/pause", {"paused": False}); engine.reject = True
                    rejected = order("exchange-reject-001"); assert rejected["orders"][0]["status"] == "REJECTED"
                    for token, code in [(None, 401), ("other-fixture", 404)]:
                        try: call(token=token); raise AssertionError("Expected auth rejection")
                        except urllib.error.HTTPError as exc: assert exc.code == code
                    engine.balances["USDT"] += Decimal(1)
                    assert call("/reconcile", {})["state"] == "Conflict"
                    report = {"source": "controlled-loopback-matching-engine", "provider": env["Database__Provider"], "signedRequests": engine.signed,
                              "acceptedResponseLostAndProcessRestart": "passed", "noDuplicatePost": "passed", "partialFillCancel": "passed",
                              "stopAndTargetAcceptedThenCanceled": "passed", "pausePreservesExit": "passed", "pauseSurvivesRestart": "passed",
                              "independentLedger": "passed", "exchangeRejection": "passed", "externalBalanceMismatch": "passed", "authIsolation": "passed", "realMoneyEnabled": False}
                    report["riskEvidenceSurvivesRestart"] = "passed"
                    print(json.dumps(report, indent=2))
                    if os.getenv("SPOT_VERIFICATION_OUTPUT"): pathlib.Path(os.environ["SPOT_VERIFICATION_OUTPUT"]).write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
                except Exception:
                    log.flush(); print((folder / "api.log").read_text(encoding="utf-8", errors="replace")[-6000:]); raise
                finally: kill()
    finally: engine.server.shutdown(); engine.server.server_close()


if __name__ == "__main__": main()
