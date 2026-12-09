"""Conservative tail and degeneracy revision; immutable v1 and strategy decisions."""
from pathlib import Path
import sys
ROOT = Path(__file__).resolve().parents[1]
PARENT = ROOT.parent / "dsr-calibration"
sys.path.insert(0, str(PARENT / "scripts"))
import json
import math
from functools import lru_cache
import numpy as np
from scipy.special import ndtr, ndtri
from scipy.stats import beta
from calibration import (validate_lock as validate_parent, policy as parent_policy, groups_for, records,
                         load_matrix, analytic_statistics, synthetic_null, binomial_upper, boundary, digest, write_json)


def policy():
    return json.loads((ROOT / "policy.json").read_text(encoding="utf-8"))


def hashes():
    files = [ROOT / n for n in ("policy.json", "PROTOCOL.md", "requirements.txt")]
    files += sorted((ROOT / "scripts").glob("*.py")) + sorted((ROOT / "tests").glob("*.py"))
    files += [PARENT / "freeze.json", PARENT / "results/dev/trial-scores.json", PARENT / "results/dev/report.json"]
    return {p.relative_to(ROOT.parent).as_posix(): digest(p) for p in files}


def validate_lock():
    p = policy()
    if p["holdout_allowed"] or p["real_money_enabled"] or p["testnet_enabled"] or p["office_agents_daily_budget_usd"] != 10 or p["research_ai_calls"] != 0:
        raise ValueError("Revision must remain sealed, offline, paper-only and within unchanged budget")
    if validate_parent() != p["parent_freeze_sha256"]:
        raise ValueError("Parent calibration changed")
    lock = json.loads((ROOT / "freeze.json").read_text(encoding="utf-8"))
    if lock["files"] != hashes():
        raise ValueError("Publish an amendment BEFORE tests or replay")
    return digest(ROOT / "freeze.json")


def destination(value):
    path = (ROOT / value).resolve()
    if not path.is_relative_to(ROOT) or path == ROOT or "holdout" in str(path).lower() or path.parts[len(ROOT.parts)] not in ("results", ".cache"):
        raise ValueError("Output must be isolated in revision results/cache")
    path.mkdir(parents=True, exist_ok=True)
    return path


def robust_bootstrap(x, reference_sd, count, block, seed, batch=20, error_multiplier=8):
    x, reference_sd = np.asarray(x), np.asarray(reference_sd)
    n, m = x.shape
    if count < 1 or batch < 1 or not 1 <= block <= n or reference_sd.shape != (m,) or (reference_sd <= 0).any() or not np.isfinite(x).all() or not np.isfinite(reference_sd).all():
        raise ValueError("Observed scale/data or bootstrap shape invalid")
    extended = np.concatenate([x, x[:block - 1]], axis=0)
    pref = np.vstack([np.zeros(m), np.cumsum(extended, axis=0)])
    pref2 = np.vstack([np.zeros(m), np.cumsum(extended ** 2, axis=0)])
    sums, squares = pref[block:block + n] - pref[:n], pref2[block:block + n] - pref2[:n]
    full, rem = divmod(n, block)
    tail_sums = pref[rem:rem + n] - pref[:n] if rem else None
    tail_squares = pref2[rem:rem + n] - pref2[:n] if rem else None
    rng = np.random.default_rng(seed)
    raw, linear = np.empty((count, m)), np.empty((count, m))
    degenerate = np.zeros((count, m), dtype=bool)
    for start in range(0, count, batch):
        size = min(batch, count - start)
        idx = rng.integers(0, n, size=(size, full + bool(rem)))
        s, q = sums[idx[:, :full]].sum(axis=1), squares[idx[:, :full]].sum(axis=1)
        if rem:
            s += tail_sums[idx[:, -1]]
            q += tail_squares[idx[:, -1]]
        square_mean = s ** 2 / n
        numerator = q - square_mean
        bound = error_multiplier * (n + block) * np.finfo(float).eps * (np.abs(q) + np.abs(square_mean))
        if (numerator < -4 * bound).any():
            raise ValueError("Variance cancellation exceeds the numerical error bound")
        bad = numerator <= bound
        sd = np.sqrt(np.maximum(numerator, 0) / (n - 1))
        raw[start:start + size] = np.divide(s / n, sd, out=np.full_like(s, np.inf), where=~bad)
        linear[start:start + size] = s / n / reference_sd
        degenerate[start:start + size] = bad
    return raw, linear, degenerate


@lru_cache(maxsize=8)
def tail_bound_table(n, confidence):
    k = np.arange(n)
    result = np.ones(n + 1)
    result[:n] = np.maximum(beta.ppf(confidence, k + 1, n - k), (k + 1) / (n + 1))
    result.flags.writeable = False
    return result


