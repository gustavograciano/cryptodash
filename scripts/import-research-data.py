"""One-time import of the pre-registered public research snapshot, with official checksums.
Personal/non-commercial research; attribution and data license accompany the snapshot.
Python standard library only. No credentials, trading endpoints or package installation.
"""
import concurrent.futures
import csv
import gzip
import hashlib
import io
import json
import pathlib
import time
import urllib.request
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs/quant/data'
BASE = 'https://data.binance.vision/data/spot/monthly/klines/BTCUSDT/1h/'
CACHE = ROOT / '.cache/research-import'
EXPECTED_CANONICAL_SHA256 = 'F2DD0D40857AB03C9ED67F72B8C78E55CF9CB9AFCFBF9200A6EE2B41AA8563A9'


def fetch(url):
    for attempt in range(3):
        try:
            with urllib.request.urlopen(url, timeout=30) as response:
                return response.read()
        except OSError:
            if attempt == 2: raise
            time.sleep(2 ** attempt)


def month(item):
    year, number = item
    name = f'BTCUSDT-1h-{year}-{number:02}.zip'
    CACHE.mkdir(parents=True, exist_ok=True)
    cached = CACHE / name
    data = cached.read_bytes() if cached.is_file() else fetch(BASE + name)
    expected = fetch(BASE + name + '.CHECKSUM').decode().split()[0].upper()
    actual = hashlib.sha256(data).hexdigest().upper()
    if actual != expected: raise ValueError('Checksum mismatch: ' + name)
    cached.write_bytes(data)
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        lines = archive.read(archive.namelist()[0]).decode('utf-8').splitlines()
    normalized = []; early = []
    for fields in csv.reader(lines):
        start, end = int(fields[0]), int(fields[6])
        if start >= 100_000_000_000_000: start //= 1000; end //= 1000
        if end != start + 3_600_000 - 1:
            if not start <= end < start + 3_600_000: raise ValueError('Invalid source close time')
            early.append({'openTime': start, 'sourceCloseTime': end, 'scheduledCloseTime': start + 3_600_000 - 1})
            # Wait until scheduled close before making a decision; preserve original
            # timestamp in the audit manifest. Never synthesize OHLCV or a missing bar.
            end = start + 3_600_000 - 1
        normalized.append(','.join([str(start), str(end), *fields[1:6]]))
    return normalized, {'month': f'{year}-{number:02}', 'url': BASE + name, 'sha256': actual, 'rows': len(normalized), 'earlyCloses': early}


def main():
    items = [(year, number) for year in range(2022, 2026) for number in range(1, 13)]
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        results = list(pool.map(month, items))
    lines = [line for rows, _ in results for line in rows]
    previous = None; missing = []
    for line in lines:
        fields = line.split(','); start, end = int(fields[0]), int(fields[1])
        if end != start + 3_600_000 - 1 or previous is not None and start <= previous:
            raise ValueError(f'Non-contiguous canonical snapshot: previous={previous}, start={start}, end={end}, expectedEnd={start + 3_600_000 - 1}')
        if previous is not None and start > previous + 3_600_000:
            missing.extend(range(previous + 3_600_000, start, 3_600_000))
        previous = start
    if len(lines) != 35063 or missing != [1679662800000]: raise ValueError('Unexpected data-quality difference; amend protocol before results')
    raw = ('\n'.join(lines) + '\n').encode('ascii')
    output = io.BytesIO()
    with gzip.GzipFile(filename='', mode='wb', fileobj=output, mtime=0, compresslevel=9) as stream: stream.write(raw)
    snapshot = output.getvalue()
    manifest = {'id': 'BINANCE-BTCUSDT-1h-2022-2025-research-v1', 'exchange': 'Binance Spot', 'symbol': 'BTCUSDT',
                'interval': '1h', 'timezone': 'UTC', 'volumeUnit': 'BTC', 'count': len(lines),
                'columns': ['OpenTime', 'CloseTime', 'Open', 'High', 'Low', 'Close', 'Volume'],
                'sha256': hashlib.sha256(raw).hexdigest().upper(), 'gzipSha256': hashlib.sha256(snapshot).hexdigest().upper(),
                'source': BASE, 'license': 'CC BY-NC-SA 4.0 and Binance Vision Dataset Terms',
                'licenseUrl': 'https://github.com/binance/binance-public-data/blob/master/TERMS_AND_CONDITIONS.md',
                'files': [source for _, source in results]}
    manifest['missingOpenTimes'] = missing
    manifest['closeTimePolicy'] = 'Scheduled hour close; any earlier source close is preserved under files.earlyCloses; no missing bar synthesized'
    if manifest['sha256'] != EXPECTED_CANONICAL_SHA256:
        raise ValueError('Source data changed; preserve the published snapshot and register a new dataset/protocol version')
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / 'BTCUSDT-1h-2022-2025.csv.gz').write_bytes(snapshot)
    (OUT / 'research-data-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({k: manifest[k] for k in ['id', 'count', 'sha256', 'gzipSha256']}))
    print('Compressed bytes:', len(snapshot))


if __name__ == '__main__': main()
