"""Local lifecycle of the single frozen forward paper experiment."""
import argparse
import calendar
from contextlib import contextmanager
from datetime import UTC, date, datetime, timedelta
import hashlib
import json
import os
from pathlib import Path
import sys
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from exchange_clock import ExchangeClock
from journal import Journal


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def configuration(path):
    config = json.loads(path.read_bytes())
    root = HERE.parent
    manifest = root / "FREEZE.json"
    if digest(manifest) != config["freeze_sha256"]:
        raise ValueError("Forward freeze digest mismatch")
    freeze = json.loads(manifest.read_bytes())
    for name, expected in freeze["files"].items():
        component = (root / name).resolve()
        if not component.is_relative_to(root) or digest(component) != expected:
            raise ValueError(f"Frozen file mismatch: {name}")
    if (config["armed"] is not True or config["real_money_enabled"] is not False
            or config["testnet_enabled"] is not False or config["global_daily_budget_usd"] != 10
            or config["d0"] != freeze["d0"] or not Path(config["journal_dir"]).is_absolute()):
        raise ValueError("Invalid registration or safety settings")
    return config


def registration(config):
    return {"freeze_sha256": config["freeze_sha256"], "d0": config["d0"],
            "initial_usdt": 250, "real_money_enabled": False, "testnet_enabled": False,
            "ai_cost_usd": 0, "global_daily_budget_usd": 10}


@contextmanager
def writer_lock(directory):
    # Only the local Windows installation writes the production journal.
    # Kernel releases this lock on process exit, including unexpected exits.
    import msvcrt
    with (Path(directory) / "writer.lock").open("a+b") as file:
        file.seek(0)
        msvcrt.locking(file.fileno(), msvcrt.LK_LOCK, 1)
        try:
            yield
        finally:
            file.seek(0)
            msvcrt.locking(file.fileno(), msvcrt.LK_UNLCK, 1)


def open_registered(config):
    if not (Path(config["journal_dir"]) / "journal.sqlite3").is_file():
        raise ValueError("Registered journal missing; automatic recreation is forbidden")
    journal = Journal(config["journal_dir"])
    events = journal.events()
    if not events or events[0]["kind"] != "registration" or events[0]["payload"] != registration(config):
        raise ValueError("Registered journal identity mismatch")
    return journal


def anniversary(start, months):
    year, month = divmod(start.year * 12 + start.month - 1 + months, 12)
    return date(year, month + 1, min(start.day, calendar.monthrange(year, month + 1)[1]))


def terminal(events):
    return next((e for e in reversed(events)
                 if e["kind"] in {"stop", "stopped", "invalidated", "final_report"}), None)


def summarize_stop(event):
    return {"status": event["payload"].get("status", "INVALIDADO"), "event_hash": event["hash"],
            "terminal_record": event["payload"]}


def read_clock():
    retry_until = time.monotonic() + 70
    while True:
        try:
            return ExchangeClock.sample()
        except (OSError, ValueError, KeyError):
            if time.monotonic() >= retry_until:
                raise
            time.sleep(.7)


def publish_reports(journal, start, as_of):
    from replay import audit
    events = journal.events()
    if ended := terminal(events):
        return summarize_stop(ended)
    # D0 + 1095 ends at the following midnight. An extra opening isn't a
    # new trading day and isn't required for the last mark.
    last = start + timedelta(days=1095)
    current = audit(events, start, as_of=as_of)
    if current["status"] == "INVALIDADO":
        e = journal.append("stop", min(as_of.date(), last).isoformat(),
                           {"status": "INVALIDADO", "audit": current})
        return summarize_stop(e)
    existing = {(e["kind"], e["day"]) for e in events}
    for months in range(3, 37, 3):
        boundary = anniversary(start, months) if months < 36 else last + timedelta(days=1)
        end = boundary - timedelta(days=1)
        kind = "checkpoint" if months < 36 else "final_report"
        if boundary > as_of.date() or (kind, end.isoformat()) in existing:
            continue
        report = audit(events, start, as_of=as_of, through=end)
        if report["status"] in {"PENDENTE", "AGUARDANDO_D0"}:
            continue
        if kind == "final_report" and report["status"] not in {"APROVADO", "REPROVADO"}:
            continue
        journal.append(kind, end.isoformat(), report)
    return current


