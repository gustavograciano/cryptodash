"""Development only. No CLI data path and no access to any sealed/2025 candle file."""
import sys,json,hashlib,platform,math,argparse
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import numpy as np
import pandas as pd
from model import run,metrics,psr,dsr,validate_daily

ROOT=Path(__file__).resolve().parents[3]
OUT=ROOT/'.cache/tsmom60-reference'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def save(name,value):
    path=OUT/name;path.write_text(json.dumps(value,indent=2,sort_keys=True,allow_nan=False)+'\n',encoding='utf-8',newline='\n');return {'path':str(path.relative_to(ROOT)).replace('\\','/'),'sha256':sha(path)}
def main():
    global OUT
    parser=argparse.ArgumentParser();parser.add_argument('--freeze-development',action='store_true');args=parser.parse_args()
    if args.freeze_development:
        if (ROOT/'research/tsmom60-preregistered/FREEZE.json').exists():raise ValueError('Frozen development reference cannot be overwritten')
        OUT=Path(__file__).resolve().parents[1]/'results/dev'
    source=ROOT/'research/btc-weekly-momentum/results/dev/registry.json'
    registry=json.loads(source.read_text(encoding='utf-8'))
    rows=registry['historical_records_unchanged']+registry['new_records']
    ids=[r['trial_id'] for r in rows]
    reassessment=json.loads((ROOT/'research/reassessment-158/results/dev/all-158.json').read_text(encoding='utf-8'))
    reference=reassessment if isinstance(reassessment,list) else reassessment['trials']
    if len(ids)!=158 or len(set(ids))!=158 or set(ids)!={r['trial_id'] for r in reference}:raise ValueError('158-trial identity mismatch')
    frozen=[{'trial_id':r['trial_id'],'daily_sharpe':r['metrics']['daily_sharpe'],'kind':r['kind'],'symbol':r['symbol'],'configuration':r.get('configuration')} for r in rows]
    variance=float(np.var([r['daily_sharpe'] for r in frozen],ddof=0))
    sys.path.insert(0,str(ROOT/'research/strategy-study/scripts'))
    from data import DataStore
    df=DataStore().load('BTCUSDT','1d');validate_daily(df)
    if df.index[-1]>=pd.Timestamp('2025-01-01',tz='UTC'):raise ValueError('Development cutoff exceeded')
    start=pd.Timestamp('2018-03-05',tz='UTC');end=pd.Timestamp('2024-12-31',tz='UTC')
    a=run(df,start,end);b=run(df,start,end,benchmark=True)
    OUT.mkdir(parents=True,exist_ok=True)
    trial_file=save('trials-158.json',frozen)
    gamma=.5772156649015329
    from statistics import NormalDist
    normal=NormalDist();sr0=math.sqrt(variance)*((1-gamma)*normal.inv_cdf(1-1/158)+gamma*normal.inv_cdf(1-1/(158*math.e)))
    def probability(annual):
        sr=annual/math.sqrt(365);return normal.cdf((sr-sr0)*math.sqrt(698)/math.sqrt(1+sr*sr/2))
    low,high=0.,100.
    for _ in range(100):
        mid=(low+high)/2
        if probability(mid)<.95:low=mid
        else:high=mid
    result={'scope':'Exploratory development only; not holdout; selected pure 100/0 policy without risk overlay',
        'start':str(start),'end':str(end),'strategy':metrics(a),'hold':metrics(b),'PSR_vs_fixed_hold':psr(a.returns,metrics(b)['daily_sharpe']),
        'DSR_all_158':dsr(a.returns,158,variance),'N':158,'V_ddof0':variance,'trials':trial_file,'registry_source_sha256':sha(source),
        'legacy_corrected_risk_sized_L60':next(r for r in rows if r['trial_id']=='daily:BTCUSDT:tsmom:L60'),
        'DSR_power_T699_normal_kurtosis_min_annual_SR':high,'PSR_power_approx_annual_advantage':normal.inv_cdf(.95)*math.sqrt(365/698),
        'environment':{'python':platform.python_version(),'numpy':np.__version__,'pandas':pd.__version__,'platform':platform.platform()},'real_money_enabled':False,'holdout_opened':False}
    if not args.freeze_development:
        frozen=json.loads((ROOT/'research/tsmom60-preregistered/results/dev/reference.json').read_text(encoding='utf-8'))
        for side in ['strategy','hold']:
            for key,value in result[side].items():
                if not math.isclose(value,frozen[side][key],rel_tol=1e-11,abs_tol=1e-12):raise ValueError('Development replay mismatch: '+side+'.'+key)
        for key in ['PSR_vs_fixed_hold','DSR_all_158','V_ddof0']:
            if not math.isclose(result[key],frozen[key],rel_tol=1e-10,abs_tol=0):raise ValueError('Development statistics mismatch: '+key)
        if trial_file['sha256']!=frozen['trials']['sha256']:raise ValueError('Development trial registry hash changed')
        result['matches_frozen_development_reference']=True
    save('reference.json',result);save('ledger.json',a.checkpoint());save('hold-ledger.json',b.checkpoint())
    print(json.dumps({k:v for k,v in result.items() if k!='legacy_corrected_risk_sized_L60'},indent=2))
if __name__=='__main__':main()
