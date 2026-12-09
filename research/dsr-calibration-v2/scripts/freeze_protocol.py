import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from revision import ROOT, policy, hashes, validate_parent, boundary, write_json

if __name__ == "__main__":
    boundary()
    if validate_parent() != policy()["parent_freeze_sha256"]:
        raise ValueError("Parent calibration is not the published immutable revision")
    write_json(ROOT / "freeze.json", {"protocol": policy()["protocol"], "files": hashes(), "holdout_allowed": False})
    print("Revision frozen. Commit and publish BEFORE tests or new simulations.")
