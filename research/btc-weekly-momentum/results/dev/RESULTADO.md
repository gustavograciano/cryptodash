# BTC momentum 60 dias — decisões semanais

**Resultado da candidata: REJECT.** Desenvolvimento já visto; nenhum dado independente novo.

| Caso | Retorno | Sharpe | DD | Trades | Taxa + slippage USDT | DSR acumulado | Gates |
|---|---|---|---|---|---|---|---|
| weekly:L60 | 119.29% | 1.1903 | -16.20% | 25 | 6.45 | 6.34608e-16 | REJECT |
| daily:L60:matched | 162.79% | 1.3464 | -14.08% | 50 | 12.89 | 7.81914e-15 | REJECT |
| weekly:L45:sensitivity | 148.35% | 1.3115 | -15.55% | 25 | 7.28 | 4.33567e-15 | REJECT |
| weekly:L75:sensitivity | 87.33% | 1.0612 | -16.30% | 21 | 4.46 | 1.85797e-16 | REJECT |
| weekly:L60:double_cost | 106.57% | 1.1568 | -15.98% | 25 | 11.72 | 3.64088e-16 | REJECT |

Busca acumulada: 153 anteriores +5 casos registrados =158; variância de TODOS os Sharpes diários 0.00843425975056; DSR mínimo 0,95. Nenhum auxiliar substitui a candidata.

Hold pareado: retorno 965.01%, Sharpe 1.0839, DD -76.63%. Hold integral; estratégia dimensionada por risco. Gates da candidata: `{'positive_net_return': True, 'sharpe_above_paired_hold': True, 'smaller_drawdown_than_hold': True, 'cumulative_DSR_at_least_threshold': False}`. Veto adicional de robustez satisfeito: True.

Retornos são de 04/03/2020 a 31/12/2024, não rendimento diário nem resultado da carteira de R$1.500. Janelas de 182 dias são diagnósticas, sem seleção/reinício. Bootstrap usa retornos já líquidos, não cria evidência inédita e não substitui DSR. Limitações de dados de terceiros, candles, dependência e janelas heterogêneas permanecem.

Holdout lacrado; dinheiro real e Testnet desabilitados; teto de IA US$10/dia UTC preservado; zero chamadas de IA; app local intacto. Nenhuma ativação prospectiva automática.
