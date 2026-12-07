"""Independent monetary/temporal audit of the published study + real authenticated office API.
Standard library only, temporary database/process, all exchange/AI workers disabled.
"""
import base64
import hashlib
import hmac
import importlib.util
import json
import os
import pathlib
import secrets
import socket
import subprocess
import tempfile
import time
import urllib.error
from decimal import Decimal, ROUND_HALF_EVEN

ROOT = pathlib.Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('quant_acceptance', ROOT / 'scripts/verify-quant.py')
quant = importlib.util.module_from_spec(spec); spec.loader.exec_module(quant)
MONEY = Decimal('.000000000001')


def money(value): return value.quantize(MONEY, rounding=ROUND_HALF_EVEN)


def audit():
    path = ROOT / 'docs/quant/research-report.json'; raw = path.read_bytes()
    digest = hashlib.sha256(raw).hexdigest().upper()
    assert digest == path.with_suffix('.sha256').read_text().strip()
    study = json.loads(raw, parse_float=Decimal)
    assert not study['RealMoneyEnabled'] and study['Dataset']['Count'] == 35063
    for strategy in study['Strategies']:
        cash, fees = Decimal(10000), Decimal(0)
        for trade in strategy['Trades']:
            assert trade['EntryCapital'] == cash and trade['EntryTime'] <= trade['ExitTime']
            buy = money(trade['EntryPrice'] * trade['Quantity']); sell = money(trade['ExitPrice'] * trade['Quantity'])
            commission = money(buy * Decimal('.001')) + money(sell * Decimal('.001'))
            pnl = money(sell - buy - commission)
            assert commission == trade['Fees'] and pnl == trade['NetPnl']
            cash += pnl; fees += commission
        assert cash == strategy['Complete']['FinalCash'] and fees == strategy['Complete']['Fees']
        folds = strategy['Folds']; assert len(folds) == 12 and sum(f['Holdout'] for f in folds) == 1 and folds[-1]['Holdout']
        for i, fold in enumerate(folds):
            assert fold['TrainThrough'] < fold['TestFrom'] <= fold['TestThrough']
            if i: assert folds[i - 1]['TestThrough'] < fold['TestFrom']
            local = [t for t in strategy['Trades'] if fold['TestFrom'] <= t['EntryTime'] <= t['ExitTime'] <= fold['TestThrough']]
            assert len(local) == fold['Test']['ClosedTrades']
            assert all(t['EntryTime'] >= fold['TestFrom'] + 3_600_000 for t in local)
            assert fold['Test']['InitialCash'] + sum(t['NetPnl'] for t in local) == fold['Test']['FinalCash']
        center = next(s for s in strategy['Sensitivity'] if s['FactorA'] == s['FactorB'] == 1)
        assert center['Metrics'] == strategy['Development']
        for boot in strategy['Bootstrap']:
            assert boot['Paths'] == 5000 and boot['Seed'] == study['Seed']
            assert sum(b['Count'] for b in boot['DrawdownHistogram']) == 5000
        assert strategy['Verdict'] == 'Rejected' and any(c['State'] == 'Failed' for c in strategy['Checks'])
    return digest


