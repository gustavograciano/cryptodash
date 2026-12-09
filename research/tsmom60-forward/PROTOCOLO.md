# Pré-registro do paper prospectivo BTCUSDT TSMOM 60d

**Versão 1.0 • congelada em 09/12/2026 antes de D0.** Gustavo autorizou por escrito a instalação e o início em paper com 250 USDT simulados. O resultado oficial anterior continua **REPROVADA**. O PSR foi 0,7405606555 e o DSR das 158 tentativas foi 1,07885 × 10⁻¹⁰. Esta é uma observação prospectiva nova, isolada das cinco carteiras anteriores. A regra de sinal e os custos seguem o protocolo B v0.4, SHA-256 `03f84bb68ae45f607e90e9c8aee0ba69f5224dbf0b4322bdf2771b90df4fed08`, código histórico `a892f3ed19442e8dcbdf3b5c188973a4e60437bd`. [Resultado anterior](https://github.com/gustavograciano/cryptodash/pull/11)

## 1. O que será avaliado

**Operação (O).** No primeiro trimestre e até o fim, verificar se posição, saldos, custos e sequência temporal do paper correspondem a um replay independente. **Evidência (E).** Após exatamente 1.096 retornos diários, avaliar os quatro critérios congelados contra comprar e manter BTC. Um trimestre de operação correta não basta para uma conclusão sobre a estratégia.

| Período | Vantagem aproximada de Sharpe anual necessária para C4 |
|---|---:|
| 365 dias | 1,65 |
| 730 dias | 1,16 |
| 1.096 dias | 0,95 |
| 1.826 dias | 0,74 |

| Vantagem real anual hipotética | Anos para 50% de chance de passar C4 | Anos para 80% |
|---|---:|---:|
| 0,25 | 43,3 | 98,9 |
| 0,50 | 10,8 | 24,7 |
| 0,75 | 4,8 | 11,0 |
| 1,00 | 2,7 | 6,2 |

As aproximações usam Sharpe do hold tratado como fixo, retornos independentes, variância da estimativa do Sharpe diário próxima de 1/(T−1) e quantil unilateral de 95%. A margem anual é 1,64485 × √(365/(T−1)). Para potência de 80%, a conta aproximada em anos é ((1,64485 + 0,84162)/vantagem)². A tabela se refere apenas a C4. Assimetria, curtose, autocorrelação e a incerteza do benchmark podem alterar o poder. Para o veredito vale a fórmula do §5, sem ajustes depois dos resultados. Na política pura e nas mesmas datas, a vantagem anual observada no desenvolvimento foi 0,361 e no holdout anterior foi 0,466. Uma conclusão de evidência insuficiente é plausível mesmo após três anos.

## 2. Regra e calendário UTC

| Registro | Valor congelado |
|---|---|
| Mercado e fonte | BTCUSDT spot, candles diários UTC oficiais da Binance |
| D0 | 10/12/2026 às 00h00 UTC, primeiro dia UTC após o congelamento |
| Primeira decisão | Fechamento de 09/12/2026 e os 60 fechamentos anteriores, apenas para aquecimento |
| Primeiro checkpoint | 10/03/2027 UTC, sobre os 90 intervalos encerrados em 09/03 |
| Checkpoints seguintes | A cada três meses de calendário contados de D0 |
| Último dia de exposição | 09/12/2029, dia D0 + 1.095 |
| Veredito | A partir de 10/12/2029 às 00h00 UTC, após o fechamento final e a conciliação integral |

No fechamento de t, aplicar alvo 1 se close[t] / close[t−60] > 1 e alvo 0 nos demais casos. Exigir 61 barras diárias contíguas, cronologicamente anteriores à abertura de execução. Uma barra de sinal incoerente, de volume zero ou insumo inutilizável leva a flat e incidente. Posição long/flat 100%/0%, uma posição, sem stop, short ou alavancagem. As ordens são transições de alvo, sem giro em long→long.

Usar a abertura diária publicada de t+1 como preço teórico. Custo por lado de 0,15% sobre o nocional, composto de 0,10% de taxa e 0,05% de slippage. Na compra, quantidade = caixa/(abertura × 1,0015). Na venda, caixa recebido = quantidade × preço × 0,9985. Marcação abertura→abertura antes da negociação seguinte. Último intervalo abertura→fechamento com liquidação e custo. O hold parte de 250 USDT, compra na abertura de D0 e vende no fechamento do último dia, com as mesmas duas pontas e a mesma grade. O drawdown inclui os 250 USDT iniciais.

## 3. Hora do sinal, fonte e trilha de auditoria

Gustavo escolheu a abertura teórica e uma janela de gravação **[00h00min00s, 00h01min00s) UTC**. Fechamento e abertura consecutivos têm a mesma fronteira. Após fechar a barra, o motor persiste o sinal em SQLite, obtém um recibo de tempo depois do commit durável e persiste a decisão efetiva. Só então pode consultar a abertura para o fill. O preço de abertura publicado pode anteceder o instante em que seria possível enviar uma ordem real.

Somente requisições GET sem credenciais em `https://data-api.binance.vision`. O endpoint `/api/v3/klines` recebe symbol=BTCUSDT, interval=1d e limites de datas UTC explícitos. O endpoint `/api/v3/time` ancora o relógio monotônico local. O recibo inclui origem, horário do servidor, ida e volta e limites UTC. Ambos os limites devem cair na janela; limite superior estritamente anterior a 00h01. Amostras com viagem superior a cinco segundos ou idade superior a 90 segundos são descartadas. A margem inclui dois milissegundos e 200 ppm de deriva entre amostras. O horário do Windows fica disponível como telemetria. [Binance Spot, dados públicos](https://developers.binance.com/en/docs/products/spot/faqs/market_data_only)

Depois da decisão, coletar o melhor bid/ask em `/api/v3/ticker/bookTicker` na janela. Guardar horário e quantidade de amostras válidas. Informar spread e, nas transições com amostra, distância entre ask de compra ou bid de venda e abertura de referência, em pontos-base. O desvio observado inclui movimento no intervalo entre abertura e coleta. Uma amostra ausente reduz a cobertura deste diagnóstico. O custo simulado continua 0,15% por lado.

Cada candle guarda data UTC, OHLCV, fim da barra, instante de coleta e SHA-256 dos campos de mercado canônicos. Cada evento do livro contém sequência, tipo, dia, payload, horário local UTC, hash anterior e SHA-256 próprio. As transações são duráveis, com chave única por tipo/dia. Reiniciar reutiliza o registro existente. UPDATE, DELETE e substituição por conflito são impedidos; a cadeia é conferida na leitura. O livro é local, sem atestação externa contra um administrador com controle do disco. Recuperar dados atrasados preserva a hora da coleta e a decisão original.

## 4. Critérios operacionais e incidentes

| Critério | Verificação |
|---|---|
| O1 | Posição long/flat e transição iguais ao replay em todos os dias contabilizados |
| O2 | Caixa, BTC, custos e patrimônio reconciliados, erro relativo ≤ 10⁻⁹; saldo esperado zero com tolerância absoluta de 10⁻²³ para resíduos decimais |
| O3 | Sinal durável e recibo comprovados na janela, decisão anterior à observação da abertura, ou falta explicitamente registrada pela regra abaixo |

O replay recompõe o alvo a partir dos hashes e dos candles registrados, valida a janela e a ordem dos eventos, e calcula caixa, quantidade, custos, liquidação e benchmark por implementação própria. O único cálculo de estratégia compartilhado é a função pura `rule.target`. O replay observa os lançamentos do motor apenas para comparação.

Falta de candle ou de recibo durável até o prazo implica flat e um dia de incidente. Registrar como falta, mesmo se uma coleta posterior permitir recuperar o preço da abertura teórica. Não inferir decisão histórica do preço observado. Sem preço oficial de execução, a contabilidade fica pendente; não imputar cotação nem omitir o intervalo. Dia com preço ainda ausente ao término conta como incidente. Contar datas únicas. A sexta falta consecutiva ou a décima quinta acumulada invalida o experimento. Um preço de abertura ou liquidação terminal irrecuperável por mais de cinco dias também invalida.

Divergência operacional irrecuperável de O1–O3, revisão de preço incompatível, bug que altere decisão ou mudança estrutural que inviabilize a série levam a **INVALIDADO**. Interrupções persistentes e deslistagem também acionam os limites de ausência de dados. Falha de integridade do livro bloqueia o processamento; preservar os arquivos e registrar o incidente antes de qualquer reparo. Nenhuma recuperação converte sinais tardios em tempestivos. Correção que altere resultado exige versão nova e outro D0 com dados ainda futuros.

## 5. Critérios estatísticos e relatórios

| Critério | Condição obrigatória aos 36 meses |
|---|---|
| C1 | Retorno líquido > 0 |
| C2 | Sharpe anualizado ≥ Sharpe anualizado do hold |
| C3 | Máximo drawdown menor em módulo que o do hold |
| C4 | PSR ≥ 0,95 contra o Sharpe diário fixo do hold, N = 1 |

Sharpe diário SR = média dos retornos / desvio padrão amostral, anualizado por √365. PSR = Φ((SR−SR*)√(T−1)/√(1−γ₃SR+(γ₄−1)SR²/4)), com T=1.096, SR* diário fixo do hold e assimetria e curtose de Pearson amostrais corrigidas, conforme B v0.4. Comparações antes de arredondar. Uma métrica necessária indefinida não aprova o critério. O poder aproximado do §1 não integra o veredito.

Informar também o DSR com **N=159** e variância populacional **0,008394078963682999**, usando o limiar de máximo esperado de Bailey e López de Prado e os momentos da mesma amostra diária. A lista contém os 158 Sharpes diários originais do estudo corrigido mais 0,00691284030571358 da candidata no laudo B. A contagem registra uso prévio de evidência e inclui regras correlacionadas. DSR é diagnóstico e não vota no veredito. [Lista congelada](TRIALS-159.json) · [Referência de PSR/DSR](https://www.davidhbailey.com/dhbpapers/deflated-sharpe.pdf)

Os relatórios trimestrais trazem O1–O3, saldos, custos, números de compras e vendas, cobertura de book e métricas descritivas das duas carteiras. O veredito, PSR e DSR são calculados somente no fim com 1.096 retornos pareados e o teste operacional válido. O relatório do primeiro trimestre cobre os dias até a véspera do aniversário e usa a abertura seguinte para marcar o último intervalo.

**APROVADO** exige C1–C4. **REPROVADO** significa evidência insuficiente se qualquer critério falhar e encerra esta candidata. **INVALIDADO** indica falha operacional. Se Gustavo encerrar o teste antes do fim, registrar **ENCERRADO SEM VEREDITO**. O desempenho parcial não determina parada, extensão, exposição ou mudança de regra. Os dados desta execução ficam reservados a esta hipótese confirmatória. É vedado escolher variantes, datas, custos, fontes ou checkpoints depois de observar os resultados.

## 6. Congelamento, instalação e autorização

| Item | Registro |
|---|---|
| P1 · Commit de motor e replay | `01faf8f4dc073fe72adadb74ff8c34374502e4be`; hashes de cada arquivo em FREEZE.json |
| P2 · SHA-256 deste protocolo | Campo files.PROTOCOLO.md no manifesto externo FREEZE.json |
| P3 · D0 e janela | 10/12/2026 UTC e janela semiaberta de 60 segundos do §3 |
| P4 · Endpoints e livro | Origem única pública e diário SQLite encadeado conforme §3 |
| P5 · Runtime | Windows local, Python 3.13.13, biblioteca padrão, SQLite 3.50.4 na instalação; tarefa CriptoDash-BTC60-Forward-Paper-v1 |
| P6–P9 | Independência do replay no §4, faltas no §4, N/V no §5 e poder aproximado no §1 |
| Autorização | Gustavo, 09/12/2026, autorizou o job após congelamento, a janela de 60s e os 250 USDT simulados |

O agendador verifica a cada cinco minutos, antecipa a virada UTC pela hora da Binance e repete as tentativas durante a janela. A tarefa roda com privilégio limitado, tenta despertar o PC e retoma nas oportunidades oferecidas pelo Windows. Preferir S4U com gatilho de inicialização. Quando o Windows restringe esse modo, usar sessão interativa no logon. Uma máquina desligada não comprova sinal dentro do prazo. O registro operacional da instalação identifica o modo efetivamente aceito.

Instalação mínima em `%LOCALAPPDATA%\CriptoDashDemo\tsmom60-forward-v1`. Livro e último estado em `%USERPROFILE%\backup-config-local\cryptodash-forward-paper\btc60-v1`. O comando local `scripts/service.py status --config paper.config.json` lê o estado. A opção `stop` registra encerramento voluntário definitivo. O registro vincula o livro ao hash do manifesto. A tarefa valida os arquivos ao iniciar e recusa recriar uma carteira desaparecida.

Este processo não possui adaptador de ordens, credenciais de exchange, provedor de IA nem chamadas pagas. Dinheiro real e Testnet permanecem desabilitados em qualquer desfecho. O teto global do CriptoDash continua US$ 10/dia e a alocação deste paper para IA é US$ 0.
