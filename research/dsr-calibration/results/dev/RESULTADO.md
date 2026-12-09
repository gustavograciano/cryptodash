# Calibração do DSR por grupos e correlação

**Estado do método: REJECT_CALIBRATION.** Os resultados históricos e REJECT da semanal permanecem intactos.

Todos os 158 ensaios em 18 grupos; janela comum de 2022-01-20 a 2024-12-31, 1077 dias já vistos. Não é o DSR original dos 1.764 dias nem evidência independente.

| Validação nula | Algum falso positivo | Taxa | Limite superior 95% | Resultado |
|---|---:|---:|---:|---|
| conditional_empirical_block_null | 181/5000 | 3.620% | 4.085% | PASS |
| independent_normal | 172/5000 | 3.440% | 3.895% | PASS |
| grouped_normal | 219/5000 | 4.380% | 4.886% | PASS |
| near_duplicate_normal | 195/5000 | 3.900% | 4.381% | PASS |
| grouped_t5 | 254/5000 | 5.080% | 5.621% | REJECT |
| signed_group_normal | 243/5000 | 4.860% | 5.390% | REJECT |

Semanal L60 na janela comum: DSR de diagnóstico por grupo 0.845179; confiança global conservadora 0.339475; ambos >=0,95: False. Nenhuma promoção de estratégia.

Referências de seleção vêm do nulo conjunto reamostrado, não da diferença entre médias econômicas dos grupos. A correlação linear/N efetivo aproximado é somente diagnóstica. O máximo global inclui todos os 158 ensaios e correlações entre grupos, com limite binomial de Monte Carlo de 99%.

Scores novos são diagnósticos desta calibração. Os gates financeiros anteriores, dados completos e critérios não foram alterados. Nulos sintéticos verificam a camada estatística; a validação empírica é condicional aos retornos vistos, sem garantia de mercado futuro. Holdout intacto; dinheiro real/Testnet desabilitados; teto US$10/dia UTC e app local preservados; zero chamadas de IA.
