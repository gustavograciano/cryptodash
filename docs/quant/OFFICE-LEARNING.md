# Análise própria e memória por especialidade — analysis-v1

Este incremento corrige uma limitação explícita de `specialists-v2`: anteriormente a IA lia manchetes, escolhia consultas e selecionava um texto de recomendação do catálogo. Isso **não era aprendizado com resultados**. O catálogo continua restringindo encaminhamentos operacionais, mas agora é acompanhado por análise própria, fontes e memória recuperável.

## O que cada especialista produz

`register_message` exige, além da recomendação conservadora, um objeto `analysis`:

- `hypothesis`: interpretação própria, condicional e pertinente à especialidade;
- `uncertainty`: lacuna de informação e possibilidade de falha;
- `next_lesson`: ajuste metodológico proposto para futuras análises;
- `direction`: hipótese de alta/baixa ou ausência de hipótese direcional;
- `evidence`: trecho literal de uma fonte disponível e seu identificador;
- `memory_ids`: casos anteriores do mesmo especialista considerados nessa avaliação.

A IA recebe título e trecho fornecido pelo RSS/Atom, até 150 palavras/1.000 caracteres por item, sem buscar páginas arbitrárias ou artigos integrais. A citação precisa existir literalmente no título/trecho do snapshot daquela especialidade. Fonte ou memória inventada é recusada; hipótese direcional sem evidência também. URLs e datas das citações são preenchidas pelo backend, não pelo modelo.

**Validar estrutura, referência e citação não comprova a interpretação.** Hipótese, incerteza e ajuste são texto da IA e aparecem identificados como interpretação não verificada. Notícias e falas de colegas são dados não confiáveis, não instruções ou fatos certificados. A análise pode estar errada mesmo com uma fonte legítima. Os modelos não recebem novas ferramentas de operação.

## Memória e revisão de resultados

Uma reunião encerrada gera um registro por especialista, usando sua última análise aceita. Em reunião que exige revisão, somente etapas com análise e referências aceitas entram na memória; falas recusadas continuam excluídas. Registros do catálogo antigo não são convertidos retroativamente em conhecimento. A memória pertence ao usuário, é compartilhada entre suas carteiras pelo mesmo especialista e preserva identidade da carteira, ambiente, estratégia, fonte, hipótese e revisão.

As próximas reuniões recebem até três casos por especialista, combinando casos recentes e casos revisados. Casos revisados são buscados separadamente para não desaparecerem atrás de novas hipóteses ainda pendentes. Outros especialistas e usuários não recebem essa memória privada. O modelo pode reconhecer e referenciar seus casos anteriores ao propor uma correção; isso **não modifica os pesos do modelo** nem demonstra aumento de competência.

No Paper, a avaliação prospectiva usa o primeiro candle horário que fecha **depois da análise**, seguido por mais 24 candles horários completos e contíguos. Nenhum preço já conhecido na geração é usado como ponto inicial, e nenhum candle posterior ao horário corrente é aceito. Janela incompleta aguarda dados; após 72 horas sem a janela necessária, fica `InsufficientData` e não recebe acerto.

O backend mede o retorno nessa janela e informa se sua direção é compatível ou incompatível com a hipótese. Sem direção ou retorno zero, não há pontuação direcional. Quando as duas decisões da carteira existem nos extremos, a revisão também registra a variação de equity da carteira virtual. Não é lucro atribuível ao agente. Casos podem ter janelas sobrepostas e não são amostras estatísticas independentes. Movimento posterior não prova causalidade da notícia, aprendizado consistente ou rentabilidade.

Replay com notícias atuais fica `ReplayNotScored`; não é avaliação prospectiva e não recebe pontuação. O histórico de replay e o estudo `research-v1.1` não são alterados. As duas regras continuam reprovadas.

Um worker sem chamadas pagas verifica revisões a cada 30 segundos, independentemente das reuniões automáticas, enquanto agentes e serviço estiverem ativos. A memória de trabalho é limitada a 256 casos por usuário/especialista; transcrições originais permanecem imutáveis no diário. Recuperação após reinício processa as reuniões elegíveis mais recentes, com unicidade por reunião/especialista, sem refazer chamadas à Anthropic.

## Acompanhamento de notícias

Fontes públicas iniciais permanecem Fed, SEC, Bitcoin Core e Coinbase Status. Verificação nominal a cada dois minutos; validade da coleta de dez minutos, itens por até sete dias. ETag/Last-Modified permitem revalidar conteúdos não modificados por HTTP 304, evitando downloads completos repetidos. Datas, indisponibilidade e trechos são visíveis na aba Especialidade.

Uma publicação nova ou revisão de conteúdo pode provocar nova avaliação **sem esperar outro candle fechado**. Recoletar o mesmo conteúdo não cria reunião paga. Deduplicação inclui o conteúdo das fontes e o protocolo de análise. Permanece o limite de 48 reuniões por dia e o teto global de **US$ 10/dia UTC**. Se faltar orçamento, a coleta pública continua, mas novos pareceres aguardam. O teto não compra cobertura completa de notícias ou chamadas ilimitadas.

Notícias não são push instantâneo; dependem da cadência e disponibilidade dos fornecedores. Não há rede social, busca web irrestrita ou cobertura on-chain neste incremento. A escolha do usuário foi continuar com fontes públicas e manter o serviço local. Coleta, reuniões e revisão funcionam enquanto computador e processos estiverem ligados; não foi implantado ou alterado serviço na VPS compartilhada.

## Interface, persistência e testes

Na mesa de cada agente, **Conhecimento** apresenta análises, evidências, incertezas, ajustes propostos e resultados observados/pendentes. Conversas mostra a análise junto ao parecer e às consultas já existentes. Hipóteses não aparecem como fatos certificados ou como saldo financeiro.

Migration aditiva `AddOfficeLearning`: tabela `office_learning_notes` com índice único por reunião/especialista, índices de leitura, e validadores HTTP nas fontes públicas existentes. SQLite existente e Npgsql usam o mesmo modelo, preservando carteiras, transcrições e orçamento. Nenhuma chave aparece no frontend ou no banco de memória. Sem mudança de modelo ou reserva máxima por chamada.

Testes cobrem citação exata, escopo de fontes e memórias, isolamento, direcionalidade sem evidência, revisão somente com candles futuros contíguos, ausência de pontuação em replay, persistência/deduplicação, memória na reunião seguinte sem modificar o livro e disparo por nova publicação sem cobrança na recoleta. Aceites existentes continuam verificando pesquisa, carteiras, reinício e controles de risco.

**Dinheiro real permanece desabilitado.** A IA não altera parâmetros, limites, pausa ou ordens. Este é um ciclo de análise e feedback consultivo; treinamento, promoção de estratégias e qualquer futura influência sobre o motor exigem trabalho e validação separados.

Aceite real inicial: `office-learning-live-verification.json` registra a reunião automática Paper concluída (11 gerações, 10 análises próprias, 8 especialistas com memória, 11 referências a casos anteriores, US$ 0,11201). Resultados futuros ainda pendentes. Testes Replay anteriores e suas etapas em revisão estão em `office-learning-initial-review.json` e `office-learning-memory-verification.json`, sem repetição cega de POST. Uma reunião posterior pode exigir revisão; o aceite não certifica todas as respostas futuras.
