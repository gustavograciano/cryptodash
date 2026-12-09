import numpy as np, pandas as pd
from math import erf, sqrt, log, e
from statistics import NormalDist
import os
ROOT=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
D=os.path.join(ROOT,'data','dev')  # holdout-LACRADO nunca e lido por estes scripts
COST=0.0015  # 0.10% fee + 0.05% slippage per side
DEV_END=pd.Timestamp('2024-12-31 23:59',tz='UTC'); HO_START=pd.Timestamp('2025-01-01',tz='UTC')
UNLOCK_PASS={'BTCUSDT','ETHUSDT','DOGEUSDT'}
ALL=['ADAUSDT','AVAXUSDT','BNBUSDT','BTCUSDT','DOGEUSDT','DOTUSDT','ETHUSDT','LINKUSDT','SOLUSDT','XRPUSDT']
def load(sym,iv):
    df=pd.read_csv(f'{D}/{sym}_{iv}.csv.gz',parse_dates=['ts']).set_index('ts')
    assert df.index.max()<HO_START, 'dado de holdout detectado'
    return df

def roles(sym, bar):
    """Fail-closed roles. Returns dict role->(status, reason)."""
    r={}
    ok = bar.v>0 and bar.l<=min(bar.o,bar.c) and bar.h>=max(bar.o,bar.c)
    r['universe']=('PASS','candle fechado valido') if ok else ('REJECT','candle invalido/sem volume')
    r['unlock']=('PASS','sem calendario de vesting/unlock') if sym in UNLOCK_PASS else ('UNKNOWN','calendario de unlock nao verificavel ponto-no-tempo')
    return r
def allowed(sym, bar): return all(s=='PASS' for s,_ in roles(sym,bar).values())

# ---------- metrics
def stats(daily_ret):
    r=daily_ret.dropna()
    if len(r)<30 or r.std()==0: return dict(ret=float((1+r).prod()-1) if len(r) else 0, sharpe=0.0, mdd=0.0, n=len(r))
    eq=(1+r).cumprod(); mdd=float((eq/eq.cummax()-1).min())
    return dict(ret=float(eq.iloc[-1]-1), sharpe=float(r.mean()/r.std()*np.sqrt(365)), mdd=mdd, n=len(r))

def dsr(daily_ret, n_trials, trial_sr_var):
    """Deflated Sharpe ratio (Bailey & Lopez de Prado 2014), per-period SR."""
    r=daily_ret.dropna(); T=len(r)
    if T<30 or r.std()==0: return 0.0
    sr=r.mean()/r.std(); sk=float(r.skew()); ku=float(r.kurt())+3
    g=0.5772156649; N=NormalDist()
    sr0=sqrt(max(trial_sr_var,1e-12))*((1-g)*N.inv_cdf(1-1/n_trials)+g*N.inv_cdf(1-1/(n_trials*e)))
    den=sqrt(max(1-sk*sr+(ku-1)/4*sr*sr,1e-9))
    return N.cdf((sr-sr0)*sqrt(T-1)/den)

# ---------- daily long/flat engine: pos decided at close t, held from open t+1
def run_positions(df, pos):
    """pos: Series 0/1 indexed like df (decision at close). Returns daily open-to-open returns net of costs."""
    o=df.o; oo=o.shift(-1)/o-1          # return from open t to open t+1
    held=pos.shift(1).fillna(0)          # position held during [open t, open t+1)
    turn=held.diff().abs().fillna(held.abs())
    return (held*oo - turn*COST).iloc[:-1]

def hold_returns(df):
    o=df.o; r=(o.shift(-1)/o-1).iloc[:-1].copy()
    r.iloc[0]-=COST; r.iloc[-1]-=COST
    return r

# ---------- hourly guide engine
def atr_wilder(df,n=14):
    pc=df.c.shift(1); tr=pd.concat([df.h-df.l,(df.h-pc).abs(),(df.l-pc).abs()],axis=1).max(axis=1)
    return tr.ewm(alpha=1/n,adjust=False,min_periods=n).mean()

def run_breakout(sym, df, lookback=20, atr_mult=1.5, rmult=2.0, sma_n=50, risk=0.01, day_loss=0.03, start_cash=250.0, log=None):
    o,h,l,c=(df[k].values for k in 'ohlc'); idx=df.index
    hh=df.h.rolling(lookback).max().shift(1).values
    sma=df.c.rolling(sma_n).mean().values; atr=atr_wilder(df).values
    cash=start_cash; qty=0.0; stop=tgt=0.0; equity_marks=np.empty(len(df)); pending=None
    day=None; day_start_eq=cash; day_realized=0.0; trades=[]; rejects={'unlock':0,'day_loss':0,'gap':0,'universe':0}
    for i in range(len(df)):
        d=idx[i].date()
        if d!=day:
            day=d; day_start_eq=cash+qty*o[i]; day_realized=0.0
        # fill pending entry at this bar's open (observed after the signal bar closed)
        if pending is not None and qty==0:
            s_stop,s_tgt=pending; pending=None
            fill=o[i]*(1+COST)
            if o[i]<=s_stop: rejects['gap']+=1
            else:
                eq=cash; per_unit=fill-s_stop*(1-COST)
                q=min(eq*risk/per_unit, cash/fill)
                if q>0: qty=q; cash-=q*fill; stop,tgt=s_stop,s_tgt; entry=fill; ent_t=idx[i]
        # manage open position (stop first)
        if qty>0:
            px=None
            if l[i]<=stop: px=min(o[i],stop)
            elif h[i]>=tgt: px=max(o[i],tgt) if o[i]>tgt else tgt
            if px is not None:
                proceeds=qty*px*(1-COST); pnl=proceeds-qty*entry
                cash+=proceeds; day_realized+=pnl; trades.append((ent_t,idx[i],pnl)); qty=0.0
        equity_marks[i]=cash+qty*c[i]
        # signal at close i
        if qty==0 and pending is None and i>=max(lookback,sma_n)+1 and not np.isnan(atr[i]):
            if c[i]>hh[i] and sma[i]>sma[i-1]:
                bar=df.iloc[i]
                if not allowed(sym,bar):
                    rejects['unlock' if sym not in UNLOCK_PASS else 'universe']+=1; continue
                if day_realized<=-day_loss*day_start_eq: rejects['day_loss']+=1; continue
                s_stop=c[i]-atr_mult*atr[i]; s_tgt=c[i]+rmult*(c[i]-s_stop)
                pending=(s_stop,s_tgt)
    eq=pd.Series(equity_marks,index=idx)
    daily=eq.resample('1D').last().pct_change().dropna()
    return daily, trades, rejects, eq
