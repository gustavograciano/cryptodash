from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from datetime import datetime, timedelta
import hashlib
import json
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
from journal import GENESIS, Journal


class JournalTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.journal = Journal(self.temp.name)
        self.day = "2030-01-01"

    def test_chain_canonical_hash_utc_restart_and_idempotency(self):
        first = self.journal.append("signal", self.day, {"b": 2, "a": "ação"})
        second = self.journal.append("opening", self.day, {"o": "100.01"})
        reopened = Journal(self.temp.name)
        self.assertEqual(first, reopened.append("signal", self.day, {"a": "ação", "b": 2}))
        self.assertEqual([first, second], reopened.events())
        self.assertEqual(timedelta(0), datetime.fromisoformat(first["recorded_at_utc"]).utcoffset())
        self.assertEqual(GENESIS, first["previous_hash"])
        self.assertEqual(first["hash"], second["previous_hash"])
        body = {k: v for k, v in second.items() if k != "hash"}
        bytes_to_hash = json.dumps(body, sort_keys=True, separators=(",", ":"),
                                   ensure_ascii=False).encode("utf-8")
        self.assertEqual(hashlib.sha256(bytes_to_hash).hexdigest(), second["hash"])
        with self.assertRaises(ValueError):
            reopened.append("signal", self.day, {"a": "changed"})
        self.assertEqual([first, second], reopened.events())

    def test_direct_writes_cannot_update_delete_or_replace(self):
        initial = self.journal.append("signal", self.day, {"target": 0})
        with closing(sqlite3.connect(self.journal.path, isolation_level=None)) as db:
            for sql in [
                "UPDATE events SET kind='changed'",
                "DELETE FROM events",
                "INSERT OR REPLACE INTO events SELECT * FROM events",
                "INSERT OR REPLACE INTO events SELECT 2,kind,day,payload,recorded_at_utc,hash,hash FROM events",
            ]:
                with self.subTest(sql=sql), self.assertRaises(sqlite3.IntegrityError):
                    db.execute(sql)
        self.assertEqual([initial], self.journal.events())

    def test_rejects_payload_tampering_and_missing_guard(self):
        self.journal.append("signal", self.day, {"target": 0})
        with closing(sqlite3.connect(self.journal.path, isolation_level=None)) as db:
            guard = db.execute("SELECT sql FROM sqlite_master WHERE name='events_no_update'").fetchone()[0]
            db.execute("DROP TRIGGER events_no_update")
            with self.assertRaisesRegex(ValueError, "schema"):
                self.journal.events()
            db.execute("UPDATE events SET payload=?", ('{"target":1}',))
            db.execute(guard)
        with self.assertRaisesRegex(ValueError, "hash chain"):
            self.journal.events()
        with self.assertRaisesRegex(ValueError, "hash chain"):
            self.journal.append("opening", self.day, {"o": "120"})

    def test_denied_commit_rolls_back_and_retry_commits_once(self):
        first = self.journal.append("signal", self.day, {"target": 1})
        connect = self.journal._connect

        def reject_commit():
            db = connect()

            def authorizer(op, action, _arg, _name, _trigger):
                if op == sqlite3.SQLITE_TRANSACTION and action == "COMMIT":
                    return sqlite3.SQLITE_DENY
                return sqlite3.SQLITE_OK

            db.set_authorizer(authorizer)
            return db

        with patch.object(self.journal, "_connect", side_effect=reject_commit):
            with self.assertRaises(sqlite3.DatabaseError):
                self.journal.append("opening", self.day, {"o": "120"})
        reopened = Journal(self.temp.name)
        self.assertEqual([first], reopened.events())
        self.assertEqual(2, reopened.append("opening", self.day, {"o": "120"})["seq"])

    def test_concurrent_workers_converge_on_one_record(self):
        def append_one(_):
            return Journal(self.temp.name).append("signal", self.day, {"target": 1})

        with ThreadPoolExecutor(max_workers=4) as pool:
            results = list(pool.map(append_one, range(8)))
        self.assertEqual([results[0]] * 8, results)
        self.assertEqual([results[0]], self.journal.events())

    def test_invalid_day_and_json_do_not_reserve_a_slot(self):
        for day, payload in [(self.day, {"o": float("nan")}), (self.day, {1: "value"}),
                             ("20300101", {}), ("2030-02-30", {}), (self.day, [])]:
            with self.subTest(day=day, payload=payload), self.assertRaises(ValueError):
                self.journal.append("signal", day, payload)
        self.assertEqual([], self.journal.events())


if __name__ == "__main__":
    unittest.main()
