# Prompt mestre para evoluir o CriptoDash

Você está na raiz do repositório CriptoDash da Graciano Solution. Audite o sistema e implemente, em incrementos verificáveis, uma mesa quantitativa de criptomoedas para Binance Spot. O operador deve conseguir acompanhar um sinal desde o dado de mercado até a decisão, a execução, o custo e o resultado. A primeira demonstração de ponta a ponta deve funcionar com saldo virtual, sem chaves de negociação e sem chamadas pagas de IA.

## 1. Comece pelo que já funciona

Leia as instruções locais aplicáveis, registre o commit e inspecione as alterações do usuário. A revisão preliminar tomou como referência o commit `8d96c84`. Confirme o estado do checkout em uso. Faça o levantamento por fluxo, seguindo interface → API → serviço → persistência → job ou integração → teste. Cubra os projetos da solução, frontend, migrations, deploy, backup/restauração, documentação e configuração por ambiente. Examine exemplos de configuração sem imprimir segredos.

| Ponto de partida | O que verificar antes de reaproveitar |
| --- | --- |
| `CryptoDash.sln`, `src/`, `frontend/` | Preserve os contratos do dashboard pessoal em .NET 8, EF Core e React/TypeScript. Confira o registro de serviços e jobs em `CryptoDash.Infrastructure/DependencyInjection.cs`. |
| `AportsService`, `PortfolioService`, `HoldingRecalculator` | A execução de aporte grava transações locais. Aproveite os padrões de atomicidade, concorrência e idempotência. Separe os dados da carteira pessoal dos saldos de cada ambiente, conta e estratégia. |
| `ReconciliationService` | A verificação atual compara transações e posições locais por moeda. Modele a conciliação externa de ordens, execuções, comissões e saldos e comprove que duas carteiras com o mesmo ativo continuam independentes. |
| `IndicatorCalculator`, `MarketService`, `PriceHistoryJob`, `PriceHistory` | O histórico existente é diário, denominado em BRL e tem o marcador `HasIntraday`. Verifique a precisão das médias e a anualização da volatilidade por intervalo. Use candles da praça, par e intervalo efetivamente operados. |
| Integrações CoinGecko, Alternative.me, CryptoPanic e Anthropic | Identifique origem, horário, atraso, indisponibilidade e fallback de cada dado. Preserve o digest existente. Verifique quais informações seriam conhecidas no instante de cada decisão. |
| `docs/specs/`, `tests/CryptoDash.Application.Tests/`, `frontend/src/` | Cruze cada alegação de prontidão com código e evidência executada. Rode `dotnet test CryptoDash.sln` e, em `frontend/`, `npm ci`, `npm test` e `npm run build`. Registre falhas pré-existentes e comandos indisponíveis. |

Entregue uma matriz curta com capacidade, evidência (arquivo e símbolo), estado, decisão de reuso, lacuna e teste de aceite. Diferencie o que foi observado no código, exercitado localmente e confirmado em integração. Avance da auditoria para a implementação na mesma execução sempre que houver trabalho independente disponível.

## 2. Estude a Day Trader Skill pelo código

