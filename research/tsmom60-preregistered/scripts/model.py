"""Fixed daily TSMOM60. Continuous notional ledger; no LLM, selection or risk overlay."""
from dataclasses import dataclass, field, asdict
from math import isfinite, sqrt, erfc, e
from statistics import NormalDist
import numpy as np
import pandas as pd

COST=0.0015
LOOKBACK=60
DAY=pd.Timedelta(days=1)

def validate_daily(df):
    if not isinstance(df.index,pd.DatetimeIndex) or str(df.index.tz)!='UTC':
        raise ValueError('UTC daily index required')
    if len(df)==0 or not df.index.is_unique or not df.index.is_monotonic_increasing:
        raise ValueError('Empty, duplicated or unordered daily series')
    if any(df.index[i]-df.index[i-1]!=DAY for i in range(1,len(df))):
        raise ValueError('Daily continuity required')
    if any(t.hour or t.minute or t.second or t.microsecond for t in df.index):
        raise ValueError('Daily UTC openings required')
    values=df[['o','h','l','c','v']].to_numpy(dtype=float)
    if not np.isfinite(values).all() or (df[['o','h','l','c']]<=0).any().any() or (df.v<0).any():
        raise ValueError('Invalid price/volume')
    if ((df.h<df[['o','c']].max(axis=1)) | (df.l>df[['o','c']].min(axis=1)) | (df.h<df.l)).any():
        raise ValueError('Incoherent OHLC')

def valid_signal(bar):
    return bar['v']>0 and bar['l']>0 and bar['l']<=min(bar['o'],bar['c']) and bar['h']>=max(bar['o'],bar['c'])

def target(history):
    if len(history)<LOOKBACK+1:
        return 0
    last=history[-1]
    return int(valid_signal(last) and last['c']/history[-LOOKBACK-1]['c']>1)

@dataclass
class State:
    cash: float=250.0
    quantity: float=0.0
    equity: float=250.0
    fees: float=0.0
    history: list=field(default_factory=list)
    fills: list=field(default_factory=list)
    returns: list=field(default_factory=list)
    marks: list=field(default_factory=list)
    decisions: list=field(default_factory=list)

    def checkpoint(self):return asdict(self)

def step(state,bar,end_price,terminal=False,benchmark=False):
    """end_price is valuation only. Signal and opening fill never use it."""
    if not state.history or pd.Timestamp(bar['ts'])-pd.Timestamp(state.history[-1]['ts'])!=DAY:
        raise ValueError('Warmup/state continuity broken')
    desired=1 if benchmark else target(state.history)
    at=bar['ts'];opening=float(bar['o'])
    expected=state.cash+state.quantity*opening
    if not np.isclose(expected,state.equity,rtol=1e-11,atol=1e-10):
        raise ValueError('Opening wealth differs from previous mark')
    state.decisions.append({'execution_open':at,'signal_close':str(pd.Timestamp(state.history[-1]['ts'])+DAY-pd.Timedelta(milliseconds=1)),'target':desired})
    def fill(side,price,when):
        if side=='BUY':
            q=state.cash/(price*(1+COST));notional=q*price;fee=notional*COST
            state.cash=max(0.0,state.cash-notional-fee);state.quantity+=q
        else:
            q=state.quantity;notional=q*price;fee=notional*COST
            state.cash+=notional-fee;state.quantity=0.0
        state.fees+=fee
        state.fills.append({'side':side,'time':when,'price':price,'quantity':q,'notional':notional,'cost':fee})
    if desired and state.quantity==0 and state.cash>0:fill('BUY',opening,at)
    if not desired and state.quantity>0:fill('SELL',opening,at)
    if terminal and state.quantity>0:fill('SELL',float(end_price),at+' close')
    equity=state.cash+state.quantity*end_price
    state.returns.append(equity/state.equity-1)
    state.equity=equity;state.marks.append(equity)
    state.history=(state.history+[bar])[-61:]

def run(df,start,end,warmup=None,benchmark=False):
    validate_daily(df)
    bars=df[(df.index>=start)&(df.index<=end)]
    if len(bars)==0:raise ValueError('No execution bars')
    history=(df[df.index<bars.index[0]] if warmup is None else warmup).tail(61)
    if len(history)!=61:raise ValueError('61 prior daily closes required')
    validate_daily(history)
    records=[{'ts':str(ts),**{k:float(row[k]) for k in ['o','h','l','c','v']}} for ts,row in bars.iterrows()]
    prior=[{'ts':str(ts),**{k:float(row[k]) for k in ['o','h','l','c','v']}} for ts,row in history.iterrows()]
    state=State(history=prior)
    for i,bar in enumerate(records):
        terminal=i==len(records)-1
        step(state,bar,float(bar['c']) if terminal else records[i+1]['o'],terminal,benchmark)
    return state

def moments(returns):
    r=pd.Series(returns,dtype=float)
    if len(r)<4 or not np.isfinite(r).all() or (r<=-1).any() or np.ptp(r.to_numpy())==0 or not isfinite(r.std(ddof=1)) or r.std(ddof=1)<=0:
        raise ValueError('Undefined Sharpe sampling distribution')
    sr=float(r.mean()/r.std(ddof=1));sk=float(r.skew());ku=float(r.kurt())+3
    variance=1-sk*sr+(ku-1)/4*sr*sr
    if not all(isfinite(x) for x in [sr,sk,ku,variance]) or variance<=0:
        raise ValueError('Degenerate Sharpe sampling variance')
    return sr,sk,ku,variance,len(r)

def psr(returns,benchmark_sr):
    sr,sk,ku,variance,n=moments(returns)
    if not isfinite(benchmark_sr):raise ValueError('Invalid fixed benchmark')
    z=(sr-benchmark_sr)*sqrt(n-1)/sqrt(variance)
    return .5*erfc(-z/sqrt(2))

def dsr(returns,n_trials,variance):
    if n_trials!=158 or not isfinite(variance) or variance<0:raise ValueError('Frozen 158-trial variance required')
    g=.5772156649015329;normal=NormalDist()
    sr0=sqrt(variance)*((1-g)*normal.inv_cdf(1-1/n_trials)+g*normal.inv_cdf(1-1/(n_trials*e)))
    return psr(returns,sr0)

def metrics(state):
    r=np.asarray(state.returns,dtype=float);wealth=np.r_[250.0,state.marks]
    sigma=float(np.std(r,ddof=1));sr=float(np.mean(r)/sigma) if sigma>0 else None
    return {'return':float(state.equity/250-1),'daily_sharpe':sr,'sharpe':None if sr is None else sr*sqrt(365),
        'max_drawdown':float(np.min(wealth/np.maximum.accumulate(wealth)-1)), 'days':len(r),'final_equity':state.equity,
        'cost':state.fees,'fills':len(state.fills),'round_trips':sum(f['side']=='SELL' for f in state.fills),
        'time_exposed_fraction':sum(d['target'] for d in state.decisions)/len(state.decisions)}

def verdict(strategy,hold):
    a,b=metrics(strategy),metrics(hold)
    probability=psr(strategy.returns,b['daily_sharpe'])
    gates={'C1':a['return']>0,'C2':a['sharpe']>=b['sharpe'],'C3':abs(a['max_drawdown'])<abs(b['max_drawdown']),'C4':probability>=.95}
    return {'verdict':'APROVADA' if all(gates.values()) else 'REPROVADA','gates':gates,'PSR_vs_fixed_hold':probability,
        'PSR_vs_zero_informative_only':psr(strategy.returns,0),'strategy':a,'hold':b}
