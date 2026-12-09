import json, glob, os, sys
import pandas as pd, numpy as np
SRC = sys.argv[1] if len(sys.argv)>1 else '/tmp/data_src/sk/.klines-cache'
OUT = sys.argv[2] if len(sys.argv)>2 else 'rebuild'; os.makedirs(OUT, exist_ok=True)
rep=[]
for sym in sorted(os.listdir(SRC)):
    for iv in ['1h','1d']:
        rows=[]
        for f in sorted(glob.glob(f'{SRC}/{sym}/{iv}/*.json')):
            d=json.load(open(f))
            rows+=d
        df=pd.DataFrame(rows).iloc[:, :6]; df.columns=['t','o','h','l','c','v']
        df=df.astype(float); df['t']=df['t'].astype('int64')
        # microsecond normalisation
        df.loc[df.t>1e14,'t']//=1000
        n0=len(df); df=df.drop_duplicates('t').sort_values('t')
        df['ts']=pd.to_datetime(df.t,unit='ms',utc=True)
        df=df[df.ts<pd.Timestamp('2026-12-01',tz='UTC')]
        bad=((df.h<df[['o','c','l']].max(axis=1))|(df.l>df[['o','c','h']].min(axis=1))|(df[['o','h','l','c']]<=0).any(axis=1)).sum()
        step=3600_000 if iv=='1h' else 86400_000
        gaps=(df.t.diff().dropna()!=step).sum()
        rep.append((sym,iv,len(df),n0-len(df),int(bad),int(gaps),str(df.ts.iloc[0])[:10],str(df.ts.iloc[-1])[:16]))
        df.set_index('ts')[['o','h','l','c','v']].to_pickle(f'{OUT}/{sym}_{iv}.pkl')
for r in rep: print(r)
