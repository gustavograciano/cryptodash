# Desenvolvimento corrigido — revisão 2

Resultado exploratório sobre dados já vistos. Holdout lacrado; dinheiro real desabilitado; zero chamadas de IA.

| Ativo | Família | Retorno OOS | Sharpe | Max DD | Hold retorno | Hold Sharpe | Hold DD | DSR principal | Resultado |
|---|---|---|---|---|---|---|---|---|---|
| BTCUSDT | donchian | 120.48% | 1.2856 | -15.46% | 965.01% | 1.0839 | -76.63% | 2.94022e-15 | REJECT |
| BTCUSDT | meanrev | 4.58% | 0.4257 | -4.27% | 965.01% | 1.0839 | -76.63% | 1.96615e-21 | REJECT |
| BTCUSDT | regime | 34.86% | 0.5737 | -31.15% | 965.01% | 1.0839 | -76.63% | 7.91343e-20 | REJECT |
| BTCUSDT | trend_sma | 153.06% | 1.3052 | -12.86% | 965.01% | 1.0839 | -76.63% | 8.07741e-15 | REJECT |
| BTCUSDT | tsmom | 121.48% | 1.5714 | -12.15% | 965.01% | 1.0839 | -76.63% | 1.7903e-12 | REJECT |
| DOGEUSDT | donchian | 22.49% | 0.7066 | -12.73% | 94.96% | 0.6964 | -69.37% | 1.45185e-12 | REJECT |
| DOGEUSDT | meanrev | -0.73% | -0.1415 | -2.11% | 94.96% | 0.6964 | -69.37% | 7.13912e-17 | REJECT |
| DOGEUSDT | regime | 12.70% | 0.4181 | -11.37% | 94.96% | 0.6964 | -69.37% | 8.34364e-14 | REJECT |
| DOGEUSDT | trend_sma | 27.05% | 0.7011 | -13.28% | 94.96% | 0.6964 | -69.37% | 1.60884e-12 | REJECT |
| DOGEUSDT | tsmom | 38.20% | 0.8996 | -14.20% | 94.96% | 0.6964 | -69.37% | 1.42059e-11 | REJECT |
| ETHUSDT | donchian | 114.99% | 0.8092 | -35.15% | 1386.68% | 1.0940 | -79.30% | 3.88125e-17 | REJECT |
| ETHUSDT | meanrev | 1.54% | 0.1196 | -5.05% | 1386.68% | 1.0940 | -79.30% | 8.23595e-24 | REJECT |
| ETHUSDT | regime | 107.11% | 0.8537 | -36.74% | 1386.68% | 1.0940 | -79.30% | 8.08116e-16 | REJECT |
| ETHUSDT | trend_sma | 89.98% | 1.0182 | -11.70% | 1386.68% | 1.0940 | -79.30% | 1.0263e-15 | REJECT |
| ETHUSDT | tsmom | 49.61% | 0.7893 | -16.17% | 1386.68% | 1.0940 | -79.30% | 7.01893e-18 | REJECT |

## Guia horário — configuração original 20 / 1,5 ATR / 2R nominal

| Ativo | Trades | Saldo USDT | Retorno | Hold retorno |
|---|---|---|---|---|
| BTCUSDT | 530 | 91.36 | -63.46% | 101.86% |
| DOGEUSDT | 530 | 110.65 | -55.74% | 85.00% |
| ETHUSDT | 525 | 85.03 | -65.99% | -9.48% |

Guia: 0/81 configurações lucrativas. Gates numéricos por escopo no desenvolvimento: `{'guide-fixed': 0, 'daily-fixed': 0, 'adaptive-walkforward': 0}`. Configurações fixas usam amostra já vista e não constituem testes OOS adicionais.

Registro: 153 ensaios elegíveis; variância diária principal 0.00835806999742; limiar DSR 0,95. Contagem bruta conservadora, não independência certificada.

As leituras de variância diária restrita e N=138 são apenas diagnósticas e não promovem candidatas. A grade foi preservada, mas o modelo de risco/custos e a avaliação foram corrigidos; os resultados antigos não foram reescritos. O hold é integral e a estratégia usa dimensionamento por risco, diferença de exposição declarada. Stops e alvos intrabar têm timestamp de fim da barra como limite, não horário de tick conhecido.
