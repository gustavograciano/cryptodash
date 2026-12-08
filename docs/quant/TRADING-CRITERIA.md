# Critérios de Nova, Lyra, risco e coordenação

`paper-criteria-v1` é um contrato experimental do mandato `news-memory-paper-v1`. Usa o snapshot técnico horário fechado, as fontes públicas e os casos próprios persistidos. Não é estratégia validada, não promove as duas regras históricas reprovadas e não autoriza dinheiro real.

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
