"""Read-only local paper evidence. Does not start scenarios, submit meetings or orders.
Uses the public local demo login; never reads API keys or stores access tokens.
"""
import argparse
import json
from pathlib import Path
import urllib.error
import urllib.parse
import urllib.request

parser = argparse.ArgumentParser()
parser.add_argument('--base', default='http://127.0.0.1:5080/api/v1')
parser.add_argument('--output', default='docs/quant/ai-paper-live-verification.json')
args = parser.parse_args()
assert urllib.parse.urlsplit(args.base).hostname in ('127.0.0.1', 'localhost')

def request(path, token=None, data=None):
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    req = urllib.request.Request(args.base + path, headers=headers, data=None if data is None else json.dumps(data).encode())
    with urllib.request.urlopen(req, timeout=30) as response:
        return json.load(response)

token = request('/auth/login', data={'email': 'demo@quant.local', 'password': 'QuantDemo@2026'})['token']
report = request('/trading/ai-paper', token)
assert report is not None, 'No scenario activated. This verifier never creates one.'
s, w = report['scenario'], report['wallet']
crew = request('/trading/office/agents?walletId=' + s['walletId'], token)
fills = [f for d in w['decisions'] for o in d['orders'] for f in o['fills']]
assert report['realMoneyEnabled'] is False and crew['dailyBudgetUsd'] <= 10
assert crew['spentUsd'] + crew['reservedUsd'] <= crew['dailyBudgetUsd']
assert w['summary']['symbol'] == 'BTCBRL' and w['dataset']['quoteAsset'] == 'BRL'
assert w['reconciled'] and all(f['commissionAsset'] == 'BRL' for f in fills)
assert all(f['time'] > s['startedAt'] for f in fills)
assert abs(s['seedPrice'] * s['seedQuantity'] - 500) < 0.000001
a = report['attribution']
assert abs(a['tradingResultBrl'] - (s['lastEquityBrl'] - 1500)) < 0.000001
assert abs(a['realizedBrl'] + a['unrealizedBrl'] - a['tradingResultBrl']) < 0.000001
assert abs(report['resultBrl'] - (a['tradingResultBrl'] - a['aiCostBrl'] - a['uncertainAiCostBrl'])) < 0.000001
assert abs(report['differenceFromHoldBrl'] - (s['lastEquityBrl'] - report['holdBenchmarkBrl'] - a['aiCostBrl'] - a['uncertainAiCostBrl'])) < 0.000001
assert a['aiCostBrl'] >= 0 and a['uncertainAiCostBrl'] >= 0
assert abs(report['holdBenchmarkBrl'] - (1000 + s['seedQuantity'] * s['lastPriceBrl'])) < 0.000001
try:
    request('/trading/ai-paper')
    raise AssertionError('Anonymous scenario access must fail')
except urllib.error.HTTPError as error:
    assert error.code == 401
latest = crew['runs'][0] if crew['runs'] else None
evidence = {
    'protocol': 'news-memory-paper-v1', 'source': 'authenticated-read-only-loopback',
    'startedAt': s['startedAt'], 'endsAt': s['endsAt'], 'lastMarkAt': s['lastMarkAt'],
    'openingEquityBrl': 1500, 'initialBtcValueBrl': 500, 'initialCashBrl': 1000,
    'seedPriceBrl': s['seedPrice'], 'seedQuantityBtc': s['seedQuantity'],
    'markState': report['markState'], 'feedState': w['paper']['state'],
    'equityBrl': s['lastEquityBrl'], 'partialResultBrl': report['resultBrl'],
    'holdBenchmarkBrl': report['holdBenchmarkBrl'], 'differenceFromHoldBrl': report['differenceFromHoldBrl'],
    'fills': len(fills), 'intents': len(report['decisions']), 'reconciled': True,
    'latestMeetingState': latest['state'] if latest else None,
    'latestMeetingCostUsd': sum(t['costUsd'] for t in latest['turns']) if latest else 0,
    'latestAcceptedAnalyses': sum(t['source'] == 'Anthropic' and bool(t.get('analysis')) for t in latest['turns']) if latest else 0,
    'latestMemoryReferences': sum(len(t['analysis']['memoryIds']) for t in latest['turns'] if t['source'] == 'Anthropic' and t.get('analysis')) if latest else 0,
    'latestNewsReferences': sum(len(t['analysis']['evidence']) for t in latest['turns'] if t['source'] == 'Anthropic' and t.get('analysis')) if latest else 0,
    'latestApplicationState': report['decisions'][0]['state'] if report['decisions'] else None,
    'feesBrl': w['summary']['fees'], 'realizedPnlBrl': w['summary']['realizedPnl'],
    'unrealizedPnlBrl': w['unrealizedPnl'],
    'latestProposal': next((t['paperProposal']['action'] for t in reversed(latest['turns']) if t.get('paperProposal') and t['agentId'] == 'orion' and t['recipientId'] == 'bolt'), None) if latest else None,
    'technicalInterval': (crew.get('technical') or {}).get('interval'), 'autoEvaluation': crew.get('autoEvaluation'),
    'dailyBudgetUsd': crew['dailyBudgetUsd'], 'spentUsd': crew['spentUsd'], 'reservedUsd': crew['reservedUsd'],
    'anonymous': 401, 'realMoneyEnabled': False, 'fullDayCompleted': report['ended'],
    'interpretation': 'Prospective partial paper observation, not backtest or evidence of profitability.'
}
Path(args.output).parent.mkdir(parents=True, exist_ok=True)
Path(args.output).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
print(json.dumps(evidence, indent=2))
