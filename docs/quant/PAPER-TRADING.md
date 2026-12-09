# Incremento 2 — feed público e paper contínuo

Base: `12982ca3a19df02c58c9a47fde61a0cd5122127f`, PR #1 ainda aberto. Este incremento mantém as regras `trend-sma-v1` e `mean-reversion-v1`, adicionando ingestão e execução virtual sobre mercado corrente. Não existe adaptador de ordens Binance, assinatura privada, chave de negociação ou habilitação de dinheiro real.

## Executar continuamente

```powershell
docker compose -p cryptodash-paper -f docker-compose.quant.yml -f docker-compose.paper.yml up --build -d
```

Abra [a mesa local](http://localhost:8088), entre com as credenciais exclusivas da demo (`demo@quant.local` / `QuantDemo@2026`) e selecione **Iniciar paper com duas estratégias**. A conta terá duas carteiras independentes de 10.000 USDT virtuais cada, totalizando 20.000 USDT. As duas compartilham pausa e limites agregados da conta e começam no mesmo período.

O perfil aplica `restart: unless-stopped` ao banco, API e UI, usa volume PostgreSQL persistente e deixa jobs pessoais/IA paga desligados. Não remova o volume para testar reinício:

```powershell
docker compose -p cryptodash-paper -f docker-compose.quant.yml -f docker-compose.paper.yml restart quant-api
```

O worker é um `BackgroundService` do servidor, não do navegador: fechar a página não o interrompe. O servidor, o Docker e a rede precisam permanecer ativos para funcionamento 24/7. Não foi provisionado um host externo nem deixado um processo nesta máquina após a verificação. O perfil é de demonstração em loopback; não publique suas credenciais de exemplo na internet.

Na instalação existente, as opções ficam em `PaperTrading` e podem ser fornecidas por variáveis `PaperTrading__Enabled`, `PaperTrading__MaxEventAgeSeconds`, `PaperTrading__ReceiveTimeoutSeconds`, `PaperTrading__ConnectionLifetimeSeconds`, `PaperTrading__RetryMaxSeconds`. Padrões: habilitado, frescor 15 s, timeout de leitura 20 s, rotação da conexão após 23 h, backoff com jitter até 60 s. Sem contas Paper o worker só consulta o banco, sem abrir feed. `Jobs:Enabled=false` não desliga o worker paper; `PaperTrading:Enabled=false` o desliga e impede criar novas contas Paper.

## Mercado e relógio

Fontes [oficiais de dados públicos](https://developers.binance.com/docs/binance-spot-api-docs/faqs/market_data_only):

- `GET https://data-api.binance.vision/api/v3/klines`, `symbol=BTCUSDT`, `interval=1h`, `timeZone=0`, paginação de até 1.000 candles.
- `GET https://data-api.binance.vision/api/v3/time`, para calibrar o relógio da mesa.
- `wss://data-stream.binance.vision/ws/btcusdt@kline_1h`, atualizações de candle com `x` indicando fechamento. [Contrato de kline](https://developers.binance.com/docs/binance-spot-api-docs/web-socket-streams).

Os hosts de produção são fixados nesses endpoints públicos. Overrides só são aceitos para loopback em ambiente `Testing`. O cliente não envia Authorization, API key ou assinatura. Não há fallback CoinGecko para decisões Spot.

O teste público encontrou desvio local de aproximadamente **46,8 s**. `PaperMarketClock` estima a diferença no ponto médio de uma consulta de horário, sem mudar o sistema operacional ou relógio JWT. A calibração expira por tempo monotônico após cinco minutos e é repetida na conexão e diante de eventos fora da janela. RTT acima de cinco segundos, salto de relógio durante a amostra ou desvio acima de dois minutos impedem a calibração. A incerteza da estimativa depende do RTT; não se trata de sincronização NTP de precisão.

A tela exibe correção estimada, estado da sincronização, horário do evento, idade e contadores. Um evento mais velho que 15 s ou mais de 5 s à frente do horário calibrado bloqueia entradas e cancela compras pendentes. Não se amplia a janela de frescor para compensar relógio incorreto.

## Decisão e execução virtual

`TradingEngine.RecordClosed` calcula o mesmo sinal e risco determinísticos do replay, usando apenas fechamentos conhecidos. No paper, `ObservePaper` preenche a ordem no primeiro **preço de fechamento parcial observado** de um evento posterior elegível, com comissão, slippage adverso e arredondamento do modelo virtual. Não preenche pela abertura de um candle que já passou.

Stops e alvos usam os preços observados a partir da posição aberta. Extremos do candle acumulados antes da entrada não podem disparar uma proteção retroativa. Durante uma interrupção não há execução simulada. Ao retornar um preço fresco, a posição pode ser reduzida naquele preço com custos, incluindo perda maior que a planejada. Proteções são locais e virtuais; nenhuma está hospedada na exchange.

Parâmetros continuam hipóteses versionadas: taxa 0,1%, slippage 0,05%, stop 2%, alvo 4%, risco por operação 1%, perda/risco diário 5%, exposição 25%, drawdown 15% e dez ordens/dia UTC. Os filtros de lote, tick e mínimo são hipóteses do simulador, não `exchangeInfo` validado para negociação real. O tamanho da amostra e o desempenho não aprovam estratégia para capital real.

O benchmark começa na primeira observação fresca após a recomposição, com o mesmo capital e custos. Não há compra histórica retroativa nem liquidação final presumida.

## Reconexão

1. Timeout, fechamento da conexão, fim da rotação ou erro de integração registram indisponibilidade. Compras pendentes são canceladas e suas reservas liberadas. Saídas pendentes, saldos e posições permanecem persistidos.
2. A nova conexão primeiro recebe uma observação, busca os candles fechados faltantes por REST e recompõe uma janela consecutiva. Backfill é paginado; cada página é persistida e cada checkpoint econômico é transacionado.
3. Os candles recompostos produzem registros de cálculo com `RiskAllowed=false` e motivo explícito. Não criam ordens de entrada/saída antigas nem fills durante o intervalo sem feed.
4. Somente após janela completa, razão conferido e observação fresca são permitidas novas entradas. A pausa do operador não é removida pela reconexão.
5. Duplicatas e eventos fora de ordem não repetem fills. Conflito no conteúdo de candle fechado ou no razão bloqueia a conta para investigação, sem sobrescrever a evidência.

## Reinício

O cursor de fechamento, eventos aceitos, pausa, saldos, reservas, ordens, fills, custos, posição e níveis de proteção ficam no banco. O novo processo sempre recompõe antes de operar. Intenções de compra pendentes são canceladas durante essa recuperação; um sinal antigo não é reenviado.

Cada alteração econômica e sua observação são confirmadas junto com a versão da conta em um único `SaveChanges` transacional. Se uma pausa ou outro processador vencer a concorrência, o evento antigo é revertido. Não existe envio à bolsa neste trecho. A deduplicação de fills reais entre REST/stream e o estado Unknown de uma ordem externa continuam requisitos do futuro adaptador Testnet/live.

## Persistência e rastreabilidade

Migração `20261207114323_AddContinuousPaperTrading`: adiciona sessão paper, candles e observações; amplia carteiras/fills/decisões, sem remover tabelas existentes. Aplicação sobre o esquema do incremento 1 foi testada em PostgreSQL 16 com sentinela preservada. Dump/restauração do aceite também preservou 1 sessão, 2 carteiras, 2 fills e 4 observações. Em SQLite use banco novo para demonstração; `EnsureCreated` não atualiza um banco antigo.

Candles contínuos são append-only em `trading_candles`, chave dataset + abertura UTC. O limite de 2.000 candles do replay JSON não se aplica ao paper. O parser normaliza ms/microssegundos, valida OHLC e confirma o par/intervalo.

O worker consulta uma janela de até 200 candles para as regras; recuperação econômica avança em blocos de 256. A interface fornece os últimos 300 candles e decisões das últimas 48h, incluindo pais de posições abertas, ordens pendentes e execuções recentes. O livro completo continua no banco. Não há retenção destrutiva automática.

Somente observações usadas por decisão, fill ou benchmark guardam o payload público e SHA-256 em `trading_observations`; heartbeats não criam um log bruto sem limite. Os fills registram preço de referência, horário e ID dessa observação. O botão **Ver observação pública** abre a evidência pelo endpoint autenticado e restrito à carteira.

Conciliação compara lançamentos históricos de caixa/ativo/comissões/P&L com o estado de cada carteira. A consulta de trabalho não carrega o grafo inteiro de decisões antigas; ainda lê projeções monetárias dos fills para soma decimal exata entre SQLite/PostgreSQL. Materialização agregada/arquivamento para instalações maiores permanece evolução de escala.

Endpoints novos: `POST /api/v1/trading/paper` e `GET /api/v1/trading/wallets/{id}/observations/{hash}`. Os controles `/replay`, `/repeat` e `/feed-test` retornam 422 para Paper. `/pause` permanece autenticado e vale para a conta toda. O readiness antigo de preços CoinGecko mede a carteira pessoal; acompanhe os campos `paper` da mesa para saúde deste worker.

## Testes controlados

```powershell
dotnet tool restore
dotnet build CryptoDash.sln
dotnet test CryptoDash.sln
python scripts/verify-quant.py
python scripts/verify-paper.py
cd frontend
npm ci
npm test
npm run build
```

`verify-paper.py` usa um servidor REST/WebSocket de loopback implementado com a biblioteca padrão Python. O host sob `tests/CryptoDash.PaperHarness` injeta relógio e autenticação de fixture somente no processo de teste; esses controles não entram no binário da API publicada. O transporte `BinancePublicFeed`, o worker, os serviços, o EF e os controllers são os mesmos da aplicação.

O aceite cria duas estratégias, fecha um candle sintético, confere que nenhuma compra preenche naquele fechamento, envia um preço posterior com abertura/extremos diferentes e confere o preço efetivamente observado. Duplica evento, força frames fragmentados/ping-pong, mata/reinicia o processo com posição aberta, derruba o socket, adiciona candles perdidos e verifica a saída somente no primeiro preço fresco. Também mata/reinicia após a pausa, valida 401/404/422 e recalcula caixa/ativos/taxas com Python Decimal independente.

Verificação final: 138 testes .NET, 18 testes frontend e build frontend aprovados; replay anterior mantém o mesmo saldo e 78 fills. A interface foi exercitada com API e feed reais, duas estratégias, pausa pelo teclado e viewport de 390 px. Aceite executado com SQLite e PostgreSQL, com resultados em `paper-fixture-sqlite.json` e `paper-fixture-postgres.json`. Para repetir em PostgreSQL, forneça `PAPER_TEST_CONNECTION` apontando para banco de teste vazio. Esses preços são **sintéticos**, não resultados de investimento.

## Integração pública verificada

```powershell
python scripts/probe-paper-public.py
```

Executado contra os endpoints públicos oficiais, com banco e contas virtuais temporários. Recompôs 201 candles, recebeu eventos frescos, rotacionou/reconectou o socket e retomou após matar/reiniciar a API. A observação registrada no relatório tinha idade aproximada de **1,386 s**, com correção de relógio aproximada de **46,800 s**. Relatório: `paper-public-probe.json`.

O probe é limitado no tempo e encerra seus processos. Não é ensaio contínuo de 24 h, teste de corretagem ou prova de disponibilidade futura. O teste controlado comprova os fills e cenários de falha; o probe público comprova conectividade e recuperação com o fornecedor real. O workflow do GitHub executa o aceite controlado para evitar dependência obrigatória de rede/região Binance no CI.

## Parecer do incremento

| Capacidade | Evidência / limite |
|---|---|
| Stream e backfill públicos | Verificados com Binance e contratos locais; nenhum endpoint privado |
| Duas estratégias em paper | Verificadas com execução virtual, isolamento, risco agregado e UI |
| Reconexão | Socket forçado, paginação/recomposição, supressão de sinais antigos e primeiro preço fresco testados |
| Reinício | Processo encerrado abruptamente com posição e após pausa, em SQLite/PostgreSQL; probe público também retomou |
| Operação contínua | Worker e perfil persistente/restart implementados; soak de 24 h e hospedagem externa não realizados |
| Dinheiro real | Desabilitado por construção; adaptador de negociação ausente |

Próximas evidências: soak prolongado em host escolhido pelo operador, monitoramento/alertas do worker, relatório diário idempotente, arquivamento e métricas históricas completas. Pesquisa fora da amostra, exchangeInfo/testnet, execução parcial, reconciliação externa e Maestri continuam fora deste incremento.
