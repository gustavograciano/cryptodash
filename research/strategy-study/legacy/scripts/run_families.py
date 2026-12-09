import sys; import os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from families import *
import json
TRAIN,TEST=730,182
guide=pd.DataFrame(json.load(open(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),'resultados-dev','guide_dev.json'))))
trial_sr=list(guide[guide.sym.isin(UNLOCK_PASS)].sharpe/np.sqrt(365))
rows=[]; oos_series={}
for sym in sorted(UNLOCK_PASS):
    d=load(sym,'1d'); d=d[d.index<=DEV_END]
    V={k:apply_unlock(sym,v) for k,v in variants(d).items()}
    R={k:run_positions(d,v) for k,v in V.items()}
    start=d.index[0]+pd.Timedelta(days=200)   # warmup
    for k,r in R.items():
        st=stats(r[r.index>=start]); trial_sr.append(st['sharpe']/np.sqrt(365))
        rows.append(dict(sym=sym,fam=k[0],var=k[1],**{x:round(y,3) for x,y in st.items()}))
    fams=sorted({k[0] for k in R})
    hold=hold_returns(d)
    for fam in fams:
        keys=[k for k in R if k[0]==fam]; parts=[]; picks=[]
        t0=start
        while True:
            tr_end=t0+pd.Timedelta(days=TRAIN); te_end=tr_end+pd.Timedelta(days=TEST)
            if tr_end>=d.index[-1]: break
            best=max(keys,key=lambda k: stats(R[k][(R[k].index>=t0)&(R[k].index<tr_end)])['sharpe'])
            seg=R[best][(R[best].index>=tr_end)&(R[best].index<te_end)]; parts.append(seg); picks.append(best[1])
            t0=t0+pd.Timedelta(days=TEST)
        oos=pd.concat(parts); oos_series[(sym,fam)]=(oos,picks)
pd.DataFrame(rows).to_csv(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),'resultados-dev','family_trials_dev.csv'),index=False)
N=len(trial_sr); var_all=float(np.var(trial_sr)); var=float(np.var(trial_sr[81:]))
print('N trials total =',N,' var(SR per-period)=',round(var,6))
out=[]
for (sym,fam),(oos,picks) in oos_series.items():
    d=load(sym,'1d'); hold=hold_returns(d[(d.index>=oos.index[0])&(d.index<=oos.index[-1]+pd.Timedelta(days=1))])
    s=stats(oos); hs=stats(hold); D=dsr(oos,N,var)
    ok= s['ret']>0 and s['sharpe']>hs['sharpe'] and D>=0.95 and s['mdd']>hs['mdd']
    out.append(dict(sym=sym,fam=fam,oos_from=str(oos.index[0].date()),ret=round(s['ret'],3),sharpe=round(s['sharpe'],3),mdd=round(s['mdd'],3),
        hold_ret=round(hs['ret'],3),hold_sharpe=round(hs['sharpe'],3),hold_mdd=round(hs['mdd'],3),DSR=round(D,3),DSR_allvar=round(dsr(oos,N,var_all),3),PASS=ok,picks='|'.join(sorted(set(picks)))))
o=pd.DataFrame(out); o.to_csv(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),'resultados-dev','walkforward_dev.csv'),index=False)
pd.set_option('display.width',250); print(o.to_string())
