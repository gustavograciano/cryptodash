import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import itertools
import numpy as np
import pandas as pd
from common import Journal, write_json
from data import CUTOFF
from engine import simulate
from signals import execution_plan, guide_signal
from walkforward import benchmark
from runners import setup, paired, registry, save_result, environment

def main():
    p, freeze, store, out = setup()
    rows, entries = [], []
    grid = p["guide_grid"]
    with Journal(out / "guide-ledger.jsonl.gz") as ledger, Journal(out / "guide-returns.jsonl.gz") as returns:
        for sym in p["all_symbols"]:
            d = store.load(sym, "1h")
            hold = benchmark(d, p, d.index[0], CUTOFF, f"control:guide:{sym}", sym, "1h")
            for fill in hold.fills:
                ledger.append(fill)
            for lookback, multiple, reward in itertools.product(grid["lookback"], grid["atr_multiple"], grid["target_nominal_r"]):
                config = {"lookback": lookback, "atr_multiple": multiple, "nominal_r": reward}
                trial_id = f"guide:{sym}:L{lookback}:A{multiple:g}:R{reward:g}"
                signal = guide_signal(d, lookback, multiple, reward, grid["sma_period"], p["atr_period"])
                if sym not in p["eligible_symbols"]:
                    rows.append({"trial_id": trial_id, "symbol": sym, "configuration": config, "status": "UNKNOWN",
                                 "blocked_by": "Unlock point-in-time unknown", "blocked_signals": int((signal.enter & (d.v > 0)).sum()),
                                 "return": 0., "trades": 0, "final_equity": p["initial_cash"]})
                    continue
                plan = execution_plan(d, signal, "1h", trial_id)
                result = simulate(d, plan, p, trial_id=trial_id, symbol=sym, interval="1h")
                save_result(ledger, returns, result, trial_id)
                sha = store.manifest["dev"][f"data/dev/{sym}_1h.csv.gz"]["sha256"]
                record = registry(result, trial_id, sym, "guide-fixed", config, "1h", sha)
                entries.append(record)
                rows.append(paired({"trial_id": trial_id, "symbol": sym, "configuration": config, "status": "COMPLETED", **result.summary()}, hold))
    if len(entries) != p["dsr"]["expected_guide_trials"]:
        raise ValueError("Guide search budget mismatch")
    write_json(out / "guide-trials.json", {"freeze_sha256": freeze, "rows": rows})
    write_json(out / "guide-registry.json", {"freeze_sha256": freeze, "trials": entries})
    write_json(out / "data-validation.json", {"datasets": store.checked, "holdout_reads": 0, "network_requests": 0})
    write_json(out / "environment.json", environment())
    print(f"Guide complete: {len(entries)} eligible, {len(rows) - len(entries)} blocked; full ledger persisted; holdout sealed.")

if __name__ == "__main__":
    main()
