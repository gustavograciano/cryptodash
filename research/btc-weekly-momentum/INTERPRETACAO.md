# Resultado do experimento semanal — 08/12/2026

**Candidata semanal BTC L60: REJECT.** A mudança reduziu giro e custos, mas não passou no DSR principal. Não foi selecionado outro parâmetro após o resultado e não há autorização para abrir o holdout ou operar real.

O protocolo, código e testes foram publicados em `824169d7bdbbdae05033a4aecb75d8f4080e3d0c` ANTES de executar os testes deste experimento. Hash do congelamento: `b0eddf1a040d7e88df4be2297de1be70096858d599b4e951e410d703aeb437c0`. Não houve emenda nem mudança de regra depois dos resultados. Os 153 registros anteriores permaneceram intactos; os cinco casos novos entram na penalização acumulada N=158.

## Comparação nas mesmas datas e com o mesmo risco

De 04/03/2020 a 31/12/2024, partindo de 250 USDT:

| Métrica | Semanal L60, candidata | Diário L60, controle pareado |
|---|---:|---:|
| Retorno líquido | +119,29% | +162,79% |
| Sharpe anualizado | 1,1903 | 1,3464 |
| Drawdown | −16,20% | −14,08% |
| Trades completos | 25 | 50 |
| Taxas + slippage, USDT | 6,45 | 12,89 |
| DSR acumulado | 6,34608e-16 | 7,81914e-15 |

O hold pareado retornou +965,01%, com Sharpe 1,0839 e DD −76,63%. Seu investimento é integral; as estratégias usam dimensionamento por risco e stops. Os retornos acima são de quase cinco anos de desenvolvimento já visto, não rendimento diário, previsão ou resultado do paper de R$1.500.

A candidata passou em retorno líquido positivo, Sharpe superior ao hold e drawdown menor. Falhou no DSR >=0,95, calculado com TODOS os 158 Sharpes diários e sem excluir os casos anteriores ruins. O controle diário e as sensibilidades também falham no DSR. Eles não podem substituir a candidata.

L45 semanal retornou +148,35%; L75, +87,33%; custos dobrados, +106,57%. Todos ficaram positivos, satisfazendo o veto adicional de robustez, mas isso não resgata a reprovação no critério principal. Não se escolheu L45 por parecer melhor.

## Bootstrap e limites da evidência

Nos 5.000 caminhos pareados em blocos de 14 dias, seed fixa, o drawdown de perda da estratégia no percentil 95 foi 28,44%, maior que o drawdown observado de 16,20%. A diferença de Sharpe contra hold teve percentis 5/50/95 de −0,5777 / +0,0824 / +0,7229. Portanto o intervalo central de 90% inclui desvantagem contra hold. Esses caminhos reamostram retornos já vistos, não criam observações inéditas nem probabilidades garantidas para o futuro.

O DSR acumulado preserva a abordagem conservadora do estudo anterior, inclusive sua limitação de reunir estratégias dependentes em janelas históricas diferentes. Dados de terceiros com hashes não equivalem a todos os checksums oficiais verificados; candles diários não representam todos os detalhes de execução, lotes, spread e liquidez Binance. A observação de menos operações/custos não é suficiente para declarar a estratégia viável.

## Validação e encerramento

Passaram 14 testes novos e 19 testes do motor herdado. Foram reconciliados com Decimal **296 fills em 7 livros e 12.348 marcas diárias**, usando os candles e o caixa/quantidade dos fills. Os retornos reproduzem métricas, os 158 DSRs e o bootstrap; as janelas de 182 dias conservam o mesmo patrimônio, sem seleção de parâmetros nem reinício da carteira.

O experimento termina reprovado. Uma próxima hipótese exigirá novo protocolo e contagem acumulada; os resultados negativos permanecem registrados. Não há promoção automática para paper prospectivo. Holdout não copiado nem acessado pelos comandos; dinheiro real e Testnet desabilitados; app/DB local intactos; teto de IA US$10/dia UTC preservado; zero chamadas de IA nesta pesquisa.
