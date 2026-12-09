import sys; import os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from engine import *
import itertools, json
res={}; trial_srs=[]; out=[]
for sym in ALL:
    h=load(sym,'1h'); h=h[h.index<=DEV_END]
    d=load(sym,'1d'); d=d[(d.index>=h.index[0].normalize())&(d.index<=DEV_END)]
    hs=stats(hold_returns(d))
    for lb,am,rm in itertools.product([10,20,40],[1.0,1.5,2.0],[1.5,2.0,3.0]):
        daily,tr,rej,eq=run_breakout(sym,h,lb,am,rm)
        st=stats(daily); 
        if sym in UNLOCK_PASS: trial_srs.append(st['sharpe']/np.sqrt(365))
        wins=sum(1 for t in tr if t[2]>0)
        row=dict(sym=sym,lb=lb,atr=am,R=rm,trades=len(tr),wins=wins,**{k:round(v,4) for k,v in st.items()},hold_ret=round(hs['ret'],4),hold_sharpe=round(hs['sharpe'],3),hold_mdd=round(hs['mdd'],3),rej=rej,final=round(eq.iloc[-1],2))
        out.append(row)
json.dump(out,open(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),'resultados-dev','guide_dev.json'),'w'),default=str)
import pandas as pd
df=pd.DataFrame(out)
print(df[(df.lb==20)&(df.atr==1.5)&(df.R==2.0)].drop(columns=['rej']).to_string())
print(df[(df.lb==20)&(df.atr==1.5)&(df.R==2.0)][['sym','rej']].to_string())
g=df[df.sym.isin(UNLOCK_PASS)]
print('\nGrid (BTC/ETH/DOGE, 27 each): positive ret', (g.ret>0).sum(),'/',len(g),' sharpe>hold', (g.sharpe>g.hold_sharpe).sum())
print(g.groupby('sym')[['ret','sharpe']].describe().round(3).to_string())
