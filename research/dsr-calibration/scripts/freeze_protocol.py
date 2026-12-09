import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from calibration import CAL_ROOT, policy, records, groups_for, frozen_files, validate_parent, boundary, write_json

if __name__ == "__main__":
    boundary()
    p = policy()
    if validate_parent() != p["parent_freeze_sha256"]:
        raise ValueError("Parent is not the published frozen study")
    groups = groups_for(records())
    if len(groups) != p["expected_trials"] or len(set(groups.values())) != p["expected_groups"]:
        raise ValueError("Unexpected metadata-only partition")
    write_json(CAL_ROOT / "groups.json", groups)
    write_json(CAL_ROOT / "freeze.json", {"protocol": p["protocol"], "files": frozen_files(),
                                         "groups_use_metadata_only": True, "holdout_allowed": False})
    print("Protocol, groups, source and tests frozen. Commit/push BEFORE tests or calibration.")
