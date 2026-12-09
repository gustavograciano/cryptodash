"""Read-only acceptance of the automatically queued Paper analysis; never posts a meeting."""
import argparse
import hashlib
import json
import time
import urllib.parse
import urllib.request
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--base', default='http://127.0.0.1:5080/api/v1')
    parser.add_argument('--output', default='docs/quant/office-learning-live-verification.json')
    args = parser.parse_args()
    assert urllib.parse.urlsplit(args.base).hostname in ['127.0.0.1', 'localhost']

    def request(path, token=None, data=None):
        headers = {'Content-Type': 'application/json'}
        if token:
            headers['Authorization'] = 'Bearer ' + token
        req = urllib.request.Request(args.base + path, headers=headers, data=None if data is None else json.dumps(data).encode())
        with urllib.request.urlopen(req, timeout=20) as response:
            return json.load(response)

    for _ in range(30):
        try:
            request('/health')
            break
        except OSError:
            time.sleep(1)
    else:
        raise RuntimeError('Local API not ready; no meeting was posted.')
    token = request('/auth/login', data={'email': 'demo@quant.local', 'password': 'QuantDemo@2026'})['token']
    wallets = request('/trading/wallets', token)
    wallet = next(w for w in wallets if w['environment'] == 'Paper')['walletId']
    prior = None
    for _ in range(120):
        crew = request('/trading/office/agents?walletId=' + wallet, token)
        run = next((r for r in crew['runs'] if r['state'] == 'Completed' and any(t.get('analysis') for t in r['turns'])), None)
        status = (run['state'], run['activeAgentId']) if run else ('WaitingForAutomaticMeeting', None)
        if status != prior:
            print(status, flush=True)
            prior = status
        if run and run['state'] not in ['Queued', 'Running']:
            break
        time.sleep(2)
    else:
        raise RuntimeError('No completed automatic Paper analysis; no generation retried.')
    assert run['state'] == 'Completed', run['state']
    assert not request('/trading/office?walletId=' + wallet, token)['realMoneyEnabled']
    ai = [t for t in run['turns'] if t['source'].startswith('Anthropic')]
    opinions = [t for t in ai if t['source'] == 'Anthropic']
    assert all(t.get('analysis') for t in opinions)
    assert 11 <= len(ai) <= 13 and len({t['analysis']['hypothesis'] for t in opinions}) >= 4
    memories = []
    for agent in sorted({t['agentId'] for t in opinions}):
        for _ in range(20):
            records = request('/trading/office/agents/memory?agentId=' + agent, token)
            own = [r for r in records if r['walletId'] == wallet and r['environment'] == 'Paper']
            if own:
                break
            time.sleep(1)
        assert own and all(r['state'] == 'Pending' and r['marketReturnPct'] is None for r in own)
        memories.extend(own)
    for turn in opinions:
        for quote in turn['analysis']['evidence']:
            item = next(i for i in run['knowledge']['items'] if i['id'] == quote['evidenceId'])
            assert quote['quote'] in item['title'] or quote['quote'] in item.get('excerpt', '')
            assert quote['url'] == item['url']
    assert crew['spentUsd'] + crew['reservedUsd'] <= 5 and crew['reservedUsd'] == 0
    evidence = {'protocol': 'analysis-v1', 'source': 'read-only-authenticated-HTTP; automatic-Paper-meeting',
        'meeting': run['state'], 'actualGenerations': len(ai), 'ownAnalyses': len(opinions),
        'specialistsWithPaperMemory': len({r['agentId'] for r in memories}),
        'priorCasesCited': sum(len(t['analysis']['memoryIds']) for t in opinions),
        'exactSourceQuotesValidated': True, 'futureOutcomes': 'Pending; no invented live score',
        'modelWeightsChanged': False, 'recordedCostUsd': sum(t['costUsd'] for t in ai),
        'spentUsdToday': crew['spentUsd'], 'authorizedDailyCapUsd': 5, 'reservationAfterCompletionUsd': crew['reservedUsd'],
        'realMoneyEnabled': False, 'transcriptSha256': hashlib.sha256(json.dumps(ai, sort_keys=True).encode()).hexdigest().upper()}
    Path(args.output).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(evidence, indent=2))


if __name__ == '__main__':
    main()
