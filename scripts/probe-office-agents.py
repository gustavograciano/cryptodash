"""Explicit opt-in paid acceptance of a loopback-only virtual demo, never run by CI.
No provider keys are read here. The backend owns credentials and durable cost limits.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import time
import urllib.parse
import urllib.request


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--base', default='http://127.0.0.1:5080/api/v1')
    parser.add_argument('--allow-paid', action='store_true')
    parser.add_argument('--learning', action='store_true')
    parser.add_argument('--wallet')
    parser.add_argument('--output', default='docs/quant/office-specialists-live-verification.json')
    args = parser.parse_args()
    if not args.allow_paid: parser.error('Explicit --allow-paid required; this probe may consume configured Anthropic credits.')
    target = urllib.parse.urlsplit(args.base)
    if target.hostname not in ['127.0.0.1', 'localhost'] or target.scheme != 'http': parser.error('Only the isolated loopback demo is supported.')

    def request(path, token=None, data=None):
        headers = {'Content-Type': 'application/json'}
        if token: headers['Authorization'] = 'Bearer ' + token
        req = urllib.request.Request(args.base + path, headers=headers, data=None if data is None else json.dumps(data).encode())
        with urllib.request.urlopen(req, timeout=25) as response: return json.load(response)

    token = request('/auth/login', data={'email': os.getenv('OFFICE_DEMO_EMAIL', 'demo@quant.local'), 'password': os.getenv('OFFICE_DEMO_PASSWORD', 'QuantDemo@2026')})['token']
    crew = request('/trading/office/agents', token)
    assert crew['state'] == 'Ready' and crew['dailyBudgetUsd'] == 5
    office = request('/trading/office', token); assert not office['realMoneyEnabled']
    wallet = args.wallet or next(w for w in request('/trading/wallets', token) if w['environment'] == 'Replay' and w['strategyVersion'] == 'trend-sma-v1')['walletId']
    path = '/trading/wallets/' + wallet
    before = request(path, token)
    assert before['summary']['environment'] == 'Replay' and len(before['dataset']['candles']) == 744
    run = request('/trading/office/agents/meetings', token, {'walletId': wallet})
    assert request('/trading/office/agents/meetings', token, {'walletId': wallet})['id'] == run['id']
    print('Meeting obtained; USD 5/day cap confirmed; duplicate reused same run.', flush=True)
    last = None
    for _ in range(150):
        crew = request('/trading/office/agents?walletId=' + wallet, token)
        current = next(r for r in crew['runs'] if r['id'] == run['id'])
        status = (current['state'], current['activeAgentId'])
        if status != last: print('Meeting:', status, flush=True); last = status
        if current['state'] not in ['Queued', 'Running']: break
        time.sleep(2)
    else: raise RuntimeError('Meeting timeout; inspect persisted state. Never repeat generation blindly.')
    assert current['state'] == 'Completed', current['state']
    turns = [t for t in current['turns'] if t['source'] in ['Anthropic', 'AnthropicConsultation']]
    questions = [t for t in turns if t['source'] == 'AnthropicConsultation']
    assert 11 <= len(turns) <= 13 and 1 <= len(questions) <= 2 and all(t.get('reasonCode') and len(t['text']) <= 640 for t in turns)
    for question in questions:
        chain = [t for t in turns if t.get('consultationId') == question['consultationId']]
        assert len(chain) == 3 and chain[1]['agentId'] == question['recipientId'] and chain[1]['recipientId'] == question['agentId']
        assert chain[2]['agentId'] == question['agentId'] and chain[0]['sequence'] < chain[1]['sequence'] < chain[2]['sequence']
    news_ids = {i['id'] for i in current['knowledge']['items']}
    assert all(set(t.get('evidenceIds') or []) <= news_ids for t in turns)
    learning = {}
    if args.learning:
        opinions = [t for t in turns if t['source'] == 'Anthropic']
        assert all(t.get('analysis') for t in opinions)
        assert len({t['analysis']['hypothesis'] for t in opinions}) >= 4
        memories = {}
        for agent in sorted({t['agentId'] for t in opinions}):
            rows = request('/trading/office/agents/memory?agentId=' + agent, token)
            assert rows and all(row['agentId'] == agent for row in rows)
            assert all(row['state'] == 'ReplayNotScored' and row['marketReturnPct'] is None for row in rows if row['walletId'] == wallet)
            memories[agent] = len(rows)
        learning = {'ownAnalyses': len(opinions), 'specialistsWithMemory': len(memories), 'memoryCasesCited': sum(len(t['analysis']['memoryIds']) for t in opinions),
            'replayNotScored': True, 'modelWeightsChanged': False, 'actualProspectiveResultsAvailable': False}
    assert request(path, token) == before
    assert 0 < crew['spentUsd'] <= 5 and crew['reservedUsd'] == 0
    evidence = {'provider': 'Anthropic first-party API', 'model': crew['model'], 'protocol': 'analysis-v1' if args.learning else 'specialists-v2',
        'source': 'local-demo-authenticated-HTTP', 'meeting': 'Completed', 'actualGenerations': len(turns), 'specialistConsultations': len(questions),
        'publicNewsSources': [{k: v for k, v in source.items() if k in ['id', 'state', 'checkedAt', 'availableItems']} for source in current['knowledge']['sources']],
        'inputTokens': sum(t['inputTokens'] for t in turns), 'outputTokens': sum(t['outputTokens'] for t in turns),
        'recordedCostUsd': sum(t['costUsd'] for t in turns), 'authorizedDailyCapUsd': 5, 'reservationAfterCompletionUsd': crew['reservedUsd'],
        'duplicateMeetingReused': True, 'questionAnswerContinuation': 'passed', 'newsReferencesValidated': True, 'replayBookUnchanged': True, 'evidenceCodesValidated': True,
        'executionGate': current['executionGate'], 'realMoneyEnabled': False,
        **learning, 'transcriptSha256': hashlib.sha256(json.dumps(turns, sort_keys=True).encode()).hexdigest().upper()}
    Path(args.output).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(evidence, indent=2))


if __name__ == '__main__': main()
