"""Frozen empirical grouped DSR diagnostics with an all-search max statistic guard."""
from pathlib import Path
import sys
CAL_ROOT = Path(__file__).resolve().parents[1]
WEEKLY = CAL_ROOT.parent / "btc-weekly-momentum"
sys.path.insert(0, str(WEEKLY / "scripts"))
import json
import math
import numpy as np
import pandas as pd
from scipy.special import ndtr, ndtri
from scipy.stats import beta
from experiment import validate_lock as validate_parent, STUDY
from common import boundary, digest, write_json
from runners import read_returns


def policy():
    return json.loads((CAL_ROOT / "policy.json").read_text(encoding="utf-8"))


def records():
    r = json.loads((WEEKLY / "results/dev/registry.json").read_text(encoding="utf-8"))
    return r["historical_records_unchanged"] + r["new_records"]


def groups_for(items):
    result = {}
    for row in items:
        key, symbol, config = row["trial_id"], row["symbol"], row["configuration"]
        if key in result or symbol not in ("BTCUSDT", "ETHUSDT", "DOGEUSDT"):
            raise ValueError("Duplicate/outside-universe record")
        if row["kind"] == "guide-fixed":
            family = "guide_breakout_1h"
        elif row["kind"] == "daily-fixed":
            family = config["variant"].split(":")[0]
        elif row["kind"] == "adaptive-walkforward":
            family = config["family"]
        elif config.get("lookback_days") in (45, 60, 75) and symbol == "BTCUSDT":
            family = "tsmom"
        else:
            raise ValueError("Unrecognized trial design")
        if family not in ("guide_breakout_1h", "trend_sma", "tsmom", "donchian", "meanrev", "regime"):
            raise ValueError("Unrecognized family")
        result[key] = f"{symbol}/{family}"
    return dict(sorted(result.items()))


def frozen_files():
    files = [CAL_ROOT / n for n in ("policy.json", "PROTOCOL.md", "groups.json", "requirements.txt")]
    files += sorted((CAL_ROOT / "scripts").glob("*.py")) + sorted((CAL_ROOT / "tests").glob("*.py"))
    files += [WEEKLY / "freeze.json", WEEKLY / "results/dev/registry.json", WEEKLY / "results/dev/returns.jsonl.gz", WEEKLY / "results/dev/report.json"]
    return {p.relative_to(CAL_ROOT.parent).as_posix(): digest(p) for p in files}


def validate_lock():
    p = policy()
    if p["holdout_allowed"] or p["real_money_enabled"] or p["testnet_enabled"] or p["office_agents_daily_budget_usd"] != 10 or p["research_ai_calls"] != 0:
        raise ValueError("Calibration must remain offline, sealed and paper-only with unchanged budget")
    if validate_parent() != p["parent_freeze_sha256"]:
        raise ValueError("Parent freezes changed")
    lock = json.loads((CAL_ROOT / "freeze.json").read_text(encoding="utf-8"))
    if lock["files"] != frozen_files():
        raise ValueError("Publish a calibration amendment BEFORE tests or re-execution")
    groups = groups_for(records())
    if groups != json.loads((CAL_ROOT / "groups.json").read_text(encoding="utf-8")) or len(groups) != 158 or len(set(groups.values())) != 18:
        raise ValueError("Frozen search/groups changed")
    return digest(CAL_ROOT / "freeze.json")


def output_dir(value):
    p = (CAL_ROOT / value).resolve()
    if not p.is_relative_to(CAL_ROOT) or p == CAL_ROOT or "holdout" in str(p).lower() or p.parts[len(CAL_ROOT.parts)] not in ("results", ".cache"):
        raise ValueError("Output must stay in calibration results/cache")
    p.mkdir(parents=True, exist_ok=True)
    return p


def load_matrix(p, groups):
    all_returns = {}
    for path in (STUDY / "results/dev-v2/guide-returns.jsonl.gz", STUDY / "results/dev-v2/families-returns.jsonl.gz", WEEKLY / "results/dev/returns.jsonl.gz"):
        loaded = read_returns(path)
        for key, r in loaded.items():
            if key in groups:
                if key in all_returns:
                    raise ValueError("Duplicate return series")
                if not r.index.is_monotonic_increasing or r.index.has_duplicates or r.index[-1] >= pd.Timestamp("2025-01-01", tz="UTC"):
                    raise ValueError("Invalid development dates")
                all_returns[key] = r
    if set(all_returns) != set(groups):
        raise ValueError("Missing/omitted historical trial")
    dates = pd.date_range(p["common_start"], pd.Timestamp(p["common_end_exclusive"]) - pd.Timedelta(days=1), freq="D")
    if len(dates) != p["expected_days"] or dates[-1] >= pd.Timestamp("2025-01-01", tz="UTC"):
        raise ValueError("Invalid frozen common window")
    ids = list(groups)
    matrix = np.column_stack([all_returns[key].loc[dates].to_numpy() for key in ids])
    if not np.isfinite(matrix).all() or (matrix <= -1).any() or (matrix.std(axis=0, ddof=1) <= 1e-12).any():
        raise ValueError("Degenerate/invalid observed returns")
    return ids, dates, matrix


def analytic_statistics(x):
    frame = pd.DataFrame(x)
    sr = frame.mean().to_numpy() / frame.std(ddof=1).to_numpy()
    skew, kurt = frame.skew().to_numpy(), frame.kurt().to_numpy() + 3
    factor = 1 - skew * sr + (kurt - 1) * sr ** 2 / 4
    if not np.isfinite(factor).all() or (factor <= 0).any():
        raise ValueError("Invalid analytic Sharpe error")
    return sr, np.sqrt(factor / (len(x) - 1))