def session(config, journal):
    from feed import Feed
    from worker import cycle
    start = date.fromisoformat(config["d0"])
    if ended := terminal(journal.events()):
        return summarize_stop(ended)
    clock = read_clock()
    now = clock.now()
    next_midnight = datetime.combine(now.date() + timedelta(days=1), datetime.min.time(), UTC)
    remaining = (next_midnight - now).total_seconds()
    if 0 < remaining <= 360:
        # Wake before the boundary by exchange time even on a PC with a slow wall clock.
        time.sleep(max(0.0, remaining - .2))
        clock = read_clock()
    while True:
        if ended := terminal(journal.events()):
            return summarize_stop(ended)
        now = clock.now()
        near_start = now.hour == 23 and now.minute == 59 and now.second >= 55
        in_window = now.hour == 0 and now.minute == 0
        if not near_start:
            if now.date() < start:
                return {"status": "AGUARDANDO_D0", "d0": start.isoformat()}
            with writer_lock(config["journal_dir"]):
                events = journal.events()
                if ended := terminal(events):
                    return summarize_stop(ended)
                day = now.date().isoformat()
                if any(e["kind"] == "daily_audit" and e["day"] == day for e in events):
                    return {"status": "EM_ANDAMENTO", "day": day}
                step = cycle(journal, start, Feed(clock=clock.now), clock)
                events = journal.events()
                has_balance = any(e["kind"] == "portfolio" and e["day"] == day for e in events)
                if not in_window or terminal(events) or has_balance:
                    result = publish_reports(journal, start, clock.now())
                    if (has_balance and step["status"] == "EM PAPER" and result["status"] == "EM_ANDAMENTO"
                            and not terminal(journal.events())):
                        journal.append("daily_audit", day, {"status": "EM_ANDAMENTO"})
                    return result
        time.sleep(1.0)
        clock = read_clock()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["arm", "tick", "status", "stop"])
    parser.add_argument("--config", required=True, type=Path)
    args = parser.parse_args()
    config = configuration(args.config)
    start = date.fromisoformat(config["d0"])
    if args.action == "arm":
        journal = Journal(config["journal_dir"])
        events = journal.events()
        if events:
            open_registered(config)
        elif ExchangeClock.sample().upper().date() >= start:
            raise ValueError("Too late to register this D0")
        journal.append("registration", config["d0"], registration(config))
        result = {"status": "ARMADO", "d0": config["d0"]}
    else:
        journal = open_registered(config)
        if args.action == "stop":
            with writer_lock(config["journal_dir"]):
                ended = terminal(journal.events())
                if not ended:
                    ended = journal.append("stop", datetime.now(UTC).date().isoformat(),
                                           {"status": "ENCERRADO SEM VEREDITO", "reason": "user"})
            result = summarize_stop(ended)
        elif args.action == "status":
            events = journal.events()
            ended = terminal(events)
            result = {"d0": config["d0"], "last_event": events[-1]["kind"],
                      "events": len(events), "journal_tip": events[-1]["hash"],
                      "status": "ARMADO" if len(events) == 1 else "EM_ANDAMENTO",
                      "decisions": sum(e["kind"] == "decision" for e in events),
                      "latest_checkpoint": next((e["payload"] for e in reversed(events)
                                                 if e["kind"] == "checkpoint"), None),
                      **registration(config)}
            if ended:
                result.update(summarize_stop(ended))
        else:
            result = session(config, journal)
            heartbeat = Path(config["journal_dir"]) / "last_tick.json"
            temp = heartbeat.with_suffix(f".{os.getpid()}.tmp")
            temp.write_text(json.dumps({"local_utc": datetime.now(UTC).isoformat(),
                                        "status": result.get("status"),
                                        "freeze_sha256": config["freeze_sha256"]}),
                            encoding="utf-8")
            os.replace(temp, heartbeat)
    print(json.dumps(result, ensure_ascii=True, allow_nan=False))


if __name__ == "__main__":
    main()