Use o repositório `Jakeschincariol/day-trader-skill`. Identifique o commit examinado e a licença antes de incorporar material. Leia os módulos, scripts e testes como código de terceiros. Para cada promessa, ligue a documentação a uma implementação e a uma evidência reproduzível. Registre também dependências de serviços, dados e ações manuais. [Repositório da skill](https://github.com/Jakeschincariol/day-trader-skill)

Comece por `trader-scanner`, `trader-entry`, `trader-exit`, `trader-budget`, `trader-risk`, `trader-broker` e `trader-timemachine`. O verificador de risco consultado restringe os ativos a ações e ETFs. O simulador reamostra sessões do pregão americano e pode contabilizar um gap no stop como perda de apenas 1R. O fluxo documentado usa aprovação por ordem e exemplifica a execução com Alpaca. Avalie quais regras merecem implementação nativa em C#, quais dependem da microestrutura da Binance e quais só fazem sentido para ações. Mantenha os componentes de corretagem dessa skill fora da execução autônoma. [Verificador de risco](https://github.com/Jakeschincariol/day-trader-skill/blob/main/trader-risk/check.py) · [Simulador](https://github.com/Jakeschincariol/day-trader-skill/blob/main/trader-timemachine/timemachine.py)

## 3. Implemente primeiro uma operação virtual rastreável

Use BTC/USDT, candles de 1 hora e uma regra de tendência determinística como cenário inicial de engenharia. Defina e versione a regra de entrada, saída e aquecimento antes de medir resultados. Mantenha par, intervalo, saldo virtual, taxas e slippage configuráveis. Esses parâmetros são hipóteses de teste.

1. **Mercado.** Importe candles públicos da Binance com paginação ou arquivos históricos verificáveis. Armazene praça, par, intervalo, unidade de volume, tempos em UTC e versão do conjunto de dados. Normalize a unidade do timestamp da fonte. Complemente o histórico com o stream público. Detecte lacunas, eventos repetidos, atrasos e reconexões. Recomponha a janela antes de liberar novas entradas. [Dados históricos oficiais](https://github.com/binance/binance-public-data) · [Documentação Spot](https://github.com/binance/binance-spot-api-docs)
2. **Decisão.** Ao fechar um candle, calcule indicadores e produza COMPRAR, VENDER ou AGUARDAR com ID de correlação, versão da estratégia, horário e razões derivadas dos dados. Registre a decisão de risco separadamente. Um sinal de venda em Spot pode reduzir apenas a quantidade disponível.
3. **Execução simulada.** Uma intenção autorizada gera ordem virtual, reservando caixa ou ativo de forma atômica. Modele preenchimento, comissão, saldo livre e bloqueado e resultado realizado e em aberto. Persista valores monetários com precisão adequada. Reprocessar o candle ou reiniciar o worker deve preservar uma única operação econômica.
4. **Interface.** Entregue uma rota acessível pela navegação atual. Ao selecionar uma operação, o operador deve ver candle e horário do sinal, regra acionada, cálculo do risco, ordem, execuções, taxas e efeito no saldo. Uma decisão bloqueada também precisa ter motivo consultável.

**Aceite da primeira entrega.** Faça a demonstração com um trecho histórico fixo, identificável e reproduzível que contenha entrada e saída. Compare o saldo final e as comissões com um cálculo independente. Repita o último evento e reinicie o processo. Os lançamentos e o saldo devem coincidir com a primeira execução. Mostre também uma entrada bloqueada e uma perda de conexão. Identifique na tela se a fonte é replay ou mercado em tempo real.

## 4. Evolua por evidência

| Etapa | Entrega e critério de aceite |
| --- | --- |
| Backtesting | Rode o mesmo código de decisão e risco sobre anos de histórico quando disponíveis. Use apenas informações disponíveis até a decisão. Para sinais no fechamento, permita execução a partir do próximo evento elegível. Documente spread, slippage, latência, liquidez, taxas e tratamento conservador de stop e alvo tocados no mesmo candle. Grave snapshot dos dados, versão, parâmetros e seed quando aplicável. Repita o teste e obtenha o mesmo livro de execuções. |
| Paper trading 24/7 | Execute estratégias em carteiras virtuais independentes usando mercado corrente. Adicione uma segunda estratégia, como reversão à média, e compare ambas no mesmo período. Confira a recuperação após reinício, isolamento de caixa e posições, ausência de duplicação e atualização da interface. |
| Pesquisa e seleção | Registre hipóteses e critérios de aprovação antes de otimizar. Separe treino, validação e período final intocado em ordem cronológica. Use walk-forward, custos adversos e comparação com comprar e manter no mesmo ativo, moeda e capital. Publique resultado líquido, drawdown, amostra e incerteza. Resultado negativo ou inconclusivo é uma conclusão válida. Alteração de parâmetro cria nova versão e reinicia a validação. |
| Ampliação das estratégias | Mapeie scalping, day trading e swing por horizonte e grid, tendência, reversão, breakout, momentum, arbitragem estatística e notícias por regra. Para cada candidata, registre necessidade de dados, custos e viabilidade em Spot. Implemente e compare candidatas onde os dados sustentarem o teste. Para arbitragem, modele cada perna e risco de execução. Para notícias, use o instante de disponibilidade. Classifique candidatas sem evidência como experimentais. |
| Execução Binance | Implemente o adaptador Spot com ambientes e credenciais isolados. Exercite o ciclo na Spot Testnet quando houver credenciais próprias desse ambiente, incluindo rejeição, execução parcial, cancelamento, stop-loss, take-profit e conciliação. Conserve testes de contrato locais para os casos difíceis de provocar na testnet. Registre com precisão quais cenários foram verificados na corretora. |
| Operação contínua e Maestri | Exponha saúde dos feeds e workers, atraso do último evento, divergências, custos e um relatório diário idempotente. Inspecione o contrato existente do Maestri antes de conectá-lo. Se estiver indisponível, entregue a interface de integração testada localmente e identifique a dependência pendente. |

## 5. Risco, execução e emergência

O Risk Manager e o Trader são código determinístico. Antes de aumentar exposição, exija limites explícitos de perda por operação e por dia, exposição por ativo e total, drawdown, número de ordens e validade do preço. Considere reservas e ordens concorrentes da mesma conta. Use metadados atuais do símbolo para preço, quantidade, valor mínimo e tipos permitidos. Uma divergência material, limite ausente ou dado vencido bloqueia novas entradas. Trate o risco de saídas parciais e de proteção rejeitada.

Persista a intenção e seu identificador antes do envio. Um timeout após envio deixa a ordem com estado desconhecido. Consulte a corretora e reconcilie antes de tentar novamente. Prove com teste o caso em que a bolsa aceita a ordem, a resposta se perde e o processo reinicia. Lance cada execução uma vez, inclusive quando o mesmo evento chega por stream e por consulta REST. Trate a comissão na moeda efetivamente cobrada. Registre transferências e operações externas como diferenças a investigar.

O botão de emergência deve persistir no servidor, sobreviver a reinícios e impedir novas entradas de todas as estratégias da conta. Ao acioná-lo, cancele entradas pendentes, preserve saídas protetoras válidas e reconcilie ordens em trânsito. Mostre o que foi cancelado, o que continua exposto e quais proteções têm confirmação da corretora. Liquidação é uma ação explícita separada. Teste a corrida entre pausa e envio. Retomada exige ação autenticada e reconciliação concluída.

Construa e teste o caminho de live com produção desabilitada por padrão. A autorização para desenvolver e testar esta plataforma abrange histórico, paper e testnet. Ativação com dinheiro real exige autorização explícita do operador para conta, capital, versão da estratégia e limites. Depois de ativada, a execução dentro desse mandato é automática. Use permissões mínimas, sem saque, e mantenha segredos fora de logs e prompts.

## 6. Especialistas e custo

| Responsabilidade | Implementação esperada |
| --- | --- |
| Market Scanner e Technical Analyst | Ingestão, filtros e indicadores calculados por código. |
| News Analyst e Sentiment Analyst | Fonte e horário em cada evidência. Use LLM para interpretar eventos relevantes, com cache e teto de gasto. Registre indisponibilidade e impacto sobre estratégias dependentes. |
| Whale Tracker | Diferencie transferências on-chain de negócios grandes observados na exchange. Informe fonte, cobertura e limitações de atribuição. Uma fonte ausente deixa esse agente indisponível. |
| Quantitative Analyst e Strategy Manager | Calcule retorno esperado líquido, tamanho da amostra e desempenho por regime. Selecione apenas versões aprovadas segundo regras registradas. |
| Risk Manager, Trader e Auditor | Autorize, execute e confira em etapas independentes, unidas pelo mesmo ID de correlação. As permissões de LLM e de pesquisa ficam fora do caminho de envio de ordens. |
| Performance Manager e Strategy Researcher | Gere relatório diário, compare estratégias, suspenda entradas por critérios predefinidos e coloque novas versões na fila de testes. Preserve a gestão de posições já abertas. |

Meça chamadas, tokens, preço por modelo, taxas de negociação e infraestrutura separadamente. Exiba custo observado, projeção mensal e premissas. Trate R$ 20–300/mês como hipótese inicial de orçamento. Informe também quais funcionalidades operam com custo de IA igual a zero.

## 7. As três telas da mesa

Construa uma identidade própria no frontend existente. Use as referências visuais para orientar a densidade de informação e a prioridade das ações. Todos os valores exibidos devem vir de dados rastreáveis. Estado vazio, conexão interrompida, histórico insuficiente e dado atrasado precisam ser distinguíveis. Mostre sempre ambiente, conta, moeda, fuso e horário da última atualização.

| Tela | O que o operador precisa conseguir fazer |
| --- | --- |
| Mesa de operações | Selecionar par e intervalo no gráfico de candles, inspecionar sinais e justificativas, ver sentimento com fonte e horário, posições abertas, ordens pendentes e proteções. Ver exposição, limite restante, estado dos agentes e acionar a pausa de emergência. |
| Laboratório de estratégias | Escolher versão, ativo, período, saldo, custo e parâmetros de risco. Rodar e reproduzir um backtest, comparar patrimônio com benchmark, examinar drawdown, P&L mensal e cada operação. Mostrar amostra, cobertura e janela fora da amostra. |
| Desempenho | Consultar patrimônio e saldo disponível, P&L líquido diário, semanal, mensal e anual, posições abertas e encerradas, ranking por estratégia, acerto, expectativa por operação, drawdown, exposição e custos de negociação e IA. Permitir abrir os lançamentos que compõem cada indicador. |

Use PT-BR e valores na moeda indicada. Separe aporte de lucro e apresente conversões BRL/USDT com fonte e horário. Chame um indicador de “probabilidade” apenas quando houver evento-alvo, horizonte e calibração fora da amostra. Em telas estreitas priorize ambiente, risco, posições e emergência. Verifique a navegação, o teclado e as três telas com a API em execução.

## 8. Como encerrar cada incremento

Execute build e testes aplicáveis. Valide migrations em banco de teste com dados do esquema anterior. Entregue arquivos alterados, comandos reais de reprodução, resultado observado e pendências com causa. Mantenha um registro curto no repositório para que outro agente retome do último incremento verificado. Se faltar acesso externo, conclua o trabalho local independente e declare precisamente a validação restante. Termine com uma demonstração executável e um parecer por ambiente sobre o que está pronto, bloqueado ou ainda sem evidência.
