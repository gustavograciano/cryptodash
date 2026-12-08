import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import ROOT, frozen_hashes, write_json

if __name__ == "__main__":
    write_json(ROOT / "freeze.json", {"protocol": "strategy-study-dev-v2", "already_seen_development": True,
                                     "holdout_allowed": False, "files": frozen_hashes()})
    print("Protocol/source hashes frozen. Commit and publish BEFORE running corrected development.")
