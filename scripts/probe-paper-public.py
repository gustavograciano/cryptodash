"""Bounded integration probe against OFFICIAL PUBLIC data endpoints; never a soak-test claim.
Creates a temporary virtual account, reconnects the socket, kills/restarts the API, then cleans up.
No trading keys or paid providers. Requires a prior `dotnet build CryptoDash.sln`.
"""
import importlib.util
import json
import os
import pathlib
import secrets
import socket
import subprocess
import tempfile
import time
import sys

sys.stdout.reconfigure(errors="replace")

ROOT = pathlib.Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("quant_support", ROOT / "scripts/verify-quant.py")
support = importlib.util.module_from_spec(spec)
spec.loader.exec_module(support)


def main():
    with tempfile.TemporaryDirectory(prefix="criptodash-public-paper-") as folder:
        folder = pathlib.Path(folder)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0)); port = sock.getsockname()[1]
        base = f"http://127.0.0.1:{port}/api/v1"
        password = secrets.token_urlsafe(24)
        env = {**os.environ, "ASPNETCORE_ENVIRONMENT": "Development", "ASPNETCORE_URLS": base.removesuffix("/api/v1"),
               "Database__Provider": "Sqlite", "ConnectionStrings__Default": f"Data Source={folder}/public-paper.db",
               "Jobs__Enabled": "false", "OfficeAgents__Enabled": "false", "Jwt__Key": secrets.token_hex(32), "Seed__UserEmail": "probe@quant.local",
               "Seed__UserPassword": password, "Anthropic__ApiKey": "", "PaperTrading__Enabled": "true",
               "PaperTrading__RestBaseUrl": "https://data-api.binance.vision",
               "PaperTrading__StreamUrl": "wss://data-stream.binance.vision/ws/btcusdt@kline_1h",
               "PaperTrading__ConnectionLifetimeSeconds": "8", "PaperTrading__IdlePollSeconds": "1"}
        process = None
        with open(folder / "api.log", "w", encoding="utf-8") as log:
            def kill():
                nonlocal process
                if process:
                    process.kill(); process.wait(timeout=10); process = None

            def wait(check, message, seconds=60):
                deadline = time.monotonic() + seconds
                while time.monotonic() < deadline:
                    try:
                        value = check()
                        if value:
                            return value
                    except (OSError, ValueError):
                        pass
                    time.sleep(.25)
                raise TimeoutError(message)

            def start():
                nonlocal process
                dll = ROOT / "src/CryptoDash.Api/bin/Debug/net8.0/CryptoDash.Api.dll"
                process = subprocess.Popen(["dotnet", str(dll)], cwd=ROOT / "src/CryptoDash.Api", env=env, stdout=log, stderr=log,
                                           creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0)
                wait(lambda: support.request(base, "/health"), "API did not start", 25)
            try:
                start()
                token = support.request(base, "/auth/login", data={"email": env["Seed__UserEmail"], "password": password})["token"]
                created = support.request(base, "/trading/paper", token, {})
                wallet = created["summary"]["walletId"]
                path = f"/trading/wallets/{wallet}"
                get = lambda: support.request(base, path, token)
                wait(lambda: get()["paper"]["state"] == "Ready" and get()["paper"]["lastPrice"] > 0, "Official public stream did not become ready")
                wait(lambda: get()["paper"]["reconnections"] >= 1 and get()["paper"]["state"] == "Ready", "Public stream did not recover after bounded connection rotation")
                before = get(); kill(); start()
                wait(lambda: get()["paper"]["state"] == "Ready", "Public paper did not recover after process restart")
                after = get()
                assert after["reconciled"] and after["summary"]["environment"] == "Paper"
                assert after["paper"]["activatedAt"] == before["paper"]["activatedAt"]
                assert after["paper"]["lastEventTime"] >= before["paper"]["lastEventTime"]
                wallets = support.request(base, "/trading/wallets", token)
                assert len(wallets) == 2 and len({w["accountId"] for w in wallets}) == 1
                result = {"source": "official-public-Binance", "symbol": "BTCUSDT", "interval": "1h", "strategies": 2,
                          "lastEventTime": after["paper"]["lastEventTime"], "eventAgeSeconds": str(after["paper"]["eventAgeSeconds"]),
                          "reconnections": after["paper"]["reconnections"], "restWindow": after["dataset"]["count"],
                          "clockOffsetMilliseconds": str(after["paper"]["clockOffsetMilliseconds"]), "clockSynchronized": after["paper"]["clockSynchronized"],
                          "processRestart": "passed", "reconciled": True, "realMoneyEnabled": False,
                          "continuous24HourSoak": "not-executed; bounded connectivity/recovery probe"}
                print(json.dumps(result, indent=2))
                if os.getenv("PAPER_PUBLIC_OUTPUT"):
                    pathlib.Path(os.environ["PAPER_PUBLIC_OUTPUT"]).write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
            except Exception:
                log.flush(); print((folder / "api.log").read_text(encoding="utf-8", errors="replace")[-6000:]); raise
            finally:
                kill()


if __name__ == "__main__":
    main()
