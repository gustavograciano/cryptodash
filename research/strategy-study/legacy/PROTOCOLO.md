# Protocolo congelado — estudo de estratégias (08/12/2026, antes de qualquer resultado)

Dados: klines Binance Spot (cópia pública finom/static-klines), 10 pares USDT, 1h desde 2022-01, 1d desde 2017.
Validados: OHLC coerente, sem duplicatas após dedupe, 1h agregado == 1d em todos os dias. Lacuna conhecida 2023-03-24 (2h).

Períodos:
- Desenvolvimento: diário até 2024-12-31; 1h 2022-01-01..2024-12-31.
- HOLDOUT FINAL: 2025-01-01..2026-11-30. Só é aberto para estratégias que passarem no desenvolvimento, uma única vez.

Papéis (cada um devolve PASS / REJECT / UNKNOWN; qualquer coisa diferente de PASS bloqueia):
1 Universe: candle fechado, válido, volume > 0. 2 Unlock Watch: unlock em <=7 dias ou calendário não verificável
ponto-no-tempo => bloqueia. BTC, ETH, DOGE não têm calendário de vesting/unlock => PASS. ADA, AVAX, BNB, DOT, LINK, SOL, XRP
tiveram vesting/escrow/queima sem calendário ponto-no-tempo verificável aqui => UNKNOWN => SKIP.
3 Valuation / 4 Revenue (DefiLlama): sem acesso à rede deste ambiente e não aplicável a BTC/ETH/DOGE => não usados (declarado).
5 Signal: apenas candles fechados. 6 Risk: stop, perda máx, custos, exposição, perda diária. 7 Auditor: livro + hold.

Execução: sinal no fechamento, execução na ABERTURA seguinte; custos 0,10% + 0,05% slippage por lado (0,15%/lado).
Stop-first quando stop e alvo tocam na mesma barra; gap no stop executa na abertura (pior).
Somente long/flat, sem alavancagem.

Critérios de aprovação no desenvolvimento (fora da amostra via walk-forward quando há escolha de parâmetro):
 a) retorno líquido > 0; b) Sharpe (diário, anualizado 365) > Sharpe do buy-and-hold no mesmo ativo e nas mesmas datas, mesmos custos;
 c) Deflated Sharpe Ratio >= 0,95 considerando N = total de variantes testadas no estudo inteiro;
 d) max drawdown < max drawdown do hold.
Holdout: retorno > 0 E Sharpe >= Sharpe do hold. Critérios não serão afrouxados depois de ver resultados.
