import sys,unittest
from pathlib import Path
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'scripts'))
from holdout_once import authorize,main
class GateTests(unittest.TestCase):
    def test_no_approval_cannot_touch_sealed_files(self):
        with patch.object(Path,'read_bytes',side_effect=AssertionError('file read')):
            with self.assertRaises(PermissionError):authorize(None,{})
        with patch.object(sys,'argv',['holdout_once.py','--sealed-root','NONEXISTENT-SEALED','--output','NO-OUTPUT']):
            with patch.object(Path,'read_text',side_effect=AssertionError('file read')):
                with self.assertRaises(PermissionError):main()
if __name__=='__main__':unittest.main()
