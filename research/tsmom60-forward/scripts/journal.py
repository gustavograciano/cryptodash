"""Durable append-only event journal for one BTCUSDT paper experiment."""

from contextlib import closing
from datetime import date, datetime, timezone
import hashlib
import json
from pathlib import Path
import sqlite3


GENESIS = "0" * 64
SCHEMA = {
    "events": """CREATE TABLE events (
        seq INTEGER PRIMARY KEY,
        kind TEXT NOT NULL,
        day TEXT NOT NULL,
        payload TEXT NOT NULL,
        recorded_at_utc TEXT NOT NULL,
        previous_hash TEXT NOT NULL,
        hash TEXT NOT NULL,
        UNIQUE(kind, day)
    ) STRICT""",
    "events_no_update": """CREATE TRIGGER events_no_update BEFORE UPDATE ON events
        BEGIN SELECT RAISE(ABORT, 'paper journal is append-only'); END""",
    "events_no_delete": """CREATE TRIGGER events_no_delete BEFORE DELETE ON events
        BEGIN SELECT RAISE(ABORT, 'paper journal is append-only'); END""",
    # OR REPLACE can otherwise delete a conflicting row without firing a DELETE
    # trigger on connections that leave recursive_triggers disabled.
    "events_append_at_tip": """CREATE TRIGGER events_append_at_tip BEFORE INSERT ON events
        WHEN NEW.seq != COALESCE((SELECT MAX(seq) FROM events), 0) + 1
          OR NEW.previous_hash != COALESCE((SELECT hash FROM events ORDER BY seq DESC LIMIT 1),
                '0000000000000000000000000000000000000000000000000000000000000000')
          OR EXISTS(SELECT 1 FROM events WHERE kind = NEW.kind AND day = NEW.day)
        BEGIN SELECT RAISE(ABORT, 'invalid paper journal append'); END""",
}


def _canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False, allow_nan=False)


def _digest(event):
    return hashlib.sha256(_canonical(event).encode("utf-8")).hexdigest()


class Journal:
    def __init__(self, directory):
        directory = Path(directory)
        directory.mkdir(parents=True, exist_ok=True)
        self.path = directory / "journal.sqlite3"
        with closing(self._connect()) as db, db:
            db.execute("BEGIN IMMEDIATE")
            version = db.execute("PRAGMA user_version").fetchone()[0]
            if version == 0:
                if db.execute("SELECT 1 FROM sqlite_master LIMIT 1").fetchone():
                    raise ValueError("Unrecognized paper journal database")
                for statement in SCHEMA.values():
                    db.execute(statement)
                db.execute("PRAGMA user_version = 1")
            self._verify_schema(db)

    def _connect(self):
        db = sqlite3.connect(self.path, timeout=15, isolation_level=None)
        db.row_factory = sqlite3.Row
        # EXTRA includes FULL commit synchronization and additionally synchronizes
        # rollback journal unlinking on filesystems that support directory sync.
        db.execute("PRAGMA synchronous = EXTRA")
        return db

    @staticmethod
    def _verify_schema(db):
        definitions = dict(db.execute(
            "SELECT name,sql FROM sqlite_master WHERE tbl_name='events' AND sql IS NOT NULL"
        ))
        if db.execute("PRAGMA user_version").fetchone()[0] != 1 or definitions != SCHEMA:
            raise ValueError("Unexpected paper journal schema or missing append-only protection")

    @staticmethod
    def _verified_events(db):
        previous = GENESIS
        events = []
        for seq, row in enumerate(db.execute("SELECT * FROM events ORDER BY seq"), start=1):
            event = dict(row)
            stored_hash = event.pop("hash")
            stored_payload = event["payload"]
            event["payload"] = json.loads(stored_payload)
            if (event["seq"] != seq or event["previous_hash"] != previous
                    or not isinstance(event["payload"], dict)
                    or _canonical(event["payload"]) != stored_payload or _digest(event) != stored_hash):
                raise ValueError(f"Invalid paper journal hash chain at event {seq}")
            event["hash"] = stored_hash
            events.append(event)
            previous = stored_hash
        return events

    def events(self):
        """Verify the schema and every link against a single database snapshot."""
        with closing(self._connect()) as db, db:
            db.execute("BEGIN")
            self._verify_schema(db)
            return self._verified_events(db)

    def append(self, kind, day, payload):
        """Commit one event or return the identical event committed previously.

        recorded_at_utc is UTC from the local OS, after acquiring the write lock.
        This method returns only after SQLite has committed. For an externally
        timed deadline use a receipt observed after this method returns.
        """
        if not isinstance(kind, str) or not kind.strip():
            raise ValueError("Event kind must be a nonempty string")
        if not isinstance(day, str) or date.fromisoformat(day).isoformat() != day:
            raise ValueError("Journal day must be YYYY-MM-DD")
        if not isinstance(payload, dict):
            raise ValueError("Event payload must be a JSON object")
        serialized = _canonical(payload)
        normalized = json.loads(serialized)
        if normalized != payload:
            raise ValueError("Payload must contain JSON values and string keys")
        with closing(self._connect()) as db, db:
            db.execute("BEGIN IMMEDIATE")
            self._verify_schema(db)
            events = self._verified_events(db)
            for event in events:
                if (event["kind"], event["day"]) == (kind, day):
                    if _canonical(event["payload"]) != serialized:
                        raise ValueError(f"Conflicting immutable event {kind} on {day}")
                    return event
            event = {
                "seq": len(events) + 1,
                "kind": kind,
                "day": day,
                "payload": normalized,
                "recorded_at_utc": datetime.now(timezone.utc).isoformat(timespec="microseconds"),
                "previous_hash": events[-1]["hash"] if events else GENESIS,
            }
            event["hash"] = _digest(event)
            db.execute(
                "INSERT INTO events (seq,kind,day,payload,recorded_at_utc,previous_hash,hash) "
                "VALUES (:seq,:kind,:day,:payload,:recorded_at_utc,:previous_hash,:hash)",
                {**event, "payload": serialized},
            )
            return event
