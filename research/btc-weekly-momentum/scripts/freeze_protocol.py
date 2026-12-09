import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from experiment import EXP_ROOT, frozen_files, policy, boundary, write_json, check_freeze

if __name__ == "__main__":
    boundary()
    if check_freeze() != policy()["parent_freeze_sha256"]:
        raise ValueError("Parent engine is not the published revision")
    write_json(EXP_ROOT / "freeze.json", {"protocol": policy()["protocol"], "files": frozen_files(),
                                         "already_seen_development": True, "holdout_allowed": False})
    print("Frozen. Commit and push BEFORE running tests or development simulation.")
