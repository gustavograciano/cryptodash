# Incremento 3 — adaptador Binance Spot Testnet

Base: `3566f8d50780fa73b13dfb4f397c9116bd2a0a0b`. Produção continua bloqueada. O adaptador envia ordens **somente à Spot Testnet**, cujos ativos são de teste. Replay, paper e carteira pessoal mantêm seus próprios livros. As estratégias paper não foram conectadas automaticamente ao envio externo.

## Prontidão por ambiente

| Ambiente / capacidade | Evidência | Estado |
|---|---|---|
| Replay e paper | Suíte e aceites anteriores reexecutados | Preservados |
| Adaptador HTTP + serviço + banco | 19 novos casos .NET; aceite HTTP com processo real em SQLite/PostgreSQL | Exercitado com matching engine controlado |
| Testnet pública | `testnet-public-probe.json`: horário, ticker e exchangeInfo BTCUSDT | Confirmado no fornecedor |
| Testnet autenticada | Sem credenciais de teste disponíveis nesta execução | **Pendente; nenhuma ordem autenticada foi enviada à Binance** |
| User Data Stream | Cliente de assinatura/reconexão implementado; parser e deduplicação REST/stream testados em contratos | Transporte autenticado externo ainda não confirmado |
| Dinheiro real | Host fixo Testnet, sem configuração de URL de produção; `LiveEnabled=true` impede startup | Desabilitado |

As cotações do probe público não são resultados de estratégia. Os preços e fills dos relatórios `testnet-fixture-*.json` são sintéticos. Aceite de uma proteção condicional não comprova que ela foi disparada no fornecedor. Não há alegação de rentabilidade, produção pronta ou disponibilidade 24/7 validada.

## Abrir pela interface

Na mesa, selecione **Binance Spot Testnet**, rota `/trading/testnet`. Sem configuração, a tela informa que a conexão está desabilitada e mantém os envios indisponíveis. As chaves nunca são solicitadas pelo navegador.

Após configurar um servidor de teste: **Conectar e conferir Testnet** cria uma sessão pausada e registra o saldo inicial externo; **Retomar Testnet após conciliação** libera entradas explícitas. Cada ordem mostra clientOrderId, ID Binance, estado, quantidade preenchida, execuções, comissão na moeda cobrada e snapshot dos filtros/limites da autorização. O saldo inicial da Testnet não é tratado como lucro nem como BTC adquirido pela estratégia.

O formulário suporta `LIMIT`, `MARKET`, `STOP_LOSS` e `TAKE_PROFIT`, condicionados aos tipos anunciados por exchangeInfo. Stops/alvos são SELL e só reduzem BTC comprado nesta sessão. **Não há OCO:** duas proteções não podem reservar integralmente o mesmo BTC. Uma posição sem stop integral confirmado bloqueia compras adicionais acima do mínimo notional, mas continua permitindo redução ou criação de proteção. Stop a mercado e MARKET não garantem preço.

## Credenciais necessárias