def bootstrap_sharpes(x, count, block, seed, batch=20):
    """Same circular blocks across all columns; rolling sufficient statistics bound RAM."""
    x = np.asarray(x, dtype=float)
    n, m = x.shape
    if min(count, block, batch) < 1 or block > n or not np.isfinite(x).all():
        raise ValueError("Invalid block bootstrap")
    extended = np.concatenate([x, x[:block - 1]], axis=0)
    pref = np.vstack([np.zeros(m), np.cumsum(extended, axis=0)])
    pref2 = np.vstack([np.zeros(m), np.cumsum(extended ** 2, axis=0)])
    full, rem = divmod(n, block)
    length = full + bool(rem)
    sums = pref[block:block + n] - pref[:n]
    squares = pref2[block:block + n] - pref2[:n]
    tail_sums = pref[rem:rem + n] - pref[:n] if rem else None
    tail_squares = pref2[rem:rem + n] - pref2[:n] if rem else None
    rng = np.random.default_rng(seed)
    result = np.empty((count, m))
    degenerate = 0
    for start in range(0, count, batch):
        size = min(batch, count - start)
        indices = rng.integers(0, n, size=(size, length))
        s, q = sums[indices[:, :full]].sum(axis=1), squares[indices[:, :full]].sum(axis=1)
        if rem:
            s += tail_sums[indices[:, -1]]
            q += tail_squares[indices[:, -1]]
        variance = (q - s ** 2 / n) / (n - 1)
        if (variance < -1e-12).any():
            raise ValueError("Numerical bootstrap variance failure")
        sd = np.sqrt(np.maximum(variance, 0))
        valid = sd > 1e-12
        degenerate += int((~valid).sum())
        result[start:start + size] = np.divide(s / n, sd, out=np.zeros_like(s), where=valid)
    return result, degenerate


def binomial_upper(k, n, confidence):
    if not 0 <= k <= n or n <= 0 or not 0 < confidence < 1:
        raise ValueError("Invalid binomial bound")
    return 1. if k == n else float(beta.ppf(confidence, k + 1, n - k))


def fit_selection(z_null, labels, confidence):
    z_null = np.asarray(z_null)
    if z_null.ndim != 2 or z_null.shape[1] != len(labels) or len(z_null) < 2 or not np.isfinite(z_null).all():
        raise ValueError("Invalid joint null")
    groups = sorted(set(labels))
    references = {}
    for group in groups:
        maximum = z_null[:, np.array(labels) == group].max(axis=1)
        mean, se = float(maximum.mean()), float(maximum.std(ddof=1) / math.sqrt(len(maximum)))
        references[group] = {"expected_maximum": mean, "MC_standard_error": se,
                             "reference_upper": max(0., mean + float(ndtri(confidence)) * se)}
    global_max = np.sort(z_null.max(axis=1))
    b = len(global_max)
    counts = np.arange(b)
    upper = np.ones(b + 1)
    upper[:b] = np.maximum(beta.ppf(confidence, counts + 1, b - counts), (counts + 1) / (b + 1))
    return {"references": references, "global_max_sorted": global_max, "p_upper_by_count": upper, "calibration_paths": b}


def evaluate(z, labels, model, threshold=.95):
    z = np.asarray(z)
    if z.shape[-1] != len(labels) or not np.isfinite(z).all():
        raise ValueError("Invalid observed/validation statistics")
    references = np.array([model["references"][g]["reference_upper"] for g in labels])
    dsr = ndtr(z - references)
    counts = len(model["global_max_sorted"]) - np.searchsorted(model["global_max_sorted"], z, side="left")
    confidence = 1 - model["p_upper_by_count"][counts]
    return dsr, confidence, (dsr >= threshold) & (confidence >= threshold)


def validate_null(z_validation, labels, model, p):
    _, _, passed = evaluate(z_validation, labels, model, p["dsr_threshold"])
    any_false = passed.any(axis=1)
    count, n = int(any_false.sum()), len(any_false)
    upper = binomial_upper(count, n, p["validation_confidence"])
    return {"paths": n, "any_false_positives": count, "empirical_FWER": count / n,
            "FWER_upper_95": upper, "passes_FWER_limit": upper <= p["global_error_limit"]}


def synthetic_null(name, count, labels, seed):
    rng = np.random.default_rng(seed)
    unique = sorted(set(labels))
    group_idx = np.array([unique.index(g) for g in labels])
    if name == "independent_normal":
        return rng.normal(size=(count, len(labels)))
    if name not in ("grouped_normal", "near_duplicate_normal", "grouped_t5", "signed_group_normal"):
        raise ValueError("Unregistered synthetic null")
    within, across = (.99 if name == "near_duplicate_normal" else .8), .25
    common = rng.normal(size=(count, 1))
    grouped = rng.normal(size=(count, len(unique)))[:, group_idx]
    x = np.sqrt(across) * common + np.sqrt(within - across) * grouped + np.sqrt(1 - within) * rng.normal(size=(count, len(labels)))
    if name == "grouped_t5":
        x *= np.sqrt(3 / rng.chisquare(5, size=(count, 1)))
    if name == "signed_group_normal":
        x *= np.where(np.arange(len(labels)) % 2, -1., 1.)
    return x