def main():
    digest = audit()
    with tempfile.TemporaryDirectory(prefix='cryptodash-office-') as folder:
        folder = pathlib.Path(folder)
        with socket.socket() as sock: sock.bind(('127.0.0.1', 0)); port = sock.getsockname()[1]
        base = f'http://127.0.0.1:{port}/api/v1'; password = secrets.token_urlsafe(24)
        env = {**os.environ, 'ASPNETCORE_ENVIRONMENT': 'Development', 'ASPNETCORE_URLS': base.removesuffix('/api/v1'),
               'Jobs__Enabled': 'false', 'OfficeAgents__Enabled': 'false', 'PaperTrading__Enabled': 'false', 'BinanceSpotTestnet__Enabled': 'false',
               'Anthropic__ApiKey': '', 'Jwt__Key': secrets.token_hex(32), 'Seed__UserEmail': 'office-acceptance@quant.local',
               'Seed__UserPassword': password, 'Database__Provider': 'Sqlite', 'ConnectionStrings__Default': f'Data Source={folder}/office.db'}
        with open(folder / 'api.log', 'w', encoding='utf-8') as log:
            process = subprocess.Popen(['dotnet', str(ROOT / 'src/CryptoDash.Api/bin/Debug/net8.0/CryptoDash.Api.dll')], cwd=ROOT / 'src/CryptoDash.Api', env=env, stdout=log, stderr=log,
                                       creationflags=subprocess.CREATE_NO_WINDOW if os.name == 'nt' else 0)
            try:
                for _ in range(150):
                    if process.poll() is not None: raise AssertionError('API failed to start')
                    try: quant.request(base, '/health'); break
                    except (urllib.error.URLError, OSError): time.sleep(.2)
                token = quant.request(base, '/auth/login', data={'email': env['Seed__UserEmail'], 'password': password})['token']
                for route in ['/trading/research', '/trading/office', '/trading/office/agents']:
                    try: quant.request(base, route); raise AssertionError('Anonymous accepted')
                    except urllib.error.HTTPError as error: assert error.code == 401
                research = quant.request(base, '/trading/research', token)
                assert research['protocolVersion'] == 'research-v1.1' and not research['realMoneyEnabled']
                empty = quant.request(base, '/trading/office', token)
                crew = quant.request(base, '/trading/office/agents', token)
                assert len(crew['robots']) == 18 and crew['state'] == 'Disabled' and crew['calls'] == 0
                assert len(empty['floors']) == 16 and not empty['wallets'] and not empty['trail']
                assert empty['generativeAiCalls'] == 0 and empty['researchSha256'] == digest
                created = quant.request(base, '/trading/wallets', token, {})
                wallet = created['summary']['walletId']; route = '/trading/wallets/' + wallet
                crew = quant.request(base, '/trading/office/agents', token)
                assert len(crew['robots']) == 19
                assert next(r for r in crew['robots'] if r.get('desk'))['desk']['walletId'] == wallet
                replay = quant.request(base, route + '/replay', token, {'events': 60})
                quant.request(base, route + '/pause', token, {'paused': True})
                office = quant.request(base, '/trading/office?walletId=' + wallet, token)
                assert office['selectedWalletId'] == wallet and office['correlationId'] in [d['correlationId'] for d in replay['decisions']]
                assert next(f for f in office['floors'] if f['number'] == 10)['state'] == 'Paused'
                assert len(office['trail']) == 5 and not office['realMoneyEnabled']
                encode = lambda obj: base64.urlsafe_b64encode(json.dumps(obj, separators=(',', ':')).encode()).decode().rstrip('=')
                header, payload = encode({'alg': 'HS256', 'typ': 'JWT'}), encode({'iss': 'cryptodash', 'aud': 'cryptodash', 'sub': '2', 'jti': 'office-other-user', 'exp': int(time.time()) + 300})
                signature = base64.urlsafe_b64encode(hmac.new(env['Jwt__Key'].encode(), f'{header}.{payload}'.encode(), hashlib.sha256).digest()).decode().rstrip('=')
                other = f'{header}.{payload}.{signature}'
                try: quant.request(base, '/trading/office?walletId=' + wallet, other); raise AssertionError('Cross-user wallet accepted')
                except urllib.error.HTTPError as error: assert error.code == 404
                try: quant.request(base, '/trading/office/agents?walletId=' + wallet, other); raise AssertionError('Cross-user agents accepted')
                except urllib.error.HTTPError as error: assert error.code == 404
                try: quant.request(base, '/trading/office/agents/meetings', other, {'walletId': wallet}); raise AssertionError('Cross-user meeting accepted')
                except urllib.error.HTTPError as error: assert error.code == 404
                private = quant.request(base, '/trading/office', other); assert not private['wallets'] and not private['trail']
                report = {'source': 'independent-Decimal-and-authenticated-HTTP', 'reportSha256': digest, 'independentTradeLedger': 'passed',
                          'windowSeparation': 'passed', 'bootstrapPaths': 'passed', 'publishedRejections': 'preserved', 'officeFloors': 16,
                          'actualDecisionTrail': 'passed', 'pauseReflected': 'passed', 'ownerIsolation': 'passed', 'anonymous': 401,
                          'generativeAiCalls': 0, 'realMoneyEnabled': False}
                print(json.dumps(report, indent=2))
                if os.getenv('OFFICE_VERIFICATION_OUTPUT'): pathlib.Path(os.environ['OFFICE_VERIFICATION_OUTPUT']).write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
            except Exception:
                log.flush(); print((folder / 'api.log').read_text(encoding='utf-8', errors='replace')[-5000:]); raise
            finally:
                process.terminate()
                try: process.wait(timeout=10)
                except subprocess.TimeoutExpired: process.kill(); process.wait(timeout=5)


if __name__ == '__main__': main()
