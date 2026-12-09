import sys; import os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from engine import *
def rsi(c,n):
    d=c.diff(); up=d.clip(lower=0).ewm(alpha=1/n,adjust=False).mean(); dn=(-d.clip(upper=0)).ewm(alpha=1/n,adjust=False).mean()
    return 100-100/(1+up/dn)
def statemachine(enter,exit_):
    p=np.zeros(len(enter)); s=0
    for i,(a,b) in enumerate(zip(enter.values,exit_.values)):
        if s==0 and a: s=1
        elif s==1 and b: s=0
        p[i]=s
    return pd.Series(p,index=enter.index)
_breadth=None
def breadth():
    global _breadth
    if _breadth is None:
        cols={}
        for s in ALL:
            d=load(s,'1d'); sma=d.c.rolling(200).mean(); cols[s]=(d.c>sma).where(sma.notna())
        _breadth=pd.DataFrame(cols).mean(axis=1,skipna=True)
    return _breadth
def variants(d):
    c=d.c; V={}
    for n in [50,100,150,200]: V[('trend_sma',f'SMA{n}')]=(c>c.rolling(n).mean()).astype(float)
    for f,s in [(20,100),(50,200)]: V[('trend_sma',f'X{f}/{s}')]=(c.rolling(f).mean()>c.rolling(s).mean()).astype(float)
    for L in [30,60,90,180]: V[('tsmom',f'L{L}')]=(c/c.shift(L)>1).astype(float)
    for N,M in [(20,10),(55,20),(100,50)]:
        V[('donchian',f'{N}/{M}')]=statemachine(c>d.h.rolling(N).max().shift(1), c<d.l.rolling(M).min().shift(1))
    r2=rsi(c,2); s200=c.rolling(200).mean(); s5=c.rolling(5).mean()
    for th in [5,10,20]: V[('meanrev',f'RSI2<{th}')]=statemachine((r2<th)&(c>s200), c>s5)
    b=breadth().reindex(d.index)
    for th in [0.4,0.5,0.6]: V[('regime',f'SMA200&breadth>{th}')]=((c>s200)&(b>th)).astype(float)
    return V
def apply_unlock(sym,pos):  # fail-closed Unlock Watch role
    return pos if sym in UNLOCK_PASS else pos*0
