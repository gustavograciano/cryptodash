# Calibração por grupos e dependência — v1, 08/12/2026

Publicar protocolo, implementação, testes, grupos e hashes no GitHub ANTES de executar qualquer teste desta calibração. Dados e auditoria anteriores já foram vistos. Este registro é anterior aos novos testes, mas não é pré-registro anterior à pesquisa histórica. Qualquer correção exige emenda publicada antes de nova execução; nunca escolher grupos, seeds ou blocos após ver qual candidata passa.

## Escopo e limites intactos

Calibração estatística separada, sem novos trades ou estratégias. Os 158 ensaios, retornos, motores, critérios financeiros e resultados dos estudos anteriores permanecem imutáveis, inclusive REJECT da semanal L60. Nenhuma migração retroativa do resultado original, abertura de holdout, operação real, Testnet ou ativação prospectiva. Limiares preservados: DSR >=0,95, retorno líquido >0, Sharpe >hold pareado e DD menor. Não excluir tentativas ruins nem trocar referência de hold. Dinheiro real/Testnet desabilitados, teto de IA US$10/dia UTC intacto, pesquisa offline com zero chamadas de IA.

## Universo e grupos definidos por desenho

Usar o registro publicado no commit pai 3d64350, com todos os 153 ensaios antigos e cinco casos semanais/controlados. Grupos por **ativo + família de sinal**, sem consultar performance: os 27 guias de cada ativo formam `guide_breakout_1h`; as famílias `trend_sma`, `tsmom`, `donchian`, `meanrev`, `regime` mantêm cada um dos três ativos separado. Fixos e adaptativos pertencem à mesma família; os cinco casos novos pertencem a BTCUSDT/tsmom, inclusive controle diário, sensibilidades e stress de custos. Total fixo: 18 grupos e 158 IDs, nenhum descartado. `groups.json` materializa a associação antes dos testes.

Somente retornos já publicados, nunca preços ou caminhos do conjunto lacrado. Para estimar a dependência, usar a interseção temporal conhecida: 20/01/2022 a 31/12/2024, 1.077 dias UTC consecutivos presentes nos 158 casos. Sem preencher ausências. Essa janela é fixada pela cobertura comum, não pela rentabilidade. Os scores novos se referem EXCLUSIVAMENTE a essa janela de calibração; não são substitutos do DSR histórico sobre 1.764 dias ou comparação nova de desempenho financeiro. Todos os resultados históricos completos permanecem como publicados.

## Nulo conjunto e studentização

Construir matriz X de retornos diários líquidos, dias ×158. Subtrair a média de cada coluna para representar Sharpe verdadeiro zero sob o nulo; não usar a dispersão entre médias econômicas de famílias diferentes como variância de estimação. Reamostrar **os mesmos índices de dias em todas as colunas**, por bootstrap circular com blocos fixos de 14 dias e último bloco truncado. Isso preserva a dependência transversal observada e a dependência temporal dentro dos blocos. Não embaralhar estratégias separadamente. Hipótese de estacionariedade/localidade do bootstrap continua sendo uma limitação.

Calibração: 5.000 caminhos, seed 2026120801; validação condicional: outros 5.000, seed 2026120802. Batch 20, sem guardar um tensor de preços ou instalar bibliotecas localmente. Calcular Sharpe diário em cada amostra. Erro-padrão de cada coluna é o MAIOR entre desvio amostral dos Sharpes no bootstrap e erro-padrão analítico PSR com assimetria/curtose da janela observada. Isso evita reduzir o erro analítico anterior. Dividir Sharpes observados e nulos pelo mesmo erro-padrão por coluna.

Qualquer coluna com variância observada nula ou valores inválidos interrompe a execução. Draws nulos degenerados recebem score zero e são contados; se houver algum, a calibração fica inválida, sem reamostrar silenciosamente até passar.

## DSR de diagnóstico por grupo e proteção da busca global

