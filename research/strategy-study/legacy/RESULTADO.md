# Estudo de estratégias para o CriptoDash: resultado (08/12/2026)

**Resultado: nenhuma estratégia passou nos critérios definidos antes do teste.** A estratégia do guia "7-Role AI Research Desk" perdeu dinheiro em todas as 81 variações. A melhor alternativa, momentum de série temporal diário no BTC, ficou muito perto de passar, mas reprovou. O holdout final (jan/2025 a nov/2026) **continua lacrado** para poder testar uma próxima hipótese de forma honesta.

Tudo foi feito em paper, sem dinheiro real. O protocolo foi congelado antes dos resultados e está em `PROTOCOL.md`.

## Dados
- Klines Binance Spot de 10 pares USDT: 1h desde jan/2022 e diário desde 2017. Os arquivos vêm da cópia pública `finom/static-klines`, porque os hosts da Binance estavam bloqueados neste ambiente.
- Validação:
  - OHLC coerente e sem duplicatas;
  - o 1h agregado bate 100% com o diário;
  - fechamento do BTC em 01/01/2024 = 44.179,55, igual à Binance;
  - lacuna conhecida de 2h em 24/03/2023.
- Custos de 0,10% de taxa + 0,05% de slippage por lado. A execução acontece na abertura seguinte ao sinal. Quando stop e alvo são tocados na mesma barra, o stop vale primeiro.

## Papéis do pipeline (PASS / REJECT / UNKNOWN; tudo que não é PASS bloqueia)
- **Universe:** só candle fechado, válido e com volume.
- **Unlock Watch:** BTC, ETH e DOGE recebem PASS porque não têm calendário de vesting. ADA, AVAX, BNB, DOT, LINK, SOL e XRP recebem **UNKNOWN**, porque o calendário não é verificável no ponto do tempo, e por isso ficam de fora (de 788 a 1.039 sinais bloqueados por ativo).
- **Valuation/Revenue (DefiLlama):** não foram usados. Não havia rede para isso, e esses papéis não se aplicam a BTC, ETH e DOGE.
- **Risk:** 1% de risco por trade, no máximo uma posição e trava de 3% de perda no dia.
- **Auditor:** livro de operações e comparação com buy-and-hold nas mesmas datas e com os mesmos custos.

## Estratégia do guia (rompimento de 20 barras de 1h, SMA50 subindo, stop de 1,5×ATR, alvo de 2R)
Desenvolvimento de 2022 a 2024, começando com US$ 250:

| Ativo | Trades | Acerto | Resultado | Buy-and-hold |
|---|---|---|---|---|
| BTC | 530 | 35% | **US$ 91 (−63%)** | +100% |
| ETH | 525 | 33% | **US$ 85 (−66%)** | −9% |
| DOGE | 530 | 33% | **US$ 111 (−56%)** | +84% |

- **Nenhuma das 81 variações deu lucro** (lookback 10/20/40 × ATR 1/1,5/2 × R 1,5/2/3, nos três ativos).
- **O custo é o que mata a estratégia.** Sem custos, o BTC terminaria em US$ 304 (+21%). Com 0,05% por lado, em US$ 196. Com os 0,15% do guia, em US$ 91.
- **O resultado anunciado no guia é incompatível com as próprias regras do guia.** Com 1% de risco e alvo de 2R, 38 ganhos e 9 perdas dão no máximo cerca de US$ 485, e não US$ 5.824. Os 81% de acerto anunciados também ficam muito acima dos ~35% observados aqui.

## Outras famílias (diário, walk-forward com 24 meses de treino e 6 de teste, de 2020 a 2024)
N = 138 variantes no estudo inteiro. Critério de aprovação: retorno > 0, Sharpe > hold, DSR ≥ 0,95 e drawdown menor que o do hold.

| Ativo | Família | Retorno OOS | Sharpe | Max DD | Hold: ret / Sharpe / DD | DSR |
|---|---|---|---|---|---|---|
| BTC | Momentum (TSMOM 30–180d) | +1.219% | **1,38** | −47% | +956% / 1,08 / −77% | **0,949** (reprova por 0,001) |
| ETH | Donchian 20/10–100/50 | +1.409% | 1,26 | −46% | +1.397% / 1,10 / −79% | 0,914 |
| ETH | Regime (SMA200 + amplitude das alts) | +1.096% | 1,12 | −68% | idem | 0,854 |
| BTC | Donchian | +456% | 1,05 | −50% | +956% / 1,08 / −77% | 0,813 |
| DOGE | Momentum | +243% | 0,91 | −65% | +94% / 0,69 / −69% | 0,684 |
| todos | Reversão à média RSI2 | de −39% a +82% | ≤ 0,62 | | | ≤ 0,48 |

O DSR acima usa a variância das 57 variantes diárias. Essa escolha foi feita **depois** de ver os resultados, porque as variantes de 1h distorcem a variância. Com a variância de todas as 138, todas as famílias dão DSR = 0. As duas leituras reprovam.

## O que os dados dizem
- **Filtros de tendência e momentum diários não aumentam o lucro, mas cortam o drawdown de ~−77% para ~−47%**, com Sharpe parecido ou um pouco melhor que o do hold. Esse é o único sinal consistente. Mesmo assim, não passa no teste de múltiplas comparações.
- **Day trade de 1h com custos de varejo não funcionou em nenhuma configuração.**
- **Reversão à média ficou pior que o hold em todos os ativos.**

## Próximo passo, se quiser seguir
Registrar **uma única** hipótese nova, por exemplo "TSMOM 60d no BTC, long/flat", com parâmetro fixo e sem seleção. Depois abrir o holdout de 2025–2026 uma única vez para ela. O ideal é fazer isso no `ResearchRunner` do CriptoDash, com os dados oficiais com hash.

## Arquivos
`PROTOCOL.md`, `engine.py`, `families.py`, `run_guide.py`, `run_families.py`, `load.py`, `guide_dev.json`, `family_trials_dev.csv`, `walkforward_dev.csv`.
