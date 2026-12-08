# Reavaliação completa dos 158 ensaios

Passes estatísticos necessários: **0/158**. Passes completos de pesquisa: **0/158**.

Guarda DSR >=0,95: 0; confiança global >=0,975: 0; os três gates financeiros originais: 27. Todas as comparações em precisão completa.

Scores estatísticos são da janela comum 20/01/2022–31/12/2024. Financeiros originais conservam seus próprios períodos e custos/hold pareados. Não foram misturados para declarar PASS. Um checklist de todos os 158 registros está em all-158.json.

| Grupo | Ensaios | Passes estatísticos | Três gates financeiros originais | Passes completos |
|---|---:|---:|---:|---:|
| BTCUSDT/donchian | 4 | 0 | 3 | 0 |
| BTCUSDT/guide_breakout_1h | 27 | 0 | 0 | 0 |
| BTCUSDT/meanrev | 4 | 0 | 0 | 0 |
| BTCUSDT/regime | 4 | 0 | 0 | 0 |
| BTCUSDT/trend_sma | 7 | 0 | 5 | 0 |
| BTCUSDT/tsmom | 10 | 0 | 8 | 0 |
| DOGEUSDT/donchian | 4 | 0 | 1 | 0 |
| DOGEUSDT/guide_breakout_1h | 27 | 0 | 0 | 0 |
| DOGEUSDT/meanrev | 4 | 0 | 0 | 0 |
| DOGEUSDT/regime | 4 | 0 | 0 | 0 |
| DOGEUSDT/trend_sma | 7 | 0 | 1 | 0 |
| DOGEUSDT/tsmom | 5 | 0 | 1 | 0 |
| ETHUSDT/donchian | 4 | 0 | 3 | 0 |
| ETHUSDT/guide_breakout_1h | 27 | 0 | 0 | 0 |
| ETHUSDT/meanrev | 4 | 0 | 0 | 0 |
| ETHUSDT/regime | 4 | 0 | 1 | 0 |
| ETHUSDT/trend_sma | 7 | 0 | 2 | 0 |
| ETHUSDT/tsmom | 5 | 0 | 2 | 0 |

## Maiores confianças globais — ranking descritivo

| Ensaio | Guarda DSR | Confiança global | Avaliação |
|---|---:|---:|---|
| walkforward:BTCUSDT:tsmom | 0.917905 | 0.597816 | REJECT_STATISTICAL |
| daily:BTCUSDT:tsmom:L30 | 0.917905 | 0.597816 | REJECT_STATISTICAL |
| daily:BTCUSDT:trend_sma:SMA150 | 0.927420 | 0.586130 | REJECT_STATISTICAL |
| daily:BTCUSDT:trend_sma:SMA50 | 0.925114 | 0.574748 | REJECT_STATISTICAL |
| daily:BTCUSDT:trend_sma:SMA200 | 0.915379 | 0.530468 | REJECT_STATISTICAL |
| daily:BTCUSDT:tsmom:L90 | 0.877962 | 0.435315 | REJECT_STATISTICAL |
| weekly:L45:sensitivity | 0.867892 | 0.401903 | REJECT_STATISTICAL |
| weekly:L75:sensitivity | 0.855675 | 0.363602 | REJECT_STATISTICAL |
| daily:L60:matched | 0.850793 | 0.348824 | REJECT_STATISTICAL |
| daily:BTCUSDT:tsmom:L60 | 0.850793 | 0.348824 | REJECT_STATISTICAL |

Controles/sensibilidades não substituem a candidata; grades fixas já vistas não são validação de seleção. Aprovação condicional do calibrador não homologa estratégias. Nenhum parâmetro, seed ou critério foi alterado; nenhum novo backtest/trade ou observação independente. Holdout intacto, dinheiro real/Testnet desabilitados, teto US$10/dia UTC preservado, zero chamadas de IA e app local intacto.
