import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
from reassess import ROOT, hashes, parent_lock, boundary, write_json

if __name__ == "__main__":
    boundary()
    if parent_lock() != "6349c5279264bf4040da8da5451537a8e72c49eef97eb31490b40a69b14be8de":
        raise ValueError("Parent changed")
    write_json(ROOT / "freeze.json", {"procedure": "reassessment-158-v1", "files": hashes(), "holdout_allowed": False})
    print("Procedure/source/input hashes frozen. Publish before classification.")
