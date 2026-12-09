# BTC momentum 60 dias, decisões semanais — protocolo v1

Registrado em 08/12/2026. Publicar este protocolo, política, código e testes com hashes no GitHub ANTES de executar os testes ou backtests deste experimento. Testes sintéticos não usam preços históricos. Resultados anteriores já vistos não são evidência inédita. Alterações posteriores de implementação exigem emenda publicada antes de reexecutar; nunca ajustar as regras depois de observar resultados.

## Hipótese e candidata única

Hipótese: reduzir a frequência das decisões do momentum de 60 dias para semanal pode diminuir giro e custos líquidos. Pode também atrasar saídas, perder movimentos e piorar retorno. Não se presume vantagem. É uma variante adicional da família já explorada, sem zerar a busca passada.

Somente BTCUSDT Spot long/flat, sem alavancagem. Às segundas-feiras 00h UTC, avaliar exclusivamente o candle diário de domingo já fechado. Se fechamento de domingo / fechamento de 60 dias antes > 1, desejar long; se <= 1, desejar flat. Executar na abertura de segunda com custos. Igualdade não compra. São 60 candles DIÁRIOS, não 60 semanas nem médias móveis.

Se já long e continuar long, manter quantidade e stop originais; não rebalancear semanalmente nem atualizar stop. Se flat e sinal long, comprar conforme o risco. Stop continua ativo em TODAS as barras diárias, inclusive fins de semana. Após stop ou recusa da entrada, esperar a próxima segunda; não reentrar terça. Candle anterior sem volume, ausente ou indicador incompleto não autoriza decisão. Segunda sem execução válida não é transferida para terça. Proteções de posição existente continuam no próximo preço observável.

## Motor e dados preservados

Reutilizar sem alterações o motor congelado em `research/strategy-study`, commit pai 446879e. Caixa inicial 250 USDT; uma posição; risco planejado por entrada até 1% do patrimônio com custos, também limitado ao orçamento diário restante; trava após perda líquida realizada de 3% do patrimônio de abertura UTC. Stop fixo no fechamento do sinal menos ATR14 ×1,5; não há alvo de lucro. Gap no stop executa na abertura observada, podendo exceder o risco. Stop intrabar tem apenas precisão de candle. Taxa 0,10% e slippage adverso 0,05%, separados em cada ponta. Liquidar no último fechamento de desenvolvimento e cobrar os dois lados. Quantidades contínuas; não alegar execução Binance com lotes/livro reais.

Usar somente o arquivo diário BTC pré-2025 já recebido, com hash e validação estrutural. Não baixar/copiar/examinar o holdout. Corte exclusivo 01/01/2025 UTC. Avaliação contínua de 04/03/2020 a 31/12/2024, mesmas datas do walk-forward BTC anterior; início e fim fixados sem consultar resultados novos. Indicadores podem usar histórico anterior a esse início, sempre só candles conhecidos. Dividir o relatório em janelas consecutivas de 182 dias; não há escolha de parâmetros, treino de pesos nem reinício do caixa. Essas janelas de desenvolvimento já vistas não são validação independente. Hold pareado compra integralmente na primeira abertura e vende no mesmo fechamento final, com mesmos custos; diferença de exposição declarada.

## Busca acumulada e critérios intactos

Exatamente cinco novos casos: candidata semanal L60; controle diário L60 nas mesmas datas/regras; sensibilidades semanais L45 e L75; semanal L60 com taxa E slippage dobrados. Os quatro auxiliares NÃO podem substituir a candidata. Todos entram na penalização, inclusive o stress: N=153 anteriores +5 =158. Manter os registros e retornos antigos sem reescrever seus resultados. Calcular a variância populacional dos 158 Sharpes DIÁRIOS não anualizados, com precisão completa. Não excluir as variantes horárias, trocar N ou selecionar outra variância para aprovação. A contagem bruta não é estimativa de independência e a busca tem períodos heterogêneos; DSR é exploratório.

Candidata passa os gates principais somente com retorno líquido >0, Sharpe anualizado por raiz de 365 >hold pareado, drawdown menor em magnitude que hold e DSR acumulado >=0,95. Os critérios anteriores não mudam. Veto adicional de robustez: as duas sensibilidades e o cenário de custos dobrados também precisam de retorno líquido >0 para considerar futuramente um protocolo prospectivo. Se candidata reprovar, declarar REJECT mesmo que controle ou sensibilidade pareça melhor. Não escolher um vencedor novo depois dos resultados.

## Diagnósticos e decisão final

Persistir livro completo, retorno diário, curvas de patrimônio, folds, métricas anuais e registro cumulativo. Comparar trades, valor negociado, taxas, slippage e PnL da candidata ao controle diário pareado. PnL antes dos custos é atribuição contábil das mesmas quantidades executadas, não backtest contrafactual sem custos.

Bootstrap circular pareado dos retornos diários da candidata e hold: 5.000 caminhos, blocos de 14 dias, seed 20261208, último bloco truncado, quantis 5/50/95%. Manter o mesmo índice sorteado para estratégia e hold. Reportar distribuição de retorno, drawdown e diferença de Sharpe. É diagnóstico com retornos já líquidos; não reexecuta mercado, não cria novas observações e não resgata reprovação no DSR. Não rerrolar seeds nem selecionar tamanho de bloco pelo resultado.

Nenhum resultado abre o holdout, ativa paper prospectivo, Testnet ou dinheiro real automaticamente. Se passar TODOS os requisitos, a saída é apenas candidata a um protocolo prospectivo separado, com amostra/prazo definidos antes de coletar dados futuros. Se reprovar, encerrar este experimento e conservar os resultados negativos. Dinheiro real e Testnet desabilitados; teto de IA US$10/dia UTC intacto. Pesquisa offline, zero chamadas de IA e nenhuma alteração do app/DB local.

Referência do DSR: [Bailey e López de Prado (2014)](https://www.davidhbailey.com/dhbpapers/deflated-sharpe.pdf). Regra de penalização acumulada é a extensão conservadora do protocolo anterior, com suas limitações explicitadas.
