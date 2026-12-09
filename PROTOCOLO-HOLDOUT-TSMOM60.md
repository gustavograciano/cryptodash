# Protocolo de pré-registro: BTC TSMOM60 diário, critério B

Versão 0.4 — 09/12/2026. **CONGELADO PARA REVISÃO FINAL; ABERTURA NÃO AUTORIZADA.**

Substitui o rascunho 0.2 fornecido pelo Gustavo. A versão 0.3 foi apenas preparação local sem publicação nem autorização de abertura; esta versão conclui o registro remoto após completar a proveniência/diagnósticos informativos do runner e as dependências da CI, sem alterar hipótese, custos ou critérios B. A escolha **B** foi feita pelo Gustavo antes de qualquer acesso novo ao arquivo lacrado. O contrato de implementação foi escrito localmente antes dos testes de desenvolvimento; o registro remoto final com código e hashes ocorre agora, antes de qualquer ensaio no arquivo lacrado. Resultados de desenvolvimento são exploratórios e já conhecidos. Esta versão não afirma que seu commit remoto antecedeu esses resultados.

Dinheiro real permanece bloqueado, inclusive em eventual aprovação. Nenhuma configuração libera automaticamente paper prospectivo ou Testnet.

## 1. Hipótese única e desvio declarado

BTCUSDT spot, candles diários UTC, origem Binance espelhada por `finom/static-klines`, commit de dados informado no pacote original **`4c7a9053d22d9a77e617cebc47d3817e48fba47d`**. A integridade dos candles é fixada pelos SHA-256 abaixo; não há consulta de rede ao espelho neste runner.

No fechamento do dia t: long se `close[t]/close[t-60] > 1`, estritamente; caso contrário flat. São necessárias **61 barras fechadas**, incluindo t e t−60. Nenhuma decisão usa a abertura seguinte, fechamento futuro, notícia, memória, LLM, analista, treino ou seleção. A abertura seguinte é usada só para executar a ordem já definida e marcar o retorno anterior.

Decisão **diária**, execução na abertura de t+1; sem execução intrabarra. Long/flat, alvo 100%/0%, uma posição no máximo, sem short/alavancagem. Capital inicial USDT250. Não rebalancear enquanto o alvo permanece long. O sinal considera a barra t válida e com volume >0; barra de sinal inválida seleciona flat. A validação integral de dados do §2 tem precedência: OHLC incoerente no arquivo cancela antes das métricas; volume zero numa barra coerente é aceito como dado, mas não autoriza o sinal long seguinte.

**P4 decidido: hipótese pura sem stop, sem 1% de risco por trade e sem trava de 3% de perda diária.** A versão corrigida das famílias históricas tem outra política, com dimensionamento e limites de risco. Seu resultado L60 não é apresentado como se fosse desta hipótese 100/0. Escolheu-se a especificação literal solicitada, sem acrescentar novos filtros ou escolher a configuração pelo melhor resultado. Limites operacionais do motor paper são preservados no produto, sem inseri-los silenciosamente neste teste de pesquisa.

A candidata reprovou no desenvolvimento. O rascunho informava DSR 0,949 com variância pós-hoc e cerca de 3×10⁻¹⁴ com as 138 tentativas originais. A presente candidata foi selecionada a partir do desenvolvimento e recebe uma exceção explícita à exigência antiga de aprovação prévia no desenvolvimento. Nenhuma tentativa anterior é apagada; isso não é um novo histórico de busca com zero tentativas.

## 2. Dados, primeiro dia e último dia

Somente o arquivo futuro `holdout-LACRADO/data/BTCUSDT_1d.csv.gz`, SHA-256 esperado **`ec27919ab13a5761ce1c7a708e00de018ff3e490426a3755a5f50bfc616967ed`**. Esse valor veio do protocolo/manifestações informados pelo usuário; nenhum byte desse arquivo foi lido nesta entrega.

Exigir exatamente 699 linhas, 2025-01-01 a 2026-11-30, índice UTC à meia-noite, datas contíguas, sem duplicatas, preços positivos/finitos, volume finito não negativo e OHLC coerente. Divergência de hash, calendário ou qualidade cancela antes de calcular métricas. Nenhum outro ativo ou arquivo lacrado pode ser lido.

Aquecimento: **61 fechamentos de 2024-11-01 até 2024-12-31, inclusive**, exclusivamente do desenvolvimento BTC diário. Corrige a contagem de 60 do rascunho; a regra de lookback continua 60. Primeira decisão: fechamento de 2024-12-31, executada na abertura de 2025-01-01. Carteira começa em caixa antes dessa abertura e paga custo se entrar.

