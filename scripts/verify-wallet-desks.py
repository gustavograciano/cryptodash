"""Isolated HTTP acceptance: owner-scoped wallet robots, books, limits and restart.
--serve keeps only the test host alive briefly for browser QA; paid AI stays disabled.
"""
import argparse
import base64
import hashlib
import hmac
import importlib.util
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import tempfile
import time
import urllib.error

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('quant', ROOT / 'scripts/verify-quant.py')
quant = importlib.util.module_from_spec(spec); spec.loader.exec_module(quant)


def main():
    parser = argparse.ArgumentParser(); parser.add_argument('--serve', action='store_true'); args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix='cryptodash-wallet-desks-') as temp:
        folder = Path(temp)
        with socket.socket() as sock: sock.bind(('127.0.0.1', 0)); port = sock.getsockname()[1]
        base = f'http://127.0.0.1:{port}/api/v1'
        env = {**os.environ, 'ASPNETCORE_ENVIRONMENT': 'Development', 'ASPNETCORE_URLS': f'http://127.0.0.1:{port}',
            'Jobs__Enabled': 'false', 'OfficeAgents__Enabled': 'false', 'OfficeAgents__ApiKey': '', 'OfficeAgents__AutoMeetings': 'false',
            'OfficeAgents__DailyBudgetUsd': '0', 'Anthropic__ApiKey': '', 'PaperTrading__Enabled': 'false',
            'BinanceSpotTestnet__Enabled': 'false', 'BinanceSpotTestnet__LiveEnabled': 'false',
            'Database__Provider': 'Sqlite', 'ConnectionStrings__Default': f'Data Source={folder}/desks.db',
            'Seed__UserEmail': 'desks-acceptance@quant.local', 'Seed__UserPassword': 'DeskPreview@2026',
            'Jwt__Key': secrets.token_hex(32), 'Cors__Origins__2': 'http://127.0.0.1:5174'}
        with (folder / 'api.log').open('a', encoding='utf-8') as log:
            def start():
                process = subprocess.Popen(['dotnet', str(ROOT / 'src/CryptoDash.Api/bin/Debug/net8.0/CryptoDash.Api.dll')],
                    cwd=ROOT / 'src/CryptoDash.Api', env=env, stdout=log, stderr=log,
                    creationflags=subprocess.CREATE_NO_WINDOW if os.name == 'nt' else 0)
                for _ in range(150):
                    if process.poll() is not None: raise AssertionError('Test API failed to start')
                    try: quant.request(base, '/health'); return process
                    except (OSError, urllib.error.URLError): time.sleep(.2)
                process.terminate(); raise AssertionError('Test API timeout')

            process = start()
            try:
                token = quant.request(base, '/auth/login', data={'email': env['Seed__UserEmail'], 'password': env['Seed__UserPassword']})['token']
                get = lambda path: quant.request(base, path, token)
                post = lambda path, data: quant.request(base, path, token, data)
                assert not [r for r in get('/trading/office/agents')['robots'] if r.get('desk')]
                wallets = []
                for i in range(8):
                    d = post('/trading/wallets', {'parameters': {'initialCash': 10000 + i * 1000, 'fastPeriod': 2 + i, 'slowPeriod': 20,
                        'maxExposureFraction': round(.1 + i * .02, 4), 'stopFraction': round(.01 + i * .005, 4)}})
                    wallets.append(d['summary']['walletId'])
                    if i == 0:
                        sibling = post('/trading/wallets', {'accountId': d['summary']['accountId'], 'strategyVersion': 'mean-reversion-v1'})['summary']['walletId']
                post('/trading/wallets/' + wallets[0] + '/replay', {'events': 120})
                post('/trading/wallets/' + wallets[0] + '/pause', {'paused': True})
                route = '/trading/office/agents?walletId=' + wallets[0]
                crew = get(route); bots = [r for r in crew['robots'] if r.get('desk')]
                assert len(bots) == 9 and len({r['id'] for r in bots}) == 9
                assert crew['calls'] == 0 and crew['spentUsd'] == 0
                for r in bots:
                    d = r['desk']; book = get('/trading/wallets/' + d['walletId'])
                    assert r['id'] == 'wallet-' + d['walletId'].replace('-', '')
                    assert d['parameters'] == book['parameters'] and d['parameterVersion'] == book['parameterVersion']
                    assert d['equity'] == book['summary']['equity'] and d['fees'] == book['summary']['fees']
                    assert d['freeCash'] == book['freeCash'] and d['remainingExposure'] == book['remainingExposure']
                assert next(r for r in bots if r['walletId'] == sibling)['state'] == 'Paused'
                assert not next(r for r in bots if r['walletId'] == wallets[1])['desk']['accountPaused']
                encode = lambda obj: base64.urlsafe_b64encode(json.dumps(obj, separators=(',', ':')).encode()).decode().rstrip('=')
                header = encode({'alg': 'HS256', 'typ': 'JWT'})
                payload = encode({'iss': 'cryptodash', 'aud': 'cryptodash', 'sub': '2', 'jti': 'other-owner', 'exp': int(time.time()) + 600})
                signature = base64.urlsafe_b64encode(hmac.new(env['Jwt__Key'].encode(), f'{header}.{payload}'.encode(), hashlib.sha256).digest()).decode().rstrip('=')
                other = f'{header}.{payload}.{signature}'
                assert not [r for r in quant.request(base, '/trading/office/agents', other)['robots'] if r.get('desk')]
                try: quant.request(base, route, other); raise AssertionError('Foreign wallet accepted')
                except urllib.error.HTTPError as error: assert error.code == 404
                process.terminate(); process.wait(timeout=15); process = start()
                assert get(route)['robots'] == crew['robots']
                assert not get('/trading/office')['realMoneyEnabled']
                report = {'source': 'isolated-authenticated-HTTP', 'walletRobots': 9, 'sameStrategyWallets': 8,
                    'parametersAndBooks': 'passed', 'sharedAccountPause': 'passed', 'otherAccountIndependent': 'passed',
                    'ownerIsolation': 'passed', 'restartIdentityAndResults': 'passed', 'paidGenerations': 0, 'realMoneyEnabled': False}
                print(json.dumps(report, indent=2), flush=True)
                if os.getenv('OFFICE_DESKS_OUTPUT'): Path(os.environ['OFFICE_DESKS_OUTPUT']).write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
                if args.serve:
                    cache = ROOT / '.cache'; cache.mkdir(exist_ok=True); stop = cache / 'office-desks-stop'
                    stop.unlink(missing_ok=True)
                    (cache / 'office-desks-browser.json').write_text(json.dumps({'base': base, 'wallet': wallets[0],
                        'email': env['Seed__UserEmail'], 'password': env['Seed__UserPassword']}), encoding='utf-8')
                    print('Isolated browser API ready; create .cache/office-desks-stop to finish.', flush=True)
                    until = time.monotonic() + 900
                    while time.monotonic() < until and not stop.exists(): time.sleep(1)
            finally:
                process.terminate()
                try: process.wait(timeout=15)
                except subprocess.TimeoutExpired: process.kill(); process.wait(timeout=5)


if __name__ == '__main__': main()