1. Entre pessoalmente na [Spot Testnet](https://testnet.binance.vision/) e gere um par **HMAC API Key / Secret** exclusivo desse ambiente. Este adaptador ainda não assina com RSA/Ed25519.
2. Guarde as duas linhas abaixo em `C:\Users\gusta\backup-config-local\cryptodash-testnet.env`, fora do Git. Substitua os marcadores localmente; não envie os valores pelo chat.

```dotenv
BinanceSpotTestnet__ApiKey=SUA_CHAVE_EXCLUSIVA_DA_TESTNET
BinanceSpotTestnet__ApiSecret=SEU_SECRET_EXCLUSIVO_DA_TESTNET
```

3. Avise apenas que o arquivo está configurado. Não é necessário depositar dinheiro. As credenciais de produção não devem ser usadas.

O endpoint REST é fixo em `https://testnet.binance.vision/` e a WebSocket API em `wss://ws-api.testnet.binance.vision/ws-api/v3`. Não há endpoints de saque, transferência ou margem. Credenciais entram por ambiente no backend, sem persistência em banco, payloads da API, frontend ou logs. Uma impressão SHA-256 da chave vincula a sessão; trocar de chave não troca a conta silenciosamente. Rotação/revinculação requer evolução própria com conciliação, não exclusão automática do diário.

## Execução e reprodução

Sem credenciais, confira apenas a parte pública:

```powershell
pwsh -NoProfile -File scripts/probe-testnet.ps1 -Output docs/quant/testnet-public-probe.json
```

Com credenciais, o comando abaixo está preparado para **enviar ordens de teste**: limite/cancelamento, compra a mercado, consulta em novo contexto, stop e alvo aceitos/cancelados individualmente, venda e pausa. O diário SQLite fica fora do clone para recuperação. **Este ramo autenticado ainda não foi executado no fornecedor.**

```powershell
pwsh -NoProfile -File scripts/probe-testnet.ps1 -Authenticated -Output testnet-authenticated-result.json
```

Preserve o banco `C:\Users\gusta\backup-config-local\cryptodash-testnet-probe.db` se o comando falhar ou houver ordem incerta. Não recrie o diário nem altere o clientOrderId para contornar um timeout. Consulte/reconcilie a sessão existente. Uma conta Testnet dedicada e sem operações manuais concorrentes é necessária: diferenças externas e resets da Testnet bloqueiam entradas.

Para a interface em uma demo Docker isolada, com volume PostgreSQL persistente e credenciais apenas no backend:

```powershell
docker compose --env-file C:\Users\gusta\backup-config-local\cryptodash-testnet.env -p cryptodash-testnet -f docker-compose.quant.yml -f docker-compose.testnet.yml up --build -d
```

Abra `http://localhost:8088`, entre com a credencial exclusiva da demo documentada no README e abra a Testnet. O compose é de loopback; não exponha as credenciais de login de demonstração na internet. O backend usa `BinanceSpotTestnet__OwnerUserId=1`, que deve corresponder ao usuário autenticado. O perfil desliga paper e jobs pessoais/IA paga. Nenhum servidor foi implantado nesta entrega.

## Contrato e falhas

Fluxo: UI autenticada → `SpotTestnetController` → `SpotTestnetService` → repositório EF / `BinanceSpotTestnetClient` → **Testnet**. `BinanceSpotTestnetWorker` consulta periodicamente e recebe `executionReport` pela WebSocket API.

| Método / rota relativa a `/api/v1/trading/testnet` | Finalidade |
|---|---|
| GET raiz | Configuração efetiva, sessão, saldos e até 100 intenções, priorizando as ativas |
| POST `/connect` | Vincular e conferir conta de teste; começa pausada |
| POST `/reconcile` | Consultar ordens/fills/saldos externos |
| POST `/orders` | Intenção com idempotencyKey, side, type, quantity, price/stopPrice |
| POST `/orders/{id}/cancel` | Persistir solicitação e conferir cancelamento |
| POST `/pause` | Pausar/retomar; afeta somente esta sessão Testnet |

Endpoints exigem JWT e o dono configurado; outro usuário recebe 404. Entradas inválidas recebem 400/422, concorrência 409 e indisponibilidade externa 503. Nenhum endpoint recebe uma chave, URL ou ambiente Live do navegador.

- Intenção e identificador são confirmados no banco antes do POST; `Unknown` é persistido antes da chamada externa. Não há retry de POST nem reenvio de intenção Unknown/Prepared. Uma Prepared recuperada é cancelada sem envio.
- Timeout, 5xx e erro `-1007` deixam envio incerto. A recuperação consulta pelo mesmo clientOrderId; `-2013` não autoriza reenvio. Entradas incertas permanecem bloqueadas.
- O token de concorrência da sessão serializa alterações econômicas, pausa e captura de fills. Se a pausa vencer durante um envio já em trânsito, o estado persistido mantém a solicitação de cancelamento. A ordem ainda pode executar antes de a bolsa confirmar o cancelamento; a interface não afirma o contrário.
- Pausa preserva SELLs, consulta/cancela BUYs e mantém a quantidade já preenchida. Retomada é autenticada e exige razão conferido. Limites de entrada não impedem uma saída que apenas reduz a posição.
- Fills parciais são lançados por `(sessão, exchangeTradeId)` único, tanto por REST quanto por stream. Comissão em BTC/USDT/BNB altera o respectivo ativo; taxas em moedas diferentes não são somadas como se fossem USDT. Não há conversão de P&L de taxa BNB inventada.
- Conciliação compara saldo total livre+bloqueado de cada ativo com baseline mais os fills, incluindo comissões, e detecta ordens externas. ExecutedQuantity diferente da soma de trades mantém entradas bloqueadas até completar a evidência.
- Metadados são lidos em exchangeInfo antes do envio. PRICE_FILTER, LOT_SIZE, MARKET_LOT_SIZE e NOTIONAL/MIN_NOTIONAL são validados localmente. Outros filtros dinâmicos e limites da bolsa continuam autoritativos e podem rejeitar a ordem.
- HMAC assina o conteúdo efetivamente enviado, com relógio da Testnet, recvWindow de 5 s e amostra monotônica. HTTP tem timeout, redirects desabilitados e logs automáticos de URL removidos. 429/418 respeitam Retry-After antes de novas chamadas; falha mutante nunca dispara retry automático.

Padrões configuráveis: adaptador desabilitado, proprietário 1, teto por entrada de 100 USDT, exposição de 250 USDT, orçamento diário de compras de 500 USDT, 20 intenções por dia para liberar entradas, polling de 15 s. Após 100 intenções na sessão de aceite, novas entradas ficam bloqueadas; saídas que reduzem posição continuam permitidas. A API mostra até 100 intenções, priorizando ativas; o diário completo permanece no banco, sem limpeza automática. Limites são hipóteses de teste, não um mandato para operar dinheiro real.

## Evidência executada

```powershell
dotnet build CryptoDash.sln
dotnet test CryptoDash.sln
python scripts/verify-quant.py
python scripts/verify-paper.py
python scripts/verify-testnet.py
cd frontend
npm ci
npm test
npm run build
```

157 testes .NET (19 novos casos), 18 testes frontend e build aprovados. O aceite `verify-testnet.py` sobe um matching engine HTTP de loopback e um processo separado com os controllers, assinatura, parser, serviços e EF reais; só o transporte externo é redirecionado dentro do host de teste. Credenciais de fixture são fixas, aceitas apenas em Testing/loopback; esse encaminhamento e autenticação de fixture não entram no binário publicado. Não há conexão externa nem teste autenticado Binance no CI.

A interface foi exercitada com a API: estado de credenciais ausentes, envio/retomada indisponíveis, seleção de SELL/STOP_LOSS, navegação pelo teclado e viewport de 390 px. O fluxo visual de ordem confirmada pelo fornecedor permanece dependente do aceite autenticado.

O aceite mata/reinicia o processo após um aceite externo com resposta perdida, recupera o mesmo clientOrderId sem repetir POST, confere fill parcial e cancelamento, stop/alvo e preservação da saída na pausa, outro reinício pausado, rejeição, isolamento de usuário e divergência externa. O saldo final é recalculado com Decimal independente: 9.999,95 USDT e zero BTC no cenário sintético. Relatórios separados por SQLite/PostgreSQL em `testnet-fixture-*.json`.

Migrações aditivas `20261207125931_AddSpotTestnetAdapter` e `20261207131044_AddTestnetRiskEvidence`: três tabelas separadas e snapshot dos filtros/limites da intenção. Teste sobre o esquema anterior e restauração do backup paper preservaram 1 sessão, 2 fills, 4 observações e 19.382,436699992 USDT de caixa virtual agregado. Ver `testnet-migration.json`.

Documentação oficial examinada em `binance/binance-spot-api-docs`, commit `95ee7ad7cb206007aa11ff0326258ae2c2315cd8`: [REST Testnet](https://github.com/binance/binance-spot-api-docs/blob/95ee7ad7cb206007aa11ff0326258ae2c2315cd8/testnet/rest-api.md), [filtros](https://github.com/binance/binance-spot-api-docs/blob/95ee7ad7cb206007aa11ff0326258ae2c2315cd8/testnet/filters.md), [User Data Stream](https://github.com/binance/binance-spot-api-docs/blob/95ee7ad7cb206007aa11ff0326258ae2c2315cd8/testnet/user-data-stream.md) e [WebSocket API](https://github.com/binance/binance-spot-api-docs/blob/95ee7ad7cb206007aa11ff0326258ae2c2315cd8/testnet/web-socket-api.md).

Pendências: credenciais e aceite autenticado externo; disparo das proteções/execução parcial em condições observadas na bolsa; OCO e proteção automática da entrada; ligação das estratégias aprovadas à Testnet; rate budgeting de maior escala; rotação de credenciais; soak, alertas e relatórios. Produção, saque e margem continuam ausentes e desabilitados.
