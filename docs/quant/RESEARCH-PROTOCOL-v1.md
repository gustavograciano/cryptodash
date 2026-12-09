# Protocolo pré-registrado de pesquisa v1

Registrado antes de importar/calcular o resultado deste estudo em 07/12/2026. Hipóteses de engenharia; nenhum resultado autoriza capital real. Mudanças de regra, grade, custo, período ou critério exigem outra versão. O período final não pode ser reutilizado como intocado depois de examinado.

## Dados e execução

- Binance Spot BTCUSDT, candles de 1 hora, volume BTC, UTC. Arquivos mensais oficiais de janeiro/2022 a dezembro/2025, cada ZIP conferido pelo CHECKSUM oficial. Normalizar ms/microssegundos e detectar lacunas. Guardar manifesto, SHA-256 e snapshot comprimido para reprodução offline.
- Motor C# de replay existente: decisão no fechamento, execução na abertura seguinte, taxas/slippage adversos, stop antes de alvo quando ambos tocam e gap no stop pelo preço pior. Sem IA, credenciais ou rede no cálculo.
- Capital inicial 10.000 USDT. Parâmetros de risco existentes preservados: exposição 25%, perda planejada por operação 1%, limite diário 5%, drawdown 15%, dez ordens/dia. Taxa 0,1%, slippage 0,05%, lote 0,00001 BTC, tick 0,01 USDT e mínimo 5 USDT são hipóteses históricas fixas, não filtros históricos da bolsa.
- Aquecimento usa somente candles anteriores à janela. Não cria ordens antes dela. Ao final de cada janela, cancelar intenções e liquidar posição no último fechamento com taxas/slippage; o limite temporal é conhecido de antemão. Transferir caixa e high-water para a próxima janela de avaliação, sem aportes nem reset de drawdown. Treinos usam contas independentes com 10.000 USDT.
- Benchmark: comprar e manter BTC com o mesmo capital, moeda, primeira abertura elegível e custos, liquidado ao fim. Sua exposição é 100%, diferente do teto de 25% das regras.

## Walk-forward

Treino móvel de 12 meses e teste nos 3 meses imediatamente seguintes, avançando 3 meses. Desenvolvimento fora da amostra: janeiro/2023 a setembro/2025 (11 trimestres). Avaliação final reservada: outubro a dezembro/2025, executada uma vez após fixar o protocolo. O treino desse último teste termina antes de outubro/2025. Não há comparação de desempenho futuro na seleção.

Grades de 9 candidatos por regra, mantendo os demais parâmetros fixos:

- `trend-sma-v1`: FastPeriod ∈ {3,5,8}, SlowPeriod ∈ {15,20,30}.
- `mean-reversion-v1`: SlowPeriod ∈ {15,20,30}, MeanReversionBand ∈ {0,005;0,01;0,02}; FastPeriod=5.

Pontuação de treino = retorno líquido percentual − 0,5 × drawdown máximo percentual. Candidato elegível exige pelo menos 20 operações encerradas no treino. Desempate pela ordem fixa da grade; se nenhum candidato cumprir amostra, usar a versão-base e marcar insuficiência. Todas as tentativas ficam contabilizadas; não se afirma controle completo de múltiplas comparações/PBO.

Critério walk-forward: amostra de pelo menos 100 operações encerradas no desenvolvimento, retorno líquido positivo, pelo menos 6/11 trimestres positivos, drawdown de desenvolvimento ≤15%, e retorno positivo na avaliação final. Amostra insuficiente produz **Inconclusivo**, não aprovação. Retorno/drawdown são calculados no patrimônio marcado por hora, incluindo custos de fechamento.

## Sensibilidade

Em cada trimestre de desenvolvimento, perturbar os dois parâmetros selecionados no treino pelos fatores {0,8;1;1,2}, formando 3×3 trajetórias relativas. Períodos arredondados para inteiro e sempre Fast<Slow; bandas arredondadas em precisão decimal. Cada trajetória mantém seu próprio caixa e high-water entre trimestres. Não escolher a trajetória vencedora depois do teste nem executar perturbações no holdout final.

Critério de estabilidade: pelo menos 6 das 8 vizinhas com retorno líquido positivo e mediana das vizinhas positiva. Exibir todos os resultados, inclusive negativos, com retorno e drawdown. Critério é uma hipótese pré-fixada de platô, não teste estatístico universal.

## Bootstrap circular em blocos

Reamostrar retornos líquidos por operação completa (P&L/capital antes da entrada) do desenvolvimento central, em blocos contíguos circulares de 3, 5 e 10 operações. Para cada tamanho: 5.000 trajetórias, cada uma com a quantidade original de operações. PRNG xorshift32 especificado, seed 20261207; nenhuma biblioteca aleatória dependente da plataforma.

Exibir percentis 5/50/95 do retorno, percentil 95 do drawdown entre fechamentos, probabilidade empírica de perda e distribuição de drawdowns. Percentil por posto mais próximo (ceil(p×n)−1). A reamostragem depende de hipóteses de estabilidade e tamanho de bloco; não inclui crises inéditas. O drawdown entre trades não captura toda a excursão intratrade: para avaliação de risco usar o maior entre drawdown horário observado e P95 dos três bootstraps.

Critério bootstrap: pelo menos 100 operações, pior P95 de drawdown ≤15% e pior P5 de retorno >0. Com amostra menor, **Inconclusivo**. Exibir fator indicativo de redução de exposição min(1,15%/drawdown conservador); é aproximação que exige novo replay, nunca dimensionamento automático de capital real.

## Custos adversos e parecer

Reexecutar a política central com taxa e slippage dobrados, usando as escolhas do treino original (sem retreino favorável ao cenário). Relatar também regra-base sem otimização. O parecer só indica **Candidato a validação adicional** se os três critérios, o holdout e o retorno com custos adversos forem positivos/conformes. Qualquer reprovação gera **Reprovado neste protocolo**; falta de amostra gera **Inconclusivo** quando não houver reprovação já demonstrada.

Resultados negativos são entregáveis válidos. Não há promoção automática para paper/Testnet/live nem alegação de previsão de lucro. O escritório virtual exibe dados deste estudo e estado operacional existente; funções sem integração aparecem como indisponíveis.

## Emenda de qualidade v1.1, anterior aos resultados

A validação estrutural inicial abortou antes de calcular desempenho: o arquivo oficial de março/2023 contém 24/03 às 12:00 UTC com fechamento de fonte às 12:39:41,646, e não contém o candle de 13:00 UTC. São 35.063 candles, não os 35.064 intervalos nominais. Os ZIPs conferem com os checksums oficiais.

Preservar o fechamento original no manifesto e considerar a decisão somente no fechamento **programado** da hora (12:59:59,999), que é posterior ao último dado da fonte. OHLCV permanece inalterado. Não criar o candle ausente. Ao detectar a lacuna, cancelar entradas pendentes, preservar saídas e proteções, aplicar eventual gap no próximo candle disponível e exigir SlowPeriod candles consecutivos antes de novas entradas. O período avaliado e as grades/critérios permanecem iguais. Identificador executável do protocolo: `research-v1.1`.
