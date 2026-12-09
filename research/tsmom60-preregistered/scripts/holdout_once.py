"""Gated future execution. Selecting criterion B does NOT authorize this command."""
import sys,json,hashlib,datetime,argparse
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import pandas as pd
from model import run,verdict,dsr,validate_daily

ROOT=Path(__file__).resolve().parents[3]
EXPECTED='ec27919ab13a5761ce1c7a708e00de018ff3e490426a3755a5f50bfc616967ed'
PHRASE='AUTORIZO ABERTURA UNICA DO HOLDOUT TSMOM60 CRITERIO B'
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def authorize(approval,freeze):
    if not approval or not approval.is_file():raise PermissionError('Separate written approval is required; holdout not accessed')
    a=json.loads(approval.read_text(encoding='utf-8'))
    if a.get('authorization')!=PHRASE or a.get('approved_by')!='Gustavo' or a.get('acknowledge_legacy_2025_exposure') is not True:
        raise PermissionError('Approval must acknowledge prior 2025 exposure')
    if a.get('protocol_sha256')!=freeze['protocol']['sha256'] or a.get('code_commit')!=freeze['code_commit']:
        raise PermissionError('Approval does not match frozen code/protocol')
    for entry in [freeze['protocol'],*freeze['code'],freeze['trials'],freeze['development_data']]:
        p=(ROOT/entry['path']).resolve()
        if not p.is_relative_to(ROOT.resolve()) or sha(p)!=entry['sha256']:raise PermissionError('Frozen file changed')
    import platform,numpy as np
    env=freeze['environment']
    if (platform.python_version(),np.__version__,pd.__version__)!=(env['python'],env['numpy'],env['pandas']):raise PermissionError('Frozen Python/numpy/pandas versions required')
    trials=json.loads((ROOT/freeze['trials']['path']).read_text(encoding='utf-8'))
    if len(trials)!=158 or len({t['trial_id'] for t in trials})!=158 or float(np.var([t['daily_sharpe'] for t in trials],ddof=0))!=freeze['V_ddof0']:
        raise PermissionError('Frozen N/V trial identity mismatch')

def main():
    parser=argparse.ArgumentParser();parser.add_argument('--approval',type=Path);parser.add_argument('--sealed-root',type=Path,required=True)
    parser.add_argument('--output',type=Path,required=True);args=parser.parse_args()
    # Missing approval is rejected even before opening the freeze manifest or inspecting sealed-root.
    if args.approval is None:raise PermissionError('No written opening approval: holdout remains closed')
    freeze=json.loads((ROOT/'research/tsmom60-preregistered/FREEZE.json').read_text(encoding='utf-8'))
    authorize(args.approval,freeze)
    if args.output.resolve().is_relative_to(args.sealed_root.resolve()):raise ValueError('Output cannot modify the sealed directory')
    args.output.mkdir(parents=True,exist_ok=True)
    claim=Path.home()/'backup-config-local/cryptodash-research/holdout-2025-2026-OPENED-ONCE.json'
    claim.parent.mkdir(parents=True,exist_ok=True)
    started_at=datetime.datetime.now(datetime.timezone.utc).isoformat()
    with claim.open('x',encoding='utf-8') as f:
        json.dump({'utc':started_at,'protocol':freeze['protocol'],'code_commit':freeze['code_commit'],'output':str(args.output.resolve()),'state':'Started'},f)
        f.flush();import os;os.fsync(f.fileno())
    # Single fixed asset. Never glob, enumerate or read any other sealed asset.
    path=args.sealed_root/'data/BTCUSDT_1d.csv.gz'
    state='CANCELADA';result={}
    try:
        if path.is_symlink() or path.parent.is_symlink() or args.sealed_root.is_symlink() or sha(path)!=EXPECTED:raise ValueError('Holdout hash mismatch')
        df=pd.read_csv(path,parse_dates=['ts']).set_index('ts');validate_daily(df)
        expected=pd.date_range('2025-01-01','2026-11-30',tz='UTC')
        if len(df)!=699 or not df.index.equals(expected):raise ValueError('Holdout range/699 contiguous rows mismatch')
        dev=pd.read_csv(ROOT/'research/strategy-study/legacy/data/dev/BTCUSDT_1d.csv.gz',parse_dates=['ts']).set_index('ts')
        if dev.index[-1]>=expected[0]:raise ValueError('Development cutoff mismatch')
        warmup=dev.loc['2024-11-01':'2024-12-31'];validate_daily(warmup)
        if len(warmup)!=61:raise ValueError('61 warmup closes required')
        # From here any failure is a failed official test, never a clean cancellation.
        state='REPROVADA'
        a=run(df,expected[0],expected[-1],warmup=warmup);b=run(df,expected[0],expected[-1],warmup=warmup,benchmark=True)
        result=verdict(a,b);result['DSR_N158']=dsr(a.returns,158,freeze['V_ddof0'])
        result['DSR_disclosure']=f"DSR com o histórico completo de tentativas: {result['DSR_N158']} (limite 0,95)"
        result['full_search_history_survived']=result['DSR_N158']>=.95
        if not result['full_search_history_survived']:result['limitation']='Não sobrevive à correção pelo histórico completo de tentativas; aprovação B, se houver, vale somente como teste confirmatório da hipótese única.'
        result['ledger']=a.checkpoint();result['hold_ledger']=b.checkpoint();state=result['verdict']
    except Exception as error:
        result={'verdict':state,'error':type(error).__name__+': '+str(error)}
        raise
    finally:
        result.update({'verdict':state,'real_money_enabled':False,'protocol_sha256':freeze['protocol']['sha256'],'code_commit':freeze['code_commit']})
        result.update({'started_at_utc':started_at,'completed_at_utc':datetime.datetime.now(datetime.timezone.utc).isoformat(),
            'holdout_sha256_expected':EXPECTED,'development_data':freeze['development_data'],'trials':freeze['trials'],
            'environment':freeze['environment'],'opening_authorization_sha256':sha(args.approval)})
        report=args.output/'official-result.json';report.write_text(json.dumps(result,indent=2,allow_nan=False)+'\n',encoding='utf-8')
        (args.output/'official-result.sha256').write_text(sha(report)+'\n',encoding='utf-8')
        log={'started_at_utc':started_at,'completed_at_utc':result['completed_at_utc'],'verdict':state,'report_sha256':sha(report),'claim':str(claim),'protocol':freeze['protocol']}
        (args.output/'execution-log.json').write_text(json.dumps(log,indent=2)+'\n',encoding='utf-8')

if __name__=='__main__':main()
