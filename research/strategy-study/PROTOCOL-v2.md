# Revisão 2 — desenvolvimento apenas, 08/12/2026

Esta revisão corrige o estudo recebido após auditoria. O desenvolvimento e seus resultados antigos já foram vistos. Portanto esta revisão é exploratória e não prova pré-registro anterior ao estudo original. A política, código e testes serão congelados e publicados antes de executar os dados na revisão 2. O arquivo `freeze.json` fixa seus hashes. Qualquer mudança posterior exige novo registro anterior à reexecução.

## Dados e fronteira

Só os vinte CSV gzip de `legacy/data/dev`, com os hashes do pacote recebido. Pares e universo elegível continuam os mesmos. O corte exclusivo é 01/01/2025 UTC, incluindo a verificação do fechamento da última barra. A cópia não inclui holdout, e os comandos bloqueiam leituras de caminhos contendo holdout e chamadas de rede. Nenhum script busca o conjunto lacrado nem oferece opção para habilitá-lo. Não executar o utilitário legado de reconstrução de brutos.

## Regras corrigidas

Mesmas grades de sinais: 81 configurações horárias elegíveis, 57 configurações diárias e 15 procedimentos adaptativos walk-forward, descritos em `policy.json`. Os outros sete ativos continuam UNKNOWN e bloqueados; suas 189 configurações bloqueadas são registradas separadamente e não participam da seleção. O indicador de amplitude usa apenas a cesta fixa recebida, não o universo histórico integral do mercado.

Sinais usam candles fechados. Ordens entram na abertura seguinte, com sinal e indicadores anteriores; não entram após barra ausente ou em barra sem volume. Uma carteira contínua conserva caixa, posição e stop entre as janelas. A troca de variante que exige flat executa uma venda com custos; mesma direção conserva a posição e seu stop. Treinos começam com caixa normalizado e terminam liquidados no último fechamento conhecido ANTES do primeiro candle de teste. Não há retorno de treino terminando na primeira abertura do teste.

Taxa de 0,10% e slippage adverso de 0,05% são cobrados separadamente, em ambas as pontas. Quantidades contínuas, sem alegar filtros reais de lote Binance. Stop/alvo são ancorados no fechamento do sinal, como no estudo recebido. O livro registra R nominal, R líquido planejado na execução e R realizado, sem prometer alvo líquido exato de 2R após gaps e custos. Entradas já além do stop/alvo são recusadas. Stop tem prioridade se stop e alvo forem tocados na mesma barra. Gaps são executados na abertura observada.

Todas as estratégias negociadas usam uma posição máxima, sem alavancagem, 1% de risco planejado por entrada incluindo custos e trava de NOVAS entradas após perda realizada líquida de 3% do patrimônio de abertura do dia UTC. As proteções continuam. Gaps podem exceder o risco planejado. Nas famílias diárias, o stop comum é ATR14 × 1,5, valor fixado a partir da regra já existente do guia, sem otimização. A saída de lucro continua pelo indicador, sem impor alvo novo às famílias. Após stop, um novo sinal fechado pode reabrir na próxima barra, sem reentrada na mesma barra.

Marcação a mercado no fechamento. Entrada inicial e liquidação terminal são cobradas; estratégia e hold usam exatamente primeira abertura e último fechamento do mesmo intervalo. Drawdown inclui o patrimônio inicial, inclusive em séries curtas ou constantes. O benchmark hold permanece integral, sem o overlay de risco; essa diferença de exposição deve ser declarada.

Cada entrada também fica limitada ao saldo restante do orçamento diário de perda realizada. Os limites são planejados e não garantem execução exata em gaps.

## Walk-forward

Mantidos warmup de 200 dias, treino de 730 dias e teste de 182 dias (dias, não meses exatos), com última janela parcial até o fechamento final de 2024. Cada treino simula a variante com caixa próprio e limites, incluindo custos nas pontas, usando apenas barras observáveis antes da decisão. Escolha pelo maior Sharpe de treino, desempate pela ordem da grade congelada. O OOS usa uma única carteira contínua por família e ativo. O início varia conforme a disponibilidade de cada ativo; hold pareado nas mesmas datas.

## DSR e decisão

Limiares preservados: retorno líquido positivo, Sharpe diário anualizado por raiz de 365 maior que hold pareado, DSR >=0,95, drawdown menor em magnitude que hold. Não afrouxar depois de executar.

A leitura principal usa os 153 ensaios elegíveis registrados (81 guia +57 fixos diários +15 seletores adaptativos), incluindo explicitamente a avaliação de famílias que também foram comparadas. A contagem bruta é conservadora e não é apresentada como estimativa de 153 testes independentes. A variância populacional é calculada sobre TODOS os 153 Sharpes diários não anualizados, sem excluir os resultados ruins do guia. Janelas históricas distintas são declaradas no registro; este é um ajuste exploratório de busca heterogênea, não certificação exata de significância ou independência.

As leituras com N=138 e variância apenas das 57 diárias ficam identificadas como sensibilidades diagnósticas e NÃO liberam aprovação. Todos os cálculos usam precisão completa; arredondamento só no relatório. A fórmula do DSR segue Bailey e López de Prado (2014), com casos degenerados explícitos e nenhuma escolha automática de variância/N para fazer uma estratégia passar.

Nada nesta revisão abre ou autoriza abrir o holdout. Mesmo uma candidata numérica deve passar por revisão do protocolo e da evidência. TSMOM L60 já foi explorado e não apaga a busca anterior. Dinheiro real e Testnet continuam desabilitados; o estudo não chama APIs de IA nem altera o teto de US$ 10/dia do runtime.
