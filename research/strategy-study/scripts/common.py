"""Shared deterministic artifacts, protocol lock, and an offline research boundary."""
from __future__ import annotations
import gzip
import hashlib
import io
import json
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]

def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def clean(value):
    if hasattr(value, "item"):
        return clean(value.item())
    if isinstance(value, dict):
        return {str(k): clean(v) for k, v in value.items()}
    if isinstance(value, (list, tuple)):
        return [clean(v) for v in value]
    return value

def write_json(path, value):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(clean(value), ensure_ascii=False, sort_keys=True, indent=2, allow_nan=False) + "\n", encoding="utf-8", newline="\n")

def read_policy():
    return json.loads((ROOT / "policy.json").read_text(encoding="utf-8"))

def boundary():
    """No holdout paths or network, including indirect list/glob and urllib calls."""
    def audit(event, args):
        if event in ("open", "os.listdir", "os.scandir"):
            for arg in args[:1]:
                if isinstance(arg, (str, bytes, Path)) and "holdout" in str(arg).casefold():
                    raise PermissionError("The holdout is sealed for every development command")
        if event in ("socket.connect", "socket.getaddrinfo", "subprocess.Popen"):
            raise PermissionError("Development commands are offline and cannot launch external processes")
    sys.addaudithook(audit)

def source_files():
    return [ROOT / n for n in ("policy.json", "PROTOCOL-v2.md", "requirements.txt", "legacy/SHA256SUMS.txt")] + sorted((ROOT / "scripts").glob("*.py")) + sorted((ROOT / "tests").glob("*.py"))

def verify_legacy():
    root = ROOT / "legacy"
    checked = 0
    for line in (root / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines():
        expected, name = line.split(maxsplit=1)
        path = (root / name).resolve()
        if not path.is_relative_to(root.resolve()) or "holdout" in str(path).casefold() or path.is_symlink() or digest(path) != expected:
            raise ValueError("Legacy snapshot integrity failure")
        checked += 1
    if checked != 32:
        raise ValueError("Unexpected legacy snapshot")
    return checked

def frozen_hashes():
    return {p.relative_to(ROOT).as_posix(): digest(p) for p in source_files()}

def check_freeze():
    record = json.loads((ROOT / "freeze.json").read_text(encoding="utf-8"))
    if record["files"] != frozen_hashes():
        raise ValueError("Code/policy differs from freeze.json; register a revision BEFORE re-running development")
    return digest(ROOT / "freeze.json")

def output_dir(value=None):
    path = (ROOT / value).resolve() if value else ROOT / "results" / "dev-v2"
    if not path.is_relative_to(ROOT.resolve()) or "holdout" in str(path).casefold() or path.is_relative_to(ROOT / "legacy"):
        raise ValueError("Output must be inside the study, outside legacy and the sealed set")
    path.mkdir(parents=True, exist_ok=True)
    return path

class Journal:
    """Streaming, reproducible gzip; no timestamps or platform-dependent newlines."""
    def __init__(self, path):
        self.raw = open(path, "wb")
        self.gz = gzip.GzipFile(filename="", mode="wb", fileobj=self.raw, mtime=0)
        self.text = io.TextIOWrapper(self.gz, encoding="utf-8", newline="\n")

    def append(self, obj):
        self.text.write(json.dumps(clean(obj), sort_keys=True, separators=(",", ":"), allow_nan=False) + "\n")

    def close(self):
        self.text.close()
        self.raw.close()

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.close()