Grade de exatamente 699 retornos: riqueza antes da negociação na abertura t até a riqueza antes da negociação na abertura t+1. O último intervalo termina no fechamento de 2026-11-30, **após liquidação forçada com custo** caso haja posição. Custos da entrada na primeira abertura e da saída final entram nos retornos. Drawdown usa a riqueza inicial e essas 699 marcações, não mínimas intradiárias. Calendário não é filtrado aos dias com posição.

## 3. Custos e contabilidade

0,10% de taxa +0,05% de slippage = **0,15% por lado sobre o nocional**, sem sensibilidade como critério. Na compra: `q=caixa/(preço×1,0015)`; custo `q×preço×0,0015`. Na venda: recebimento `q×preço×0,9985`. Caixa e quantidade reais da simulação, uma entrada/saída por transição de alvo. Não duplicar slippage nem cobrar giro em dias long→long.

Não há filtro de lote, mínimo de ordem ou book histórico adicional nesta hipótese. O futuro paper BTCBRL usa spread/depth observados e é uma fase distinta; não substituir estes custos históricos após ver resultado.

## 4. Benchmark pareado

Hold compra BTC na abertura de 2025-01-01 com USDT250 e vende no fechamento de 2026-11-30, 0,15% em cada ponta, mesma grade de 699 intervalos e mesma contabilidade. O Sharpe do hold é tratado como limiar fixo para o PSR, conforme a decisão B; não se calcula um teste pareado de diferenças de Sharpe com covariância estimada.

## 5. Métricas e valores degenerados

Sem arredondamento antes de comparar. Retorno líquido total; Sharpe diário `mean(r)/std(r,ddof=1)`, anualizado por √365; max drawdown em módulo; PSR contra o Sharpe diário fixo do hold:

`PSR = Φ((SR−SR*)×√(T−1) / √(1−γ3×SR+(γ4−1)×SR²/4))`.

T=699; γ3=`pandas.Series.skew()` e γ4=`pandas.Series.kurt()+3`, dos mesmos retornos diários da estratégia. SR* é o Sharpe diário do hold, sem anualizar na fórmula. A referência à hipótese única (N=1) não entra como novo fator na fórmula do PSR nem desfaz a seleção prévia.

Amostra constante, insuficiente, não finita, retorno ≤−100%, Sharpe indefinido ou variância amostral do Sharpe não positiva impede aprovação. Não converter indefinidos em números favoráveis. Se ocorrer após a validação inicial, o resultado oficial é REPROVADA.

**DSR obrigatório, diagnóstico:** mesma função de probabilidade e momentos; N=158; V=variância ddof=0 dos 158 Sharpes diários integrais congelados. Limiar SR₀ de Bailey & López de Prado: `√V×[(1−γ)Φ⁻¹(1−1/N)+γΦ⁻¹(1−1/(N×e))]`, γ constante de Euler. Não usar apenas estratégias diárias, grupos, N efetivo ou calibração posterior neste diagnóstico.

O relatório deve trazer: **“DSR com o histórico completo de tentativas: X (limite 0,95)”**. Se abaixo de 0,95: **“Não sobrevive à correção pelo histórico completo de tentativas; eventual aprovação B vale somente como teste confirmatório da hipótese única.”**

Informativas: entradas, saídas, round trips, tempo exposto, custo total e PSR contra Sharpe zero. PSR contra zero não decide o veredito. A fórmula solicitada não resolve dependência temporal nem incerteza do Sharpe do benchmark; a interpretação fica limitada a esse teste pré-registrado.

## 6. Veredito — opção B escolhida pelo Gustavo

| Critério | Aprovação |
|---|---|
| C1 | Retorno líquido >0 |
| C2 | Sharpe ≥ Sharpe do hold nas mesmas datas |
| C3 | Max drawdown menor em módulo que o do hold |
| C4 | PSR ≥0,95 contra o Sharpe diário fixo do hold |

Todos obrigatórios. PSR 0,9499 reprova. DSR não muda o veredito, mas é sempre divulgado com a ressalva do §5. É uma alteração explicitamente autorizada da antiga exigência de DSR como gate, não uma alegação de que a busca completa passou. Falha após ver métricas conserva o primeiro resultado oficial ou resulta em REPROVADA; correção posterior é exploratória.

