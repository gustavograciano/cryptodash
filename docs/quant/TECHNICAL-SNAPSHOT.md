# Indicadores no mandato paper IA

Nova e Lyra recebem indicadores determinísticos do backend junto às notícias públicas e à memória persistida. Protocolo `closed-technicals-v1`; mandato financeiro permanece `news-memory-paper-v1`. Não há alteração de parâmetros, saldo, benchmark, ordens anteriores ou prazo do cenário em andamento.

## Cálculo e proveniência

Somente a série pública Binance Spot BTCBRL, BRL e intervalo de uma hora. A janela contém os últimos `SlowPeriod + 1` candles fechados, consecutivos, válidos e alinhados à hora. Candles abertos/futuros são excluídos antes do cálculo e da identificação do snapshot. Duplicatas, lacunas ou OHLC inválido na janela invalidam a evidência; não há interpolação. Último fechamento com mais de uma hora e um minuto de atraso produz `Stale`, sem valores utilizáveis. Falta de histórico produz `WarmingUp`.

- SMA rápida: média aritmética dos últimos `FastPeriod` fechamentos; SMA lenta: últimos `SlowPeriod`. Também são calculadas as duas médias da janela anterior.
- Relação `Above/Below/Equal` compara as médias atuais. `CrossedAbove` exige rápida anterior menor ou igual à lenta anterior e rápida atual maior; `CrossedBelow` usa a relação inversa. Estar acima não significa um cruzamento novo.
- Bandas: inferior = SMA lenta × (1 − `MeanReversionBand`), superior = SMA lenta × (1 + `MeanReversionBand`). É envelope percentual, não Bollinger/desvio-padrão. A distância é `(fechamento / SMA lenta − 1) × 100`. Posição da banda usa o fechamento, sem misturar a cotação intrabar.

Na carteira atual, os parâmetros preservados são SMA 5/20 e envelope de ±1%. Não houve otimização ou promoção da pesquisa clássica reprovada. Esses indicadores são observações auxiliares, sem ordem automática por cruzamento ou banda.

## Especialistas, citações e histórico

Nova recebe somente a evidência SMA; Lyra, somente as bandas. Orion e Aegis recebem ambas para síntese e revisão. Os demais especialistas mantêm seu escopo sem indicadores técnicos. Cada bloco possui ID derivado do protocolo, dataset, parâmetros e janela utilizada. Recoletar o mesmo conteúdo ou variar apenas o horário de observação não cria outro ID.

Com evidência Ready, Nova deve citar o ID SMA e Lyra o ID das bandas em `analysis.technical_ids`. Schema e backend restringem as referências ao escopo da chamada. Sem evidência válida não há ID permitido. Isso registra uma referência declarada, sem certificar a qualidade da interpretação ou toda afirmação numérica da IA. Indicadores disponíveis e efetivamente citados aparecem separados na explicação.

O snapshot técnico é imutável no contexto da reunião e mostrado na auditoria. Reuniões antigas sem o protocolo mantêm a ausência de indicadores e a validação anterior; não recebem valores atuais retrospectivamente. Memórias continuam identificadas como históricas, com IDs internos de indicadores ocultos na recuperação para evitar reutilização como referência atual.

BUY/SELL continuam exigindo notícia vigente com citação literal, memória própria anterior explicitamente citada por Orion, direção compatível e permissão Aegis, além dos controles financeiros e de execução. A presença de indicadores não relaxa esses requisitos nem exige concordância entre especialidades. A coleta de notícias permanece nominalmente a cada dois minutos; reuniões automáticas de rotina, uma por hora.

## Orçamento e continuidade

O usuário autorizou teto global **US$ 10/dia UTC**, substituindo US$ 5. A configuração aceita valores de zero a dez e o runtime local usa dez. Aumentar o limite não zera gastos ou reservas existentes. Reserva conservadora por chamada, modelo fixado, CAS e ausência de retry automático de POST pago desconhecido permanecem iguais. A interface mostra o teto configurado. A saída passou de 640 para 1.024 tokens para acomodar a resposta estruturada com as novas citações; a reserva conservadora passou de US$ 0,4032 para US$ 0,40512 por chamada, incluindo duas vezes todo o contexto suportado mais a saída máxima. Uma resposta cortada continua recusada, sem reenvio automático.

Dinheiro real e Spot Testnet continuam desabilitados. O cenário de R$ 500 iniciais em BTC + R$ 1.000 virtuais livres permanece com abertura em 07/12/2026 às 17h49:19 e término em 08/12/2026 às 17h49:19, de São Paulo. Houve mudanças de software durante a janela: observação operacional, sem conclusão de rentabilidade ou aprendizado validado. A máquina precisa permanecer ligada e conectada.

## Verificação local

Nova citou a SMA, Lyra as bandas e Orion ambas na reunião concluída com o envelope de saída corrigido. A decisão foi HOLD. O snapshot usou 21 candles fechados, SMA 5 de R$ 270.928,40 e SMA 20 de R$ 273.390,30, sem novo cruzamento; fechamento de R$ 271.911,00 dentro das bandas. Esses valores pertencem à reunião registrada, não à cotação atual. CoinDesk estava indisponível nessa coleta; as demais fontes permaneceram disponíveis e a reunião utilizou somente o contexto permitido. A reunião anterior com resposta final cortada em 640 tokens permanece NeedsReview, sem reenvio automático. A abertura, parâmetros e término de 24h foram conferidos; gastos anteriores permaneceram no mesmo orçamento. [Evidência sanitizada](technical-indicators-live-verification.json).

Novo incremento: [critérios claros de compra, venda e espera para Nova/Lyra, com notícias, memória e revisão de risco](TRADING-CRITERIA.md). O protocolo é versionado por reunião, com gatilhos verificáveis e sem dependência universal do Fed. Prazo, saldo e teto de US$ 10/dia UTC preservados.


### Fase intradiária por gatilho

Novas análises podem usar `intraday-15m-v1`, ativado explicitamente por `AiPaper:IntradayEnabled`. O saldo e o fim da janela permanecem; reuniões anteriores de 1h não são reinterpretadas. Agenda, cache, revalidação e limites em [TRADING-CRITERIA.md](TRADING-CRITERIA.md#avaliação-por-gatilho-e-fase-intradiária).
