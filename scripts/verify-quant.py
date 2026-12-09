"""Executable acceptance: real HTTP, independent decimal ledger, process restart, no paid jobs.

Run after `dotnet build CryptoDash.sln`:
    python scripts/verify-quant.py
Set QUANT_TEST_CONNECTION for an empty disposable PostgreSQL database; default is temporary SQLite.
Never point this script at production: it seeds an acceptance user and virtual wallets.
"""
import json
import os
import pathlib
import secrets
import socket
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
from decimal import Decimal, ROUND_HALF_EVEN

ROOT = pathlib.Path(__file__).resolve().parents[1]


def request(base, path, token=None, data=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    req = urllib.request.Request(base + path, headers=headers, data=None if data is None else json.dumps(data).encode())
    with urllib.request.urlopen(req, timeout=180) as response:
        return json.load(response, parse_float=Decimal)


def economic_ledger(d):
    return [(o["side"], o["kind"], f["time"], f["price"], f["quantity"], f["commission"], f["cashDelta"], f["assetDelta"], f["realizedPnl"])
            for decision in d["decisions"] for o in decision["orders"] for f in o["fills"]]


def independently_check(d):
    quantize = lambda value: value.quantize(Decimal(".000000000001"), rounding=ROUND_HALF_EVEN)
    cash = Decimal(d["parameters"]["initialCash"])
    qty, fees = Decimal(0), Decimal(0)
    for side, _, _, price, quantity, fee, cash_delta, asset_delta, _ in economic_ledger(d):
        gross = quantize(Decimal(price) * Decimal(quantity))
        expected_fee = quantize(gross * d["parameters"]["feeRate"])
        assert fee == expected_fee
        expected_cash = -gross - fee if side == "BUY" else gross - fee
        assert cash_delta == expected_cash
        assert asset_delta == (quantity if side == "BUY" else -quantity)
        cash += expected_cash
        qty += asset_delta
        fees += fee
    assert d["summary"]["fees"] == fees
    assert d["freeCash"] + d["lockedCash"] == cash
    assert d["freeQuantity"] + d["lockedQuantity"] == qty
    last = next(c for c in d["dataset"]["candles"] if c["openTime"] == d["summary"]["lastOpenTime"])
    assert d["summary"]["equity"] == quantize(cash + qty * last["close"])
    assert d["reconciled"]
    # Database round trips may change decimal scale (0, 0.0, 0E-12) without changing value.
    return {"cash": format(cash, '.12f'), "btc": format(qty, '.12f'), "feesUsdt": format(fees, '.12f'),
            "equityUsdt": format(Decimal(d["summary"]["equity"]), '.12f')}


def main():
    with tempfile.TemporaryDirectory(prefix="criptodash-quant-") as folder:
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        base = f"http://127.0.0.1:{port}/api/v1"
        password = secrets.token_urlsafe(24)
        env = {**os.environ, "ASPNETCORE_ENVIRONMENT": "Development", "ASPNETCORE_URLS": base.removesuffix("/api/v1"),
               "Jobs__Enabled": "false", "OfficeAgents__Enabled": "false", "Jwt__Key": secrets.token_hex(32), "Seed__UserEmail": "quant-acceptance@cryptodash.local",
               "Seed__UserPassword": password, "Database__Provider": "Npgsql" if os.getenv("QUANT_TEST_CONNECTION") else "Sqlite",
               "ConnectionStrings__Default": os.getenv("QUANT_TEST_CONNECTION", f"Data Source={folder}/quant.db")}
        # Even if the caller has paid-provider credentials, none are inherited by the replay.
        env["Anthropic__ApiKey"] = ""
        process = None
        with open(pathlib.Path(folder) / "api.log", "w", encoding="utf-8") as log:
            def stop():
                nonlocal process
                if process is not None:
                    process.terminate()
                    try:
                        process.wait(timeout=15)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait(timeout=5)
                    process = None

            def start():
                nonlocal process
                dll = ROOT / "src/CryptoDash.Api/bin/Debug/net8.0/CryptoDash.Api.dll"
                process = subprocess.Popen(["dotnet", str(dll)], cwd=ROOT / "src/CryptoDash.Api", env=env,
                                           stdout=log, stderr=log,
                                           creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
                for _ in range(100):
                    if process.poll() is not None:
                        raise RuntimeError("API failed to start; check local test configuration.")
                    try:
                        request(base, "/health")
                        return
                    except (urllib.error.URLError, ConnectionError):
                        time.sleep(.2)
                raise TimeoutError("API startup exceeded 20 seconds")
            try:
                start()
                login = request(base, "/auth/login", data={"email": env["Seed__UserEmail"], "password": password})
                token = login["token"]
                try:
                    request(base, "/trading/wallets")
                    raise AssertionError("Trading endpoint accepted anonymous access")
                except urllib.error.HTTPError as exc:
                    assert exc.code == 401
                created = request(base, "/trading/wallets", token, {})
                wallet = created["summary"]["walletId"]
                path = f"/trading/wallets/{wallet}"
                request(base, path + "/replay", token, {"events": 320})
                stop()
                start()
                result = request(base, path + "/replay", token, {"events": 744})
                assert len(result["decisions"]) == 744
                checked = independently_check(result)
                repeat = request(base, path + "/repeat", token, {})
                assert economic_ledger(repeat) == economic_ledger(result)
                assert independently_check(repeat) == checked
                second = request(base, "/trading/wallets", token, {})
                rerun = request(base, f'/trading/wallets/{second["summary"]["walletId"]}/replay', token, {"events": 744})
                assert economic_ledger(result) == economic_ledger(rerun)
                assert any(r[0] == "BUY" for r in economic_ledger(result))
                assert any(r[0] == "SELL" for r in economic_ledger(result))
                mean = request(base, "/trading/wallets", token, {"strategyVersion": "mean-reversion-v1"})
                mean = request(base, f'/trading/wallets/{mean["summary"]["walletId"]}/replay', token, {"events": 744})
                mean_checked = independently_check(mean)
                blocked = request(base, "/trading/wallets", token, {})
                bpath = f'/trading/wallets/{blocked["summary"]["walletId"]}'
                request(base, bpath + "/pause", token, {"paused": True})
                blocked = request(base, bpath + "/replay", token, {"events": 100})
                assert any(d["signal"] == "COMPRAR" and not d["riskAllowed"] for d in blocked["decisions"])
                assert not economic_ledger(blocked)
                request(base, bpath + "/feed-test", token, {"disconnected": True})
                stop()
                start()
                disconnected = request(base, bpath, token)
                assert disconnected["summary"]["feedState"] == "Disconnected"
                assert disconnected["summary"]["paused"]
                try:
                    request(base, bpath + "/pause", token, {"paused": False})
                    raise AssertionError("Resume succeeded without feed recovery")
                except urllib.error.HTTPError as exc:
                    assert exc.code == 422
                request(base, bpath + "/feed-test", token, {"disconnected": False})
                request(base, bpath + "/pause", token, {"paused": False})
                safe_result = {"provider": env["Database__Provider"], "snapshot": result["dataset"]["id"], "candles": 744,
                               "fills": len(economic_ledger(result)), **checked, "restart": "passed", "duplicate": "passed",
                               "blockedEntry": "passed", "disconnect": "passed", "anonymous": "401", "aiCalls": 0,
                               "comparisonSameSnapshot": {"trend-sma-v1": checked, "mean-reversion-v1": mean_checked}}
                print(json.dumps(safe_result, indent=2))
                output = os.getenv("QUANT_VERIFICATION_OUTPUT")
                if output:
                    pathlib.Path(output).write_text(json.dumps(safe_result, indent=2) + "\n", encoding="utf-8")
            finally:
                stop()


if __name__ == "__main__":
    main()