def fit(z_null, labels, p):
    z = np.asarray(z_null)
    if z.ndim != 2 or z.shape[1] != len(labels) or len(z) < 2 or np.isnan(z).any() or np.isneginf(z).any():
        raise ValueError("Invalid null statistics")
    unique = sorted(set(labels))
    maxima = np.column_stack([z[:, np.array(labels) == g].max(axis=1) for g in unique])
    refs = {}
    for j, g in enumerate(unique):
        v = maxima[:, j]
        count = int(np.isposinf(v).sum())
        if count:
            refs[g] = {"status": "UNSCORABLE", "degenerate_calibration_draws": count,
                       "expected_maximum": None, "MC_standard_error": None, "reference_upper": None}
        else:
            mean, se = float(v.mean()), float(v.std(ddof=1) / math.sqrt(len(v)))
            refs[g] = {"status": "CALCULABLE", "degenerate_calibration_draws": 0,
                       "expected_maximum": mean, "MC_standard_error": se,
                       "reference_upper": max(0., mean + float(ndtri(p["monte_carlo_confidence"])) * se)}
    return {"groups": unique, "references": refs, "calibration_group_maxima": maxima,
            "group_sorted": np.sort(maxima, axis=0), "global_sorted": np.sort(maxima.max(axis=1)),
            "tail_bounds": tail_bound_table(len(z), p["monte_carlo_confidence"])}


def confidences(z, sorted_null, bounds):
    counts = len(sorted_null) - np.searchsorted(sorted_null, z, side="left")
    return 1 - bounds[counts]


def evaluate(z, labels, model, p):
    z = np.asarray(z)
    if z.shape[-1] != len(labels) or np.isnan(z).any() or np.isneginf(z).any():
        raise ValueError("Invalid statistics")
    local_normal, local_empirical = np.zeros_like(z), np.zeros_like(z)
    for g in model["groups"]:
        idx = np.flatnonzero(np.array(labels) == g)
        ref = model["references"][g]
        if ref["status"] == "CALCULABLE":
            local_normal[..., idx] = ndtr(z[..., idx] - ref["reference_upper"])
        j = model["groups"].index(g)
        local_empirical[..., idx] = confidences(z[..., idx], model["group_sorted"][:, j], model["tail_bounds"])
    local = np.minimum(local_normal, local_empirical)
    global_conf = confidences(z, model["global_sorted"], model["tail_bounds"])
    passed = (local >= p["dsr_threshold"]) & (global_conf >= p["global_confidence_guard"])
    return local_normal, local_empirical, local, global_conf, passed


def validation_summary(z, labels, model, p, adverse):
    normal, empirical, local, _, _ = evaluate(z, labels, model, p)
    eligible = np.max(np.where(local >= p["dsr_threshold"], z, -np.inf), axis=1)
    raw_pass = confidences(eligible, model["global_sorted"], model["tail_bounds"]) >= p["global_confidence_guard"]
    events = raw_pass | adverse
    k, n = int(events.sum()), len(events)
    bound = binomial_upper(k, n, p["validation_confidence"])
    result = {"paths": n, "statistical_false_positives": int(raw_pass.sum()), "degenerate_adverse_events": int(adverse.sum()),
              "adversarial_false_positives_union": k, "empirical_FWER": k / n, "FWER_upper_95": bound,
              "passes_FWER_limit": bound <= p["global_error_limit"]}
    return result, eligible


def generate_null(name, count, labels, seed):
    if name == "signed_group_t5":
        x = synthetic_null("grouped_t5", count, labels, seed)
        return x * np.where(np.arange(len(labels)) % 2, -1., 1.)
    return synthetic_null(name, count, labels, seed)


def adoption(validations, quality, refs, p):
    expected = {(s, b) for s in ["conditional_empirical_block_null", *p["null_scenarios"]] for b in ("A", "B")}
    complete = len(validations) == len(expected) and {(r["scenario"], r["batch"]) for r in validations} == expected
    blocked = [g for g, r in refs.items() if r["status"] != "CALCULABLE"]
    accepted = bool(complete and all(v["passes_FWER_limit"] for v in validations) and quality["passes_degeneracy_limit"] and len(blocked) < len(refs))
    status = "REJECT_CALIBRATION"
    if accepted:
        status = "CONDITIONAL_PASS_RESEARCH_ONLY_WITH_UNSCORABLE_GROUPS" if blocked else "CONDITIONAL_PASS_RESEARCH_ONLY"
    return {"status": status, "conditional_calibration_accepted": accepted, "unscorable_groups": blocked,
            "strategy_promotion_allowed": False, "legacy_weekly_status_preserved": "REJECT", "real_money_enabled": False}
