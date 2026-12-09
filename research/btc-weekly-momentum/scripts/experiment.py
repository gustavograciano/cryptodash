"""One preregistered weekly hypothesis; immutable inherited execution and search history."""
from pathlib import Path
import sys

EXP_ROOT = Path(__file__).resolve().parents[1]
STUDY = EXP_ROOT.parent / "strategy-study"
sys.path.insert(0, str(STUDY / "scripts"))
import json
import math
import numpy as np
import pandas as pd
from common import boundary, check_freeze, digest, verify_legacy, write_json
from signals import family_signal, execution_plan


def policy():
    return json.loads((EXP_ROOT / "policy.json").read_text(encoding="utf-8"))


def frozen_files():
    own = [EXP_ROOT / n for n in ("PROTOCOL.md", "policy.json", "requirements.txt")]
    own += sorted((EXP_ROOT / "scripts").glob("*.py")) + sorted((EXP_ROOT / "tests").glob("*.py"))
    inherited = [STUDY / "freeze.json", STUDY / "results/dev-v2/trial-registry.json",
                 STUDY / "results/dev-v2/guide-returns.jsonl.gz", STUDY / "results/dev-v2/families-returns.jsonl.gz"]
    return {p.relative_to(EXP_ROOT.parent).as_posix(): digest(p) for p in own + inherited}


def validate_lock():
    p = policy()
    if p["holdout_allowed"] or p["real_money_enabled"] or p["testnet_enabled"] or p["research_ai_calls"] != 0 or p["office_agents_daily_budget_usd"] != 10:
        raise ValueError("Experiment must remain offline, sealed, paper-only and within the unchanged budget")
    if check_freeze() != p["parent_freeze_sha256"]:
        raise ValueError("Inherited engine changed")
    record = json.loads((EXP_ROOT / "freeze.json").read_text(encoding="utf-8"))
    if record["files"] != frozen_files():
        raise ValueError("Experiment differs from its freeze; publish an amendment BEFORE tests/replay")
    verify_legacy()
    return digest(EXP_ROOT / "freeze.json")


def destination(value):
    path = (EXP_ROOT / value).resolve()
    if not path.is_relative_to(EXP_ROOT.resolve()) or "holdout" in str(path).casefold() or path == EXP_ROOT.resolve() or path.parts[len(EXP_ROOT.parts)] not in ("results", ".cache"):
        raise ValueError("Output must be an isolated results/cache directory inside the experiment")
    path.mkdir(parents=True, exist_ok=True)
    return path


def make_plan(df, case, inherited):
    if str(df.index.tz) != "UTC":
        raise ValueError("Decision calendar requires UTC daily candles")
    lookback = case["lookback_days"]
    if lookback not in (45, 60, 75) or case["calendar"] not in ("weekly", "daily"):
        raise ValueError("Case outside frozen design")
    desired = (df.c / df.c.shift(lookback) > 1).astype(float)
    signal = family_signal(df, desired, inherited)
    plan = execution_plan(df, signal, "1d", case["trial_id"])
    ready = df.c.shift(lookback).notna().shift(1, fill_value=False)
    valid = ready & plan.universe & plan.consecutive
    scheduled = df.index.weekday == 0 if case["calendar"] == "weekly" else np.ones(len(df), dtype=bool)
    plan["enter"] &= valid & scheduled
    plan["exit"] &= valid & scheduled
    return plan


def blocks_indices(rng, observations, paths, block_days):
    if min(observations, paths, block_days) < 1:
        raise ValueError("Invalid block bootstrap shape")
    starts = rng.integers(0, observations, size=(paths, math.ceil(observations / block_days)))
    return ((starts[:, :, None] + np.arange(block_days)) % observations).reshape(paths, -1)[:, :observations]


def bootstrap(strategy, hold, spec):
    if not strategy.index.equals(hold.index) or len(strategy) < 30:
        raise ValueError("Bootstrap requires aligned daily evaluation returns")
    r, h = strategy.to_numpy(), hold.to_numpy()
    if not np.isfinite(r).all() or not np.isfinite(h).all() or (r <= -1).any() or (h <= -1).any():
        raise ValueError("Invalid bootstrap returns")
    rng = np.random.default_rng(spec["seed"])
    outputs = {key: [] for key in ("strategy_return", "hold_return", "strategy_drawdown_loss", "hold_drawdown_loss", "sharpe_difference")}
    for start in range(0, spec["paths"], spec["batch_size"]):
        n = min(spec["batch_size"], spec["paths"] - start)
        idx = blocks_indices(rng, len(r), n, spec["block_days"])
        sharpe = []
        for name, values in (("strategy", r), ("hold", h)):
            paths = values[idx]
            wealth = np.cumprod(1 + paths, axis=1)
            peak = np.maximum(1., np.maximum.accumulate(wealth, axis=1))
            outputs[name + "_return"].extend((wealth[:, -1] - 1).tolist())
            outputs[name + "_drawdown_loss"].extend((-np.min(wealth / peak - 1, axis=1)).tolist())
            sd = np.std(paths, axis=1, ddof=1)
            sharpe.append(np.divide(np.mean(paths, axis=1), sd, out=np.zeros(n), where=sd > 1e-15) * np.sqrt(365))
        outputs["sharpe_difference"].extend((sharpe[0] - sharpe[1]).tolist())
    result = {"specification": spec, "diagnostic_only": True, "new_independent_observations": 0}
    for name, values in outputs.items():
        result[name] = {str(q): float(np.quantile(values, q, method="linear")) for q in spec["quantiles"]}
    result["fraction_positive_strategy_return"] = float(np.mean(np.array(outputs["strategy_return"]) > 0))
    return result


def requirements_gates(metrics, hold, score, threshold):
    return {"positive_net_return": metrics["return"] > 0,
            "sharpe_above_paired_hold": metrics["sharpe"] > hold["sharpe"],
            "smaller_drawdown_than_hold": metrics["max_drawdown"] > hold["max_drawdown"],
            "cumulative_DSR_at_least_threshold": score >= threshold}


def verdict(candidate_gates, auxiliary_returns):
    numerical = bool(all(candidate_gates.values()))
    robust = all(value > 0 for value in auxiliary_returns)
    return {"primary_gates_pass": numerical, "robustness_veto_pass": robust,
            "candidate_for_separate_prospective_protocol": numerical and robust,
            "status": "CANDIDATE_FOR_PROSPECTIVE_PROTOCOL_ONLY" if numerical and robust else "REJECT",
            "real_money_enabled": False, "testnet_enabled": False, "holdout_allowed": False}
