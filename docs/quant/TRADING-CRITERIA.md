# Critérios de Nova, Lyra, risco e coordenação

`paper-criteria-v1` é um contrato experimental do mandato `news-memory-paper-v1`. Usa o snapshot técnico fechado no período registrado (1h ou 15m), as fontes públicas e os casos próprios persistidos. Não é estratégia validada, não promove as duas regras históricas reprovadas e não autoriza dinheiro real.

## Gatilhos observáveis

| Especialista | Candidato BUY | Candidato SELL | HOLD técnico |
|---|---|---|---|
| Nova | Novo cruzamento: rápida anterior ≤ lenta anterior; rápida atual > lenta atual | Novo cruzamento: rápida anterior ≥ lenta anterior; rápida atual < lenta atual | Sem novo cruzamento ou indicadores inválidos/atrasados |
| Lyra | Fechamento ≤ banda inferior | Fechamento ≥ banda superior | Fechamento dentro das bandas ou indicadores inválidos/atrasados |

Na carteira em andamento permanecem SMA 5/20 e envelope percentual de ±1% da SMA 20. As bordas são inclusivas. Somente candles fechados entram nos cálculos. O sinal de Nova pertence ao fechamento que produziu o cruzamento; estar acima/abaixo, isoladamente, não o renova. Um fechamento interior às bandas remove o candidato de Lyra. Propostas e notícias continuam sujeitas à validade temporal já existente; não há execução retrospectiva.

Esses gatilhos são hipóteses de engenharia próprias deste incremento. A saída pela banda superior não altera a saída pela média da estratégia clássica de reversão, que continua independente e reprovada na pesquisa publicada. SELL é Spot, limitado ao BTC livre; não há venda descoberta. Nenhum especialista cria ordens diretamente.

## Notícias e memória

Cada avaliação estruturada declara ação, efeito da notícia, uso da memória e motivo. O backend valida as combinações, os IDs e a direção. A interpretação da notícia e a lição continuam sendo texto da IA, não uma classificação financeira certificada.

- Havendo itens pertinentes de Bitcoin, é exigida citação literal de um item do snapshot daquele especialista. Relevância lexical é aproximada; não comprova impacto ou causalidade. Uma notícia `Supports` ou `Neutral` pode acompanhar o gatilho. `Conflicts` mantém HOLD e exige a notícia citada; ausência genérica de pronunciamento do Fed não é evidência contrária admissível.
- Havendo caso próprio anterior, a análise cita seu ID. O caso deve ser do mesmo usuário, especialista, carteira, símbolo BTCBRL, ambiente Paper e mandato, anterior à reunião. Casos de outra carteira, outro agente ou futuros ficam fora do enum permitido.
- `Pending` pode ser `Considered`, com incerteza explícita. Não demonstra acerto e não é veto por imaturidade. `AdverseReviewed` só pode sustentar cautela se o caso citado for Reviewed com DirectionMatched falso. Isso é comparação direcional, não perda financeira atribuída ao agente.
- Sem notícia pertinente ou memória própria anterior, uma proposta tecnicamente candidata aguarda com `NoRelevantNews` ou `MemoryUnavailable`. Não se fabrica uma referência para liberar uma operação.

Motivos: `TechnicalUnavailable`, `NoTechnicalTrigger`, `CriteriaMet`, `NewsConflict`, `AdverseReviewedMemory`, `NoRelevantNews` e `MemoryUnavailable`. Um gatilho ausente produz HOLD mesmo que os outros insumos existam; os insumos considerados continuam registrados.

## Aegis e Orion

Aegis e Orion recebem os pareceres aceitos de Nova e Lyra daquela reunião. Um HOLD de uma função não exige que a outra desista de um gatilho elegível. Propostas BUY e SELL simultâneas na mesma carteira resultam em `ConflictingSetups`.

Sem proposta elegível, a razão é `NoEligibleSetup`. Dados operacionais inválidos produzem `OperationalRisk`. Com candidato, dados válidos e evidências próprias disponíveis, Aegis usa `RiskAllowed`/AllowPaperExperiment ou fundamenta a recusa em notícia contrária ou caso revisado incompatível. A autorização segue condicional aos limites do motor; não substitui conciliação, saldo, exposição, perda, drawdown, intervalo, quantidade mínima ou teto de ordens.

