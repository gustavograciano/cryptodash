"""Read-only accounting. No key, network, order, cancellation or balance mutation."""
import argparse,json,sqlite3,time,hashlib,os
from pathlib import Path
from decimal import Decimal,ROUND_HALF_EVEN
D=lambda x:Decimal(str(x))
def money(x):return str(D(x).quantize(Decimal('.01'),rounding=ROUND_HALF_EVEN))
def connect(path):
    c=sqlite3.connect(path.resolve().as_uri()+'?mode=ro',uri=True);c.row_factory=sqlite3.Row;c.execute('pragma query_only=1');return c
def wallet_report(db,shared,wallet,source,end,fx):
    s=db.execute('SELECT * FROM ai_paper_scenarios WHERE UPPER(wallet_id)=UPPER(?)',(wallet,)).fetchone()
    if s is None or s['ends_at']!=end:raise ValueError('Frozen scenario/deadline mismatch: '+wallet)
    freeze=db.execute('SELECT * FROM ai_paper_extensions WHERE UPPER(wallet_id)=UPPER(?)',(wallet,)).fetchone()
    if freeze is None or hashlib.sha256(freeze['rules_json'].encode()).hexdigest().upper()!=freeze['rules_hash'].upper():raise ValueError('Freeze hash mismatch')
    runtime=json.loads(json.loads(freeze['rules_json'])['runtime'])
    if any(runtime.get(k) is not False for k in ['realMoneyEnabled','testnetEnabled','liveEnabled']):raise ValueError('Frozen safety flags mismatch')
    fills=db.execute('SELECT f.* FROM trading_fills f JOIN trading_orders o ON f.OrderId=o.Id JOIN trading_decisions d ON o.DecisionId=d.Id WHERE UPPER(d.WalletId)=UPPER(?) AND f.Time<=?',(wallet,s['last_mark_at'])).fetchall()
    if source=='local':
        calls=db.execute('SELECT c.* FROM office_agent_calls c JOIN office_agent_runs r ON c.run_id=r.id WHERE UPPER(r.wallet_id)=UPPER(?) AND c.created_at>=? AND c.created_at<=?',(wallet,s['started_at'],end)).fetchall()
    else:
        calls=shared.execute('SELECT * FROM parallel_agent_reservations WHERE UPPER(wallet_id)=UPPER(?) AND created_at>=? AND created_at<=?',(wallet,s['started_at'],end)).fetchall()
    known=sum((D(c['actual_micros']) for c in calls),D(0))/1000000
    uncertain=sum((max(D(0),D(c['reserved_micros'])-D(c['actual_micros'])) for c in calls if c['state'] in ['Reserved','Sent','Unknown']),D(0))/1000000
    trading=D(s['last_equity_brl'])-D(s['initial_btc_brl'])-D(s['initial_cash_brl'])
    realized=sum(D(f['RealizedPnl']) for f in fills)
    held=D(s['seed_quantity'])*D(s['last_price_brl'])-D(s['initial_btc_brl'])
    baseline=json.loads(freeze['baseline_json']);baseline={k.lower():v for k,v in baseline.items()}
    after=[c for c in calls if c['created_at']>=freeze['frozen_at']]
    phase_ai=sum((D(c['actual_micros']) for c in after),D(0))/1000000
    phase_unknown=sum((max(D(0),D(c['reserved_micros'])-D(c['actual_micros'])) for c in after if c['state'] in ['Reserved','Sent','Unknown']),D(0))/1000000
    phase_trading=D(s['last_equity_brl'])-D(baseline['equitybrl'])
    phase_realized=realized-D(baseline['realizedbrl'])
    phase_hold=D(baseline['quantity'])*(D(s['last_price_brl'])-D(baseline['pricebrl']))
    # Final is marked, not liquidated: distinguish unrealized BTC, remaining orders and uncertain API charges.
    pending=db.execute("SELECT COUNT(*) FROM trading_orders o JOIN trading_decisions d ON o.DecisionId=d.Id WHERE UPPER(d.WalletId)=UPPER(?) AND o.Status='Pending'",(wallet,)).fetchone()[0]
    return {'wallet':wallet,'rulesHash':freeze['rules_hash'],'markAt':s['last_mark_at'],'markAgeAtDeadlineMs':end-s['last_mark_at'],
        'markAfterDeadline':s['last_mark_at']>end,'pendingOrdersPreserved':pending,'fillCount':len(fills),
        'buys':sum(f['AssetDelta'] is not None and D(f['AssetDelta'])>0 for f in fills),'sells':sum(D(f['AssetDelta'])<0 for f in fills),
        'lifetime':{'tradingBrl':money(trading),'realizedBrl':money(realized),'unrealizedBrl':money(trading-realized),'initialBtcChangeBrl':money(held),
        'incrementalTradingBrl':money(trading-held),'feesAlreadyDeductedBrl':money(sum(D(f['Commission']) for f in fills)),
        'aiUsd':str(known),'uncertainAiUsd':str(uncertain),'netBrl':money(trading-known*fx),'conservativeNetBrl':money(trading-(known+uncertain)*fx)},
        'frozenPhase':{'frozenAt':freeze['frozen_at'],'tradingBrl':money(phase_trading),'realizedBrl':money(phase_realized),'holdChangeBrl':money(phase_hold),
        'incrementalTradingBrl':money(phase_trading-phase_hold),'aiUsd':str(phase_ai),'uncertainAiUsd':str(phase_unknown),'conservativeNetBrl':money(phase_trading-(phase_ai+phase_unknown)*fx)}}
def collect(config,backup,now):
    phases=[]
    with connect(backup/'cryptodash-office-demo-runtime.db') as shared:
        for p in config['phases']:
            with connect(backup/p['database']) as db:
                phases.append({'id':p['id'],'wallets':[wallet_report(db,shared,w,p['costSource'],config['deadlineEpochMs'],D(config['fxUsdBrl'])) for w in p['wallets']]})
    return {'readAt':now,'deadline':config['deadlineEpochMs'],'state':'FINAL_MARKED' if now>=config['deadlineEpochMs'] else 'PROVISIONAL',
        'realMoneyEnabled':False,'globalDailyBudgetUsd':10,'fxUsdBrl':config['fxUsdBrl'],'fxDate':config['fxDate'],
        'limitation':'Última marca disponível, sem liquidação forçada; custos desconhecidos continuam reservados. Não misturar lifetime com a fase congelada.', 'phases':phases}
def main():
    p=argparse.ArgumentParser();p.add_argument('--backup',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--final',action='store_true');a=p.parse_args()
    cfg=json.loads((Path(__file__).parent/'deadline.json').read_text());now=int(time.time()*1000)
    if a.final and now<cfg['deadlineEpochMs']:raise ValueError('Cannot write final before frozen deadline')
    result=collect(cfg,a.backup,now)
    # Exclusive output: never overwrite the first final observation.
    temporary=a.output.with_suffix('.tmp')
    with temporary.open('w',encoding='utf-8') as f:
        json.dump(result,f,indent=2);f.write('\n');f.flush();os.fsync(f.fileno())
    os.link(temporary,a.output);temporary.unlink()
    a.output.with_suffix('.sha256').write_text(hashlib.sha256(a.output.read_bytes()).hexdigest()+'\n')
    print(json.dumps({'state':result['state'],'output':str(a.output),'phases':len(result['phases'])}))
if __name__=='__main__':main()
