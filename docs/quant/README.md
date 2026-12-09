# Mesa virtual — incremento 1

O incremento 2 adiciona [stream público e paper contínuo](PAPER-TRADING.md), com reconexão e reinício verificados. Este documento preserva os comandos e a evidência do replay original.

O incremento 3 adiciona [adaptador exclusivo da Spot Testnet](SPOT-TESTNET.md), com aceite controlado e integração pública verificados; ordens autenticadas no fornecedor dependem de credenciais de teste. Dinheiro real permanece bloqueado.

O incremento 4 adiciona [pesquisa quantitativa e escritório virtual de 16 andares](RESEARCH-AND-OFFICE.md). Walk-forward, sensibilidade e bootstrap foram executados em anos de dados. **As duas regras reprovaram**. A pesquisa publicada é separada do replay original descrito abaixo; o escritório mostra funções e evidências reais, sem simular agentes generativos conectados.

A primeira fatia é uma demonstração rastreável de replay histórico, com saldo virtual e sem chaves de negociação ou chamadas pagas de IA. A carteira pessoal, seus serviços e seu digest continuam separados.

Leia a [auditoria por fluxo](AUDITORIA.md), a [análise da Day Trader Skill](DAY-TRADER-REVIEW.md) e o [estado de continuidade](CONTINUIDADE.md).

## Demonstração pela interface

```powershell
docker compose -f docker-compose.quant.yml up --build -d
```