Orion final precisa do seu próprio caso anterior e de notícia citada, além do parecer especializado elegível. Só pode propor a ação compatível com esse parecer; direção é Up para BUY, Down para SELL e Uncertain para HOLD. Veto de Aegis gera `RiskVeto`. Não há motivo livre de espera que substitua o contrato por uma espera indefinida pelo Fed. Um pronunciamento macro pode ser contexto relevante quando presente, mas sua ausência não é uma pré-condição universal para operar.

O schema restringe ações, motivos e referências. Resposta incompleta, referência inválida ou combinação incompatível é recusada e preservada para revisão. A checagem de ausência do Fed é estreita, não um verificador semântico completo. Citação e enquadramento formal não provam a qualidade da interpretação da IA.

## Continuidade e auditoria

Contrato opt-in por reunião. Contextos antigos sem `criteriaProtocol` mantêm a interpretação anterior. A recuperação e revisão de memória reconstroem o contexto da chamada com os pareceres anteriores ao turno, sem trazer decisões posteriores. O diário de reuniões não é reescrito. A interface separa o candidato técnico, os critérios de confirmação/invalidação e os pareceres efetivamente aceitos.

Sem alteração do saldo inicial de R$ 500 em BTC + R$ 1.000 virtuais, parâmetros financeiros, benchmark, abertura ou fim. O período continua 07/12/2026 17h49:19 → 08/12/2026 17h49:19 de São Paulo. O teto permanece US$ 10/dia UTC, com gastos e reservas duráveis preservados; uma virada de dia UTC não apaga o consumo do dia anterior. Modelo, reserva conservadora, saída de 1.024 tokens e ausência de retry automático de POST pago desconhecido permanecem iguais. Coleta nominal a cada dois minutos e reuniões automáticas ordinárias de uma em uma hora. Dinheiro real e Testnet continuam desabilitados. A observação de 24h contém mudanças de software e não valida rentabilidade ou aprendizado.

## Motivo executável e texto livre

O motivo principal de novas intenções vem do código de critério validado pelo backend. A hipótese livre da IA permanece preservada e acessível separadamente, com alerta quando sugere uma dependência genérica do Fed ausente das regras. Esse alerta é uma checagem estreita, não uma verificação semântica completa. Não há reescrita de intenções antigas ou promoção de uma reunião recusada. O texto de uma hipótese não pode substituir o gatilho, a revisão de notícias/memória e os controles do motor.

Uma validação inicial foi recusada porque o filtro de falas antigo não reconhecia os novos códigos de motivo. A correção unificou schema, análise e fala pública por contexto da chamada, com regressão no parser HTTP simulado. A reunião anterior permanece NeedsReview e seu custo continua no orçamento.

## Verificação local concluída

Na reunião de validação concluída, Nova e Lyra registraram NoTechnicalTrigger, notícias Neutral e memória própria Considered. Aegis e Orion registraram NoEligibleSetup, com citações próprias. A decisão permaneceu HOLD e não criou ordem. A hipótese livre ainda trouxe dependências genéricas do Fed; os alertas mostram essa divergência e o motivo principal é calculado do código validado. Não se afirma que a qualidade semântica da IA tenha sido resolvida. A abertura, parâmetros e prazo foram comparados com o estado anterior; os gastos dos dias UTC anteriores continuam presentes. [Evidência sanitizada](trading-criteria-live-verification.json).


## Avaliação por gatilho e fase intradiária

`AiPaper:IntradayEnabled=true` ativa `intraday-15m-v1` nas novas reuniões. SMA 5/20 e envelope ±1% permanecem iguais, calculados agora em fechamentos de 15 minutos. O período é uma hipótese explícita de engenharia, não otimização validada. A carteira financeira continua marcada/executada pelo stream público BTCBRL existente; a série de sinal é separada. Não se reescrevem reuniões antigas, saldos, taxas, stops, limites, benchmark nem o encerramento das 24 horas. O resultado acumulado mistura as fases e não serve como comparação controlada entre estratégias.