Para cada grupo, calcular o máximo studentizado por draw de calibração. Referência de seleção = maior entre zero e média desses máximos + z(0,99) × erro-padrão da média Monte Carlo. DSR de diagnóstico do caso i = Phi(z observado i − referência de seu grupo). É uma extensão studentizada/empírica inspirada no PSR/DSR, não a fórmula analítica canônica com uma nova variância escolhida. Todos os IDs e referências ficam persistidos.

Além de DSR por grupo >=0,95, exigir proteção **global** contra seleção entre os 158: em cada draw nulo, obter o máximo studentizado sobre TODOS os casos e grupos. Para um score observado, contar quantos máximos globais são >=ele (empates contam contra a candidata). Usar o maior entre p=(k+1)/(B+1) e o limite superior binomial exato Clopper–Pearson de 99% para k/B. Confiança global =1−p conservador. Exigir também confiança global >=0,95. Assim, separar grupos não cria 18 oportunidades independentes com 5% de erro cada. Correlação entre grupos é mantida no máximo conjunto. Não escolher um N efetivo menor para aprovar: a aproximação linear do apêndice 3 do artigo, por correlação média, fica apenas diagnóstica.

## Validar a calibração antes de qualquer uso

Na validação condicional com seed independente, aplicar as referências e distribuições fixadas pelo primeiro conjunto. Contar a fração de draws que aprovam QUALQUER um dos 158 casos em AMBOS os testes. Exigir limite superior Clopper–Pearson unilateral de 95% dessa taxa <=0,05. Isso verifica controle condicional ao nulo reamostrado; não prova controle real fora da amostra.

Aplicar a mesma camada de seleção a cinco nulos sintéticos de estatísticos, sempre 5.000 draws para calibrar e outros 5.000 para validar, seeds sequenciais fixas a partir de 2026120810: normal independente; normal com correlação 0,8 dentro do grupo e 0,25 entre grupos; quase duplicados com correlação interna 0,99 e externa 0,25; estrutura agrupada com fator de escala t5 compartilhado e variância unitária; estrutura normal agrupada com sinais alternados para criar correlações negativas. Esses testes verificam a camada de seleção sob distribuições nulas conhecidas, não a estimação do nulo a partir de um mercado. Mesma exigência de erro global superior <=5%, sem escolher o cenário favorável.

Calibração fica `CONDITIONAL_PASS_RESEARCH_ONLY` somente se não houver degeneração e TODAS as seis validações passarem. Qualquer falha =>`REJECT_CALIBRATION`, com scores apenas diagnósticos; não ajustar o teste depois para obter PASS. Nenhuma estratégia é homologada por esta etapa. Validação independente nova e protocolo futuro continuam necessários.

## Reprodutibilidade e referências

Persistir protocolo/hash, grupos, correlação, scores dos 158 casos, referências dos 18 grupos, amostras de estatísticos nulos, curvas dos máximos, contagens/taxas/intervalos de erro e relatório legível. CI reproduz com decisões/IDs exatos e tolerância numérica 1e-9; testes mecânicos com amostras pequenas comparam bootstrap otimizado à indexação ingênua. Preservar os congelamentos pais e os registros históricos byte a byte.

Referências: [Bailey e López de Prado, DSR (2014), equações 1–2 e apêndice 3](https://www.davidhbailey.com/dhbpapers/deflated-sharpe.pdf); [White (2000), nulo conjunto e busca](https://users.ssc.wisc.edu/~behansen/718/White2000.pdf); [Romano e Wolf (2005), studentização e dependência conjunta](https://www.econ.uzh.ch/dam/jcr:ffffffff-935a-b0d6-ffff-ffffa286d4d1/etca.pdf). Esta implementação NÃO alega reproduzir integralmente Reality Check, SPA ou o algoritmo stepdown desses trabalhos; é a calibração própria definida acima, com verificações e limites explícitos.