Abra [a demo local](http://localhost:8088). Ambiente exclusivo e descartável: `demo@quant.local` / `QuantDemo@2026`. As credenciais publicadas são somente para esta demonstração em loopback, que nunca acessa contas de negociação. A API fica em `localhost:5080`. Os jobs do dashboard e a Anthropic ficam desabilitados nesse compose.

1. Entre na carteira pessoal e abra **Mesa quantitativa**.
2. Crie a demonstração virtual. Avance um candle para ver aquecimento ou execute o replay completo.
3. Inspecione uma decisão: candle/UTC, SMA e regra, risco, reserva, ordem, abertura elegível, execução, comissão, lançamentos e saldo histórico.
4. Repita o último evento. O livro e saldo permanecem iguais.
5. Para demonstrar bloqueio, crie outra carteira pelo laboratório sem executar (ou crie pela API), pause a conta e avance os candles. O sinal de compra fica bloqueado com motivo e sem ordem.
6. Injete perda de conexão, verifique a pausa persistente e o bloqueio da retomada. Recomponha a janela e retome autenticado. Essa falha é injetada no replay, não uma alegação de WebSocket conectado.
7. No laboratório, execute `mean-reversion-v1` em nova conta e compare com `trend-sma-v1` em Desempenho, no mesmo snapshot e capital. Ambas são experimentais.

Reinicie somente a API para observar a recuperação:

```powershell
docker compose -f docker-compose.quant.yml restart quant-api
```

Para encerrar e apagar **apenas os dados virtuais dessa demo**:

```powershell
docker compose -f docker-compose.quant.yml down -v
```

## Verificação automatizada

Pré-requisitos: SDK .NET 8, Node 20+ e Python 3. O script Python usa somente a biblioteca padrão.

```powershell
dotnet tool restore
dotnet test CryptoDash.sln
python scripts/verify-quant.py
cd frontend
npm ci
npm test
npm run build
```

`verify-quant.py` inicia API HTTP e SQLite temporários, autentica um usuário de teste, exige 401 anônimo, executa 320 eventos, encerra e reinicia o processo, continua até 744, repete o último evento e repete toda a estratégia em outra conta. O cálculo de caixa/ativos/comissões é independente, em Python Decimal. Também exercita bloqueio, desconexão persistida, recusa 422 na retomada e recomposição.

Para o mesmo teste no PostgreSQL, forneça um **banco de teste vazio**, nunca um banco com usuários reais:

```powershell
$env:QUANT_TEST_CONNECTION='Host=localhost;Port=55433;Database=quant_test_empty;Username=postgres;Password=YOUR_TEST_PASSWORD'
$env:QUANT_VERIFICATION_OUTPUT='docs/quant/verification-postgres.json'
python scripts/verify-quant.py
```

O seeder existente cria o usuário apenas quando `users` está vazia. Uma nova execução com senha aleatória precisa de outro banco vazio. Logs/SQLite temporários são eliminados pelo script e não entram no repositório.

## Regra congelada e modelo de execução

Hipóteses registradas antes das medições: `trend-sma-v1`, SMA 5/20 de fechamento, 20 candles consecutivos de aquecimento, BTCUSDT, 1h, 10.000 USDT, comissão 0,001, slippage adverso 0,0005; lote 0,00001 BTC, tick 0,01 USDT, mínimo 5 USDT. Filtros são hipóteses fixas de replay, **não metadados atuais da bolsa**.

Entrada quando rápida > lenta e carteira sem posição; saída quando rápida < lenta e há ativo. Igualdade aguarda. É uma regra de regime, não apenas cruzamento pontual: após proteção pode haver nova entrada em outro fechamento ainda em tendência. `mean-reversion-v1` compra abaixo de SMA20 × 0,99 e sai ao voltar à SMA20. Stop 2% e alvo 4% são simulados após preenchimento.

Uma decisão no fechamento somente reserva a intenção. Execução market usa a abertura seguinte, com slippage e arredondamento adversos. Gap que ultrapassa a reserva ou o risco autorizado rejeita a entrada e libera a reserva. Stop usa min(abertura, stop), acrescido de slippage adverso; se stop e alvo forem tocados no mesmo candle, stop vence. Proteções simuladas são registradas com tempo do fechamento da barra porque o instante intrabar é desconhecido.

Comissão sempre em USDT neste simulador. Fills contêm os lançamentos `CashDelta` e `AssetDelta`. Custo de compra inclui taxa; custo médio libera a base proporcional na saída. P&L realizado e em aberto já consideram custos de entrada. Não há liquidação presumida na última barra; o patrimônio marca posições remanescentes ao fechamento.

Limites padrão: perda planejada de 1% do capital por operação, perda/risco reservado diário de 5%, exposição 25%, drawdown 15%, dez ordens por dia UTC. A perda real em gap pode exceder a planejada. Reservas contam no limite da conta. Vendas só reduzem ativo livre; pausa cancela compras pendentes e preserva saídas/proteções simuladas. Retomada requer JWT, conciliação e janela recomposta.

Cada mutação escreve o token de concorrência da conta. `SaveChanges` transaciona saldo, cursor, sinal, ordem e fills; uma pausa que vence o compare-and-swap faz o processador antigo receber 409 e reverter seu evento. Eventos anteriores já confirmados continuam persistidos. Não há envio externo nesse trecho, portanto não há janela de timeout de bolsa a resolver neste incremento.

Carteiras da mesma conta devem ser criadas antes de iniciar o replay e avançam juntas, em ordem determinística de versão da estratégia. Assim nenhuma estratégia calcula risco usando saldos futuros da outra. Caixa e ativo permanecem separados por carteira. Experimentos com parâmetros diferentes da mesma regra usam outra conta.

## Dados e resultado observado

Arquivo [oficial](https://data.binance.vision/data/spot/monthly/klines/BTCUSDT/1h/BTCUSDT-1h-2024-01.zip), [checksum oficial](https://data.binance.vision/data/spot/monthly/klines/BTCUSDT/1h/BTCUSDT-1h-2024-01.zip.CHECKSUM): 744 candles de janeiro de 2024. SHA-256 `CF873A185BD5B24B8E00034E49583FCB49928E0C3A45C6FC27A632A683655417`.

O ZIP original é embutido no assembly para reprodução offline. O importador confere o checksum, normaliza milissegundos/microssegundos em Unix ms, valida OHLC, ordenação, timestamps e duplicação. Dataset registra praça/par/intervalo, moeda de volume, origem, hash e importação UTC. Candles ficam em snapshot JSON imutável referenciado pelas carteiras; decisões, ordens e fills têm tabelas próprias. Limite deliberado deste incremento: 2.000 candles/snapshot, quatro carteiras/conta, até vinte contas na listagem. Não é armazenamento dimensionado para anos de replay.

No PostgreSQL, o aceite da regra padrão registrou 78 fills, saldo final **9.719,2975742629 USDT**, sem BTC remanescente, taxas **190,0093198371 USDT** e P&L líquido **−280,7024257371 USDT**. Resultado negativo é preservado. Não houve ajuste posterior de parâmetros para melhorar essa amostra. Relatórios executados: `verification-postgres.json` e `verification-sqlite.json`.

Benchmark: comprar e manter a partir da primeira abertura depois do aquecimento, com mesmo capital, lote, comissão e slippage, marcado no mesmo fechamento. A amostra de um mês não tem janela fora da amostra, walk-forward ou estimativa de incerteza. Acerto e expectativa são descrições da amostra, não probabilidades calibradas nem aprovação para operar.

## Migração e restauração

Migração: `20261207032316_AddVirtualTradingDesk`, somente criação das seis tabelas `trading_*`; esquema pessoal preservado. Foi aplicada em PostgreSQL 16 após migrar até `20260905214341_AddPriceHistoryHasIntraday` e inserir transação sentinela. Depois da atualização continuavam: quantidade 1; preço 123,45 BRL; total 123,45 BRL; taxa 0,10 BRL.

Ensaio adicional em banco temporário: `pg_dump -Fc` e `pg_restore --exit-on-error` em outro banco PostgreSQL 16. A cópia restaurada preservou a sentinela, uma carteira virtual e 78 fills. Isso verifica os dados novos e antigos no dump; não verifica offsite ou o agendamento de backup de produção.

Para gerar migrations, force `Database__Provider=Npgsql`; `appsettings.Development.json` escolhe SQLite. Ferramenta local fixada em EF 8.0.11. Em SQLite já existente, `EnsureCreated` não aplica novas tabelas: use um banco novo para a demo; a atualização suportada e verificada do esquema anterior é PostgreSQL.

## Parecer por ambiente

| Ambiente | Parecer |
|---|---|
| Replay SQLite novo | Verificado por testes e aceite HTTP com reinício; três telas exercitadas com API |
| Replay PostgreSQL 16 | Migração e aceite HTTP verificados; numeric(28,12), livro e saldo conferidos |
| Feeds correntes / paper contínuo | Implementados no incremento 2; veja `PAPER-TRADING.md` para testes, operação e limites da evidência |
| Spot Testnet | Adaptador e aceite controlado no incremento 3; aceite autenticado no fornecedor pendente de credenciais |
| Pesquisa / escritório | Incremento 4, protocolo e relatório reproduzível; duas regras reprovadas e dinheiro real bloqueado |
| Produção real | Sem caminho de envio/ativação. Depende de mandato explícito e toda a validação de execução e conciliação externa |
| Maestri | Contrato ausente no checkout; integração pendente |

### Próximos incrementos, sem alegação de prontidão

1. Stream público, backfill paginado e paper contínuo foram tratados no incremento 2 (`PAPER-TRADING.md`). Permanecem soak prolongado, arquivamento e escala de pesquisa histórica.
2. Pesquisa de anos, walk-forward, sensibilidade, bootstrap, custos adversos e benchmark foram tratados no incremento 4. Ambas as regras reprovaram. Uma nova hipótese exige novo protocolo e nova validação; o período final já foi examinado.
3. Máquina de estados, intenção durável, Unknown, consulta/reinício, partial fills, comissões e conciliação Testnet foram tratados no incremento 3. Aceite autenticado no fornecedor continua pendente; limites e credenciais em `SPOT-TESTNET.md`.
4. Saúde de workers/feeds, relatório diário idempotente, contrato/outbox Maestri, custos de IA/infra observados e projeções com premissas. Nenhum LLM no caminho de envio.
5. Dados de notícia com disponibilidade point-in-time, teto/cache de IA, whale tracker com cobertura explícita, métricas agregadas por períodos cobertos e trilhas de cada indicador.

Pendências não dependentes de credenciais continuam: escala/arquivamento do replay interativo, soak prolongado, alertas e contrato Maestri. A falta de chaves não é apresentada como causa dessas lacunas. Feed público e estudo estatístico têm evidências próprias nos incrementos 2 e 4.
