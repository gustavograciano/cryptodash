"""Only hashed, pre-2025 development candles may enter the study."""
from __future__ import annotations
import json
from pathlib import Path
import numpy as np
import pandas as pd
from common import ROOT, digest, read_policy

PERIODS = {"1h": pd.Timedelta(hours=1), "1d": pd.Timedelta(days=1)}
CUTOFF = pd.Timestamp("2025-01-01", tz="UTC")

def validate(df, interval):
    if interval not in PERIODS or not len(df) or not isinstance(df.index, pd.DatetimeIndex) or df.index.tz is None:
        raise ValueError("Invalid candle series/UTC interval")
    if str(df.index.tz) != "UTC" or not df.index.is_monotonic_increasing or df.index.has_duplicates:
        raise ValueError("Unsorted, duplicate or non-UTC candles")
    if df.index[-1] + PERIODS[interval] > CUTOFF:
        raise ValueError("A candle reaches the sealed period")
    values = df[["o", "h", "l", "c", "v"]].to_numpy(dtype=float)
    if not np.isfinite(values).all() or (df[["o", "h", "l", "c"]] <= 0).any().any() or (df.v < 0).any():
        raise ValueError("Invalid prices/volume")
    if (df.h < df[["o", "c", "l"]].max(axis=1)).any() or (df.l > df[["o", "c", "h"]].min(axis=1)).any():
        raise ValueError("Incoherent OHLC")
    span = PERIODS[interval].value
    if (df.index.as_unit("ns").asi8 % span != 0).any():
        raise ValueError("Misaligned candle")
    gaps = df.index.to_series().diff().dropna()
    bad = gaps[gaps != PERIODS[interval]]
    expected = pd.Timestamp("2023-03-24 14:00", tz="UTC")
    if len(bad) and (interval != "1h" or len(bad) != 1 or bad.index[0] != expected or bad.iloc[0] != 2 * PERIODS[interval]):
        raise ValueError("Undeclared data gap")

class DataStore:
    def __init__(self):
        self.policy = read_policy()
        self.manifest = json.loads((ROOT / self.policy["data_manifest"]).read_text(encoding="utf-8"))
        self.cache = {}
        self.checked = []

    def load(self, symbol, interval):
        if symbol not in self.policy["all_symbols"] or interval not in PERIODS:
            raise ValueError("Pair/interval outside the development allowlist")
        key = (symbol, interval)
        if key in self.cache:
            return self.cache[key]
        folder = ROOT / self.policy["data_dir"]
        path = folder / f"{symbol}_{interval}.csv.gz"
        if not path.resolve().is_relative_to(ROOT.resolve()) or path.resolve().parent != folder.resolve() or any(p.is_symlink() for p in (path, folder, folder.parent, folder.parent.parent)):
            raise ValueError("Development data cannot be redirected")
        meta = self.manifest["dev"][f"data/dev/{path.name}"]
        if digest(path) != meta["sha256"]:
            raise ValueError("Development candle hash mismatch")
        df = pd.read_csv(path, parse_dates=["ts"]).set_index("ts")
        validate(df, interval)
        if len(df) != meta["rows"] or str(df.index[0]) != meta["first"] or str(df.index[-1]) != meta["last"]:
            raise ValueError("Manifest range mismatch")
        self.cache[key] = df
        self.checked.append({"symbol": symbol, "interval": interval, "sha256": meta["sha256"], "rows": len(df), "first": str(df.index[0]), "last": str(df.index[-1]), "zero_volume": int((df.v == 0).sum())})
        return df

    def validate_all(self):
        for symbol in self.policy["all_symbols"]:
            for interval in PERIODS:
                self.load(symbol, interval)
        return self.checked