Poder aproximado, calculado sem dados lacrados: com os 158 corrigidos, V=0.008434259750555216, T=699 e curtose normal, DSR ≥0,95 exigiria Sharpe anualizado aproximadamente **5.933276**. Esse é diagnóstico, não C4. Na opção B, a vantagem anualizada aproximada necessária sobre o hold é **1.189449**, sob aproximação normal; os momentos efetivos podem mudar esse valor. Não alterar critério depois para compensar baixo poder.

## 7. Correções e testes anteriores à abertura

O runner desta hipótese é único e contínuo, sem treino/janelas. Nenhuma abertura do teste entra no sinal anterior. Testes verificam invariância de decisões em cada prefixo truncado, alteração de sufixo futuro, igualdade de estado/custos/fills em checkpoint, primeira abertura, liquidação final, custo exato por nocional, limite estrito de momentum, volume inválido e calendário. PSR com SR=SR* dá exatamente 0,5; há referência analítica para 0,95 e rejeição de amostras degeneradas.

As famílias históricas corrigidas preservam suas três correções em separado: treinamento usa somente barras anteriores ao início OOS; limites de risco realmente aplicados e declarados; um ledger OOS contínuo preserva posições, stops e custos entre janelas. Seus testes de regressão passaram usando desenvolvimento/sintéticos. Não aplicar esses stops à hipótese pura de forma implícita.

O gate de abertura é testado sem aprovação: falha antes de qualquer leitura/inspeção do diretório lacrado. Nenhum teste desta entrega usa dados de 2025–2026 como nova amostra de pesquisa. Os testes estatísticos de implementação podem usar retornos sintéticos; o resultado de referência abaixo usa somente até 2024.

## 8. Abertura única — ainda pendente

1. Revisar este documento, `FREEZE.json` e a ressalva de exposição do §12. **Gustavo deve dar outro OK escrito**, vinculado ao hash final do protocolo e ao commit de código, reconhecendo a exposição histórica. Escolher B não é esse OK.
2. Somente depois, conferir o hash e ler o único arquivo BTC indicado no §2. Nenhuma rotina de CI executa esse comando.
3. Antes dessa leitura, criar por abertura exclusiva a trava durável `backup-config-local/cryptodash-research/holdout-2025-2026-OPENED-ONCE.json`, fora de qualquer clone descartável. Não há opção automática de reset; trocar diretório de saída não contorna a trava.
4. Salvar log/horário, resultados, ledger, retornos e hashes uma única vez. Divergência anterior às métricas é CANCELADA. Erro após a validação/métricas é REPROVADA, conforme §6. O runner é mais restritivo que a exceção de ambiente do rascunho: não reabre automaticamente nem após CANCELADA; qualquer incidente precisa de registro e decisão explícita antes de uma eventual exceção permitida, sempre sem métricas vistas.
5. Depois de aberto, 2025-01-01 a 2026-11-30 deixa de ser holdout para qualquer hipótese e ativo. Não promover outra configuração retrospectivamente.

O eventual arquivo de aprovação deve conter `authorization="AUTORIZO ABERTURA UNICA DO HOLDOUT TSMOM60 CRITERIO B"`, `approved_by="Gustavo"`, `protocol_sha256`, `code_commit` e `acknowledge_legacy_2025_exposure=true`. Nenhum arquivo de aprovação foi criado nesta entrega. O comando exige esses campos, os hashes congelados, N/V e versões exatas de Python/numpy/pandas antes de acessar dados lacrados. Não gravar saída dentro do diretório lacrado.

## 9. Registro de congelamento — P1/P2/P5/P6

| Item | Valor |
|---|---|
| Repositório | https://github.com/gustavograciano/cryptodash |
| Branch | codex/low-frequency-deterministic |
| Commit de código corrigido | `a892f3ed19442e8dcbdf3b5c188973a4e60437bd` |
| Hashes individuais dos arquivos usados | `research/tsmom60-preregistered/FREEZE.json`, campo `code` |
| Lista integral, 158 tentativas | `research/tsmom60-preregistered/results/dev/trials-158.json` |
| SHA-256 dessa lista | `1d1aeea2338663503b4a34f82164da2ae2b245450510a7b7bdf378c9c43f687b` |
| N e V ddof=0 | 158; `0.008434259750555216` |
| Fonte herdada da lista | registry de btc-weekly-momentum, SHA `53bc6c03cafde790336b10c6a5167160e8430d91bf799e19ba47a2041c051493`; IDs confrontados com all-158.json |
| BTC diário de desenvolvimento | `research/strategy-study/legacy/data/dev/BTCUSDT_1d.csv.gz` |
| SHA-256 desenvolvimento | `7e354413981894d57229028ab678d1fc5bc6c6622a55a682a60bc5d6bb30f339` |
| Referência P3 | `research/tsmom60-preregistered/results/dev/reference.json`; SHA `1dd871dd8a0e22503c61eb62221004ee1b087ed0805fb75a7c4de7e086a704e8` |
| Python / pandas / numpy | 3.13.13 / 3.0.3 / 2.4.6 |
| Quem/onde | Codex, PC local do Gustavo, Windows-11-10.0.26300-SP0; não VPS |
| Escolha C4 | B, Gustavo, 09/12/2026 |
| SHA-256 deste protocolo | Em `FREEZE.json`, campo `protocol.sha256`, calculado sobre os bytes UTF-8/LF deste arquivo final |
| Autorização de abertura | **PENDENTE** |

