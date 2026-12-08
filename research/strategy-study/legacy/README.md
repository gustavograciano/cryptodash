# Estudo de estratégias — CriptoDash (paper, sem dinheiro real)

- `PROTOCOLO.md`: critérios congelados antes dos resultados.
- `RESULTADO.md`: conclusões (nenhuma estratégia aprovada; holdout lacrado).
- `scripts/`: `engine.py` (execução, custos, papéis PASS/REJECT/UNKNOWN, métricas, DSR), `families.py`,
  `run_guide.py` (estratégia do guia, 81 variantes), `run_families.py` (famílias diárias + walk-forward + DSR),
  `rebuild_from_raw.py` (reconstrói a partir dos JSON brutos do finom/static-klines).
- `data/dev/`: candles até 2024-12-31 (CSV gzip, UTC). `data/MANIFEST-dev.json`: origem (repo + commit), SHA-256 de
  cada CSV e dos 2.280 arquivos brutos de 1h/1d.
- `resultados-dev/`: saídas geradas (`guide_dev.json`, `family_trials_dev.csv`, `walkforward_dev.csv`).
- `holdout-LACRADO/`: 2025-01..2026-11, não lido por nenhum script.
- `SHA256SUMS.txt`: hash de todos os arquivos fora do holdout.

Reproduzir (Python 3.11+, pandas, numpy):
```
python -I scripts/run_guide.py
python -I scripts/run_families.py
```
`run_families.py` depende de `resultados-dev/guide_dev.json` (contagem total de variantes N=138).
Reexecução neste pacote conferida: `walkforward_dev.csv` idêntico ao da execução original.

Limitações: dados de cópia de terceiros (não do data.binance.vision oficial, bloqueado no ambiente do estudo);
conferidos por consistência interna 1h x 1d e preços conhecidos, não por checksum oficial.
A variância de Sharpe usada no DSR principal (só variantes diárias) foi escolhida após ver resultados; ambas as leituras reprovam.
