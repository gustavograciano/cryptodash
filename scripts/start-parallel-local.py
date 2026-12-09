"""Start only the isolated parallel paper API. Secrets stay in the existing local backup.
The frozen API is never stopped, copied, migrated or reconfigured by this launcher.
"""
import argparse
import json
import os
from pathlib import Path
import re
import socket
import subprocess
import uuid

parser = argparse.ArgumentParser()
parser.add_argument('--runtime-root', required=True)
parser.add_argument('--commit', required=True)
parser.add_argument('--parent-wallet', required=True)
parser.add_argument('--protocol', choices=['nova-lyra-split-v1', 'nova-lyra-split-v2'], default='nova-lyra-split-v1')
args = parser.parse_args()
v2 = args.protocol == 'nova-lyra-split-v2'
port = 5082 if v2 else 5081
web_port = 8089 if v2 else 8088
page = 'signal-financial' if v2 else 'parallel'
root = Path(args.runtime_root).resolve()
if v2 and root.name.lower() in {'interactive-office', 'parallel-strategies'}:
    raise RuntimeError('v2 requires its own published runtime directory')
parent_wallet = str(uuid.UUID(args.parent_wallet))
if not re.fullmatch(r'[0-9a-f]{40}', args.commit):
    raise ValueError('Expected published Git commit SHA')
backup = Path.home() / 'backup-config-local'
shared = backup / 'cryptodash-office-demo-runtime.db'
private = backup / ('cryptodash-signal-financial-v2.db' if v2 else 'cryptodash-parallel-nova-lyra.db')
if v2 and private.resolve() in {shared.resolve(), (backup / 'cryptodash-parallel-nova-lyra.db').resolve()}:
    raise RuntimeError('v2 trading DB must be distinct from both frozen experiments')
if not shared.is_file() or shared.resolve() == private.resolve():
    raise RuntimeError('An existing original DB and a distinct parallel DB are required')
with socket.socket() as check:
    check.bind(('127.0.0.1', port))
settings = json.loads((backup / 'cryptodash-office-demo-runtime.json').read_text(encoding='utf-8'))
if settings.get('demoOnly') is not True:
    raise RuntimeError('Expected existing private local paper configuration')
raw = (backup / 'Key-antrhopic-criptoDash.txt').read_bytes()
key_text = raw.decode('utf-16') if raw.startswith((b'\xff\xfe', b'\xfe\xff')) else raw.decode('utf-8-sig')
keys = set(re.findall(r'sk-ant-[A-Za-z0-9_-]+', key_text))
if len(keys) != 1:
    raise RuntimeError('Expected one existing Anthropic key; never print its contents')
env = {**os.environ,
    'ASPNETCORE_ENVIRONMENT': 'Development', 'DOTNET_ENVIRONMENT': 'Development',
    'ASPNETCORE_URLS': f'http://127.0.0.1:{port}', 'Database__Provider': 'Sqlite',
    'ConnectionStrings__Default': f'Data Source={private}', 'Jwt__Key': settings['jwtKey'],
    'Seed__UserEmail': 'demo@quant.local', 'Seed__UserPassword': 'QuantDemo@2026',
    'Jobs__Enabled': 'false', 'Anthropic__ApiKey': '', 'CryptoPanic__ApiKey': '',
    'BinanceSpotTestnet__Enabled': 'false', 'BinanceSpotTestnet__LiveEnabled': 'false',
    'BinanceSpotTestnet__ApiKey': '', 'BinanceSpotTestnet__ApiSecret': '',
    'PaperTrading__Enabled': 'true', 'AiPaper__Enabled': 'true', 'AiPaper__IntradayEnabled': 'true',
    'OfficeAgents__Enabled': 'true', 'OfficeAgents__AutoMeetings': 'true', 'OfficeAgents__DailyBudgetUsd': '10',
    'OfficeAgents__OwnerUserId': '1', 'OfficeAgents__ApiKey': keys.pop(), 'OfficeKnowledge__Enabled': 'true',
    'ParallelPaper__Protocol': args.protocol, 'ParallelPaper__Enabled': 'true', 'ParallelPaper__ParentWalletId': parent_wallet,
    'ParallelPaper__SharedBudgetConnectionString': f'Data Source={shared};Mode=ReadWrite;Default Timeout=15',
    'Cors__Origins__0': 'http://127.0.0.1:8088', 'Cors__Origins__1': 'http://localhost:8088',
    'Cors__Origins__2': 'http://127.0.0.1:8089', 'Cors__Origins__3': 'http://localhost:8089'}
with (root / 'api.log').open('a', encoding='utf-8') as log:
    api = subprocess.Popen(['dotnet', str(root / 'api' / 'CryptoDash.Api.dll')], cwd=root / 'api', env=env,
        stdout=log, stderr=log, creationflags=subprocess.CREATE_NO_WINDOW if os.name == 'nt' else 0)
    (root / 'processes.json').write_text(json.dumps({'apiPid': api.pid, 'launcherPid': os.getpid(), 'commit': args.commit,
        'apiUrl': f'http://127.0.0.1:{port}/api/v1', 'url': f'http://127.0.0.1:{web_port}/trading/{page}', 'protocol': args.protocol,
        'parentWalletId': parent_wallet, 'realMoneyEnabled': False, 'sharedDailyBudgetUsd': 10}), encoding='utf-8')
    api.wait()
