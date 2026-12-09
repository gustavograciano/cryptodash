import sys,unittest,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'scripts'))
import numpy as np
import pandas as pd
from model import State,run,step,target,psr,moments,dsr,validate_daily,COST

def fixture(n=180):
    close=100+np.arange(n)*.3+np.sin(np.arange(n)/5)*2
    return pd.DataFrame({'o':close,'h':close+1,'l':close-1,'c':close+.1,'v':100.},index=pd.date_range('2023-01-01',periods=n,tz='UTC'))
def records(df):return [{'ts':str(ts),**{k:float(row[k]) for k in ['o','h','l','c','v']}} for ts,row in df.iterrows()]

class LedgerTests(unittest.TestCase):
    def test_prefix_and_future_open_cannot_change_signal_or_fill(self):
        df=fixture();changed=df.copy();changed.iloc[101:,:4]*=2
        a=run(df,df.index[61],df.index[-1]);b=run(changed,df.index[61],df.index[-1])
        self.assertEqual(a.decisions[:40],b.decisions[:40])
        self.assertEqual(a.fills[0],b.fills[0])
        for k in range(61,102):
            self.assertEqual(target(records(df.iloc[:k])),target(records(changed.iloc[:k])))
    def test_every_truncated_prefix_preserves_all_decisions(self):
        df=fixture(90);full=run(df,df.index[61],df.index[-1])
        for k in range(62,len(df)+1):
            prefix=run(df.iloc[:k],df.index[61],df.index[k-1])
            self.assertEqual(prefix.decisions,full.decisions[:len(prefix.decisions)])
    def test_checkpoint_preserves_position_costs_and_equity(self):
        df=fixture();rows=records(df);a=State(history=rows[:61]);b=State(history=rows[:61])
        for i in range(61,len(rows)):
            step(a,rows[i],rows[i]['c'] if i==len(rows)-1 else rows[i+1]['o'],i==len(rows)-1)
            if i==110:b=State(**json.loads(json.dumps(b.checkpoint())))
            step(b,rows[i],rows[i]['c'] if i==len(rows)-1 else rows[i+1]['o'],i==len(rows)-1)
        self.assertEqual(a.checkpoint(),b.checkpoint());self.assertGreater(a.fees,0)
    def test_one_entry_and_terminal_exit_notional_fees(self):
        df=fixture(65);a=run(df,df.index[61],df.index[-1],benchmark=True)
        self.assertEqual(len(a.returns),4);self.assertEqual([f['side'] for f in a.fills],['BUY','SELL'])
        for f in a.fills:self.assertAlmostEqual(f['cost'],f['notional']*COST,places=14)
        self.assertAlmostEqual(a.fills[0]['notional']*(1+COST),250,places=12)
        self.assertAlmostEqual(a.equity,a.fills[-1]['notional']*(1-COST),places=12)
        self.assertEqual(a.quantity,0);self.assertEqual(a.fills[0]['price'],df.iloc[61].o)
        self.assertEqual(a.fills[-1]['price'],df.iloc[-1].c)
    def test_strict_boundary_and_invalid_signal(self):
        rows=records(fixture(61));rows[-1]['c']=rows[0]['c'];self.assertEqual(target(rows),0)
        rows[-1]['c']=rows[0]['c']+1;rows[-1]['h']=max(rows[-1]['o'],rows[-1]['c'])+1;rows[-1]['l']=min(rows[-1]['o'],rows[-1]['c'])-1
        self.assertEqual(target(rows),1);rows[-1]['v']=0;self.assertEqual(target(rows),0)
        self.assertEqual(target(rows[1:]),0)
    def test_calendar_and_warmup_fail_closed(self):
        df=fixture();self.assertRaises(ValueError,validate_daily,df.drop(df.index[80]))
        self.assertRaises(ValueError,run,df,df.index[60],df.index[-1])
    def test_psr_equal_known_value_and_degenerate_samples(self):
        r=np.array([.01,-.02,.03,-.01,.02,-.03,.04,.01])
        sr,_,_,v,n=moments(r);self.assertEqual(psr(r,sr),.5)
        from statistics import NormalDist
        self.assertAlmostEqual(psr(r,sr-1.6448536269514722*np.sqrt(v/(n-1))),.95,places=13)
        for sample in ([0]*699,[.01]*699,[.1,-.1], [float('nan')]*10):self.assertRaises(ValueError,psr,sample,0)
        self.assertRaises(ValueError,dsr,r,157,.01)

if __name__=='__main__':unittest.main()