A cada ciclo automático de 30 segundos, somente um gatilho BUY/SELL no fechamento mais recente e completo pode solicitar uma reunião. Sem gatilho, o painel explica a espera sem cobrar IA. Uma reunião em andamento bloqueia concorrência; o cooldown entre reuniões é de 120 segundos por padrão. O intervalo horário legado deixa de atrasar um gatilho novo. O tempo até a decisão depende da rede e da duração da reunião, sem garantia de execução imediata.

Uma chave persistida por usuário, carteira, série, fechamento e parâmetros impede repetição por atualização de notícias, revisão dos valores, revisão do modelo, falha, clique manual ou reinício. Falha é tentativa consumida naquele fechamento, sem retry cego do POST pago. Notícias e memória continuam analisadas e citadas em cada reunião admitida. Na aplicação, o backend relê a série de 15m; indicador alterado, indisponível ou substituído por novo fechamento recusa a proposta antiga.

A série pública tem cache compartilhado de 30 segundos, renovado na mudança de candle, respostas limitadas a 64 KiB e 22 candles, sem autenticação ou capacidade de enviar ordens. Erro/429 invalida o sucesso anterior, não usa 1h como substituição silenciosa e aguarda nova consulta. O painel compara os indicadores 15m e 1h; não cria segunda carteira nem promete resultado comparativo. API: `technical`, `hourlyComparison`, `autoEvaluation` e seus motivos.

A memória continua sendo revisada prospectivamente sobre a série financeira de 1h e sua janela de 24h; ela não foi convertida em pontuação de lucro intradiário. As duas regras clássicas e o relatório de pesquisa continuam independentes e reprovados. Mantidos orçamento Anthropic global de US$ 10/dia UTC com reservas duráveis, limite persistido de 48 reuniões/dia UTC, seis intenções de ordem/dia e demais gates financeiros. O teto pode encerrar análises antes do final do teste; não se aumenta custo para garantir frequência.

Referência de transporte público: [Binance Spot — Kline/Candlestick data](https://developers.binance.com/en/docs/catalog/core-trading-spot-trading/api/rest-api/market). A validade do indicador é verificada no backend; uma vela em formação não entra na evidência.

A integração envia também um `anyOf` no objeto `decision`, com combinações completas de ação, direção, efeitos, motivo e proposta. `HOLD + Neutral + Considered + CriteriaMet` é inválido quando há candidato BUY/SELL; a incerteza textual não substitui um motivo de veto permitido. O esquema orienta o modelo, e o validador determinístico continua recusando qualquer inconsistência, sem converter uma resposta recusada em compra. O painel distingue tentativa recusada/interrompida de uma decisão HOLD validada. A primeira tentativa intradiária inconsistente foi mantida no diário e não repetida no mesmo candle.

Compatibilidade Anthropic: uniões não são enviadas na raiz de `input_schema`. O envelope `decision` acopla motivo, análise e proposta, enquanto a fala consultiva continua na raiz. Leitura de respostas planas antigas permanece compatível, mas valores conflitantes nos dois níveis são recusados. [Evidência de validação do formato](intraday-schema-verification.json): reprodução HTTP 400 da união na raiz e HTTP 200 dos quatro formatos corrigidos em `/v1/messages/count_tokens`, sem criar mensagens. A reserva de uso não confirmado da tentativa anterior permanece retida. Essa pré-validação não comprova a qualidade de uma análise gerada.

## Verificação local da fase 15m

Na reunião automática `45020e74-cbc5-4cb1-ab51-98eb17a29c33`, após o fechamento de 23h00 de 07/12/2026 (São Paulo), Nova registrou HOLD sem cruzamento; Lyra propôs BUY no extremo inferior com notícia Neutral e memória própria Considered; Aegis final permitiu e Orion confirmou BUY. O motor produziu uma ordem AiMarket e um fill de 0,00055 BTC a R$ 268.148, com taxa virtual de R$ 0,1474814. A execução ocorreu em evento público posterior, sem ordem manual. Isso verifica a integração, não demonstra rentabilidade nem qualidade preditiva. [Evidência sanitizada](intraday-live-verification.json). As duas tentativas anteriores e a reserva de US$ 0,40512 sem uso confirmado foram preservadas.