O hash do próprio protocolo fica no manifesto externo para não criar autorreferência impossível. O commit acima identifica a implementação anterior a este documento final; o commit documental posterior publica protocolo e manifesto juntos. Hashes de bibliotecas são representados pelas versões fixadas do ambiente; nenhuma biblioteca externa é vendorizada. Arquivos Python/configuração efetivamente usados pelo estudo são listados individualmente. O backend C# pertence ao mesmo commit de produto, mas não é executado pelo runner estatístico Python.

## 10. Referência de desenvolvimento — P3/P4/P7/P8

Somente 2018-03-05 a 2024-12-31, 2.494 intervalos, mesma grade/custos pareados. Já conhecido, selecionado e **exploratório**; não decide o holdout.

| Política | Retorno | Sharpe anual | Max DD | Round trips |
|---|---:|---:|---:|---:|
| Candidata pura 100/0, sem stop | +1784.734628% | 1.159809507 | -60.591871% | 68 |
| Hold nas mesmas datas | +710.210095% | 0.798892449 | -76.629251% | 1 |
| L60 histórico corrigido, com dimensionamento/risco | +234,051910% | 1,208784854 | −14,569995% | 75 trades históricos |

Candidata pura: custo acumulado USDT331.938751431; tempo exposto 53.769046%; PSR contra hold **0.829999391916**; DSR com todas as 158 **2.72296337374e-21**. O hold de Sharpe 1,08 citado no material anterior era de outra janela; não foi misturado a esta comparação. Valores arredondados na tabela são apresentação; JSON e cálculos preservam precisão integral.

Os 158 registros corrigidos e seus Sharpes não foram substituídos pelo resultado desta referência pura. O L60 com risco e o L60 puro são políticas distintas, identificadas como tal. Não houve grade nova de lookbacks, filtros ou variantes intradiárias nesta entrega.

## 11. Depois do veredito

Reprovação: registrar “TSMOM 60d BTC REPROVADA no holdout”; não promover. Nenhum outro lookback, ativo, custo, filtro ou stop usa esse período como confirmatório. Toda reanálise posterior é exploratória. Próxima confirmação exige dados posteriores a 2026-11-30, com protocolo novo; permanece apenas a alternativa hold/DCA conforme decisão separada do usuário.

Aprovação C1–C4: significa apenas que passou no teste B deste período, com as limitações explícitas. Não valida day trade, notícias, memória ou agentes de 15m. DSR reprovado continua declarado. Dinheiro real continua bloqueado. Próximo passo: decisão separada para paper prospectivo determinístico por 3–6 meses contra hold, protocolo e critério prévios; depois Testnet autenticada/conciliada; somente então uma decisão explícita e separada sobre dinheiro real pequeno e limite de drawdown no motor.

## 12. Ressalva material antes de qualquer OK: exposição antiga de 2025

O arquivo físico `holdout-LACRADO/data/BTCUSDT_1d.csv.gz` continua sem acesso nesta entrega. Entretanto, o ResearchRunner C# legado já havia avaliado **2025 em outras regras**, com resultados publicados e testes antigos. Isso impede afirmar que 2025 é globalmente intocado no projeto. Remover o arquivo bruto legado desta consolidação, bloquear sua carga e parar sua reprodução na CI não desfaz a exposição passada.

Esta ressalva é anterior a qualquer abertura nova e passa a integrar a revisão final do Gustavo. A alegação confirmatória de B tem essa limitação adicional; não anunciar um holdout totalmente cego e independente. Não se altera o período nem se consulta seu resultado para decidir agora. A abertura permanece pendente até reconhecimento explícito dessa condição junto do hash final.

Referência de PSR/DSR: [Bailey & López de Prado (2014)](https://www.davidhbailey.com/dhbpapers/deflated-sharpe.pdf). O cálculo solicitado é implementado sem substituir N=158 por estimativas de independência.
