# Auditoria do CriptoDash — 07/12/2026

Registro histórico do incremento 1. A evidência posterior de feed corrente, paper, reconexão e reinício está em `PAPER-TRADING.md`.

Atualizações: [Spot Testnet](SPOT-TESTNET.md) no incremento 3 e [pesquisa quantitativa/escritório](RESEARCH-AND-OFFICE.md) no incremento 4. As lacunas abaixo descrevem o checkout inicial, não o estado atual. No estudo publicado, ambas as regras reprovaram; dinheiro real permanece bloqueado.

Referência e checkout inicial: `8d96c845b7dde2ba240eb9f960740e1d3a67d6b1`.
Única alteração inicial: `docs/produto/prompt-mestre-criptodash-ai.md` não versionado; conteúdo preservado.
Nenhum commit local sem push foi encontrado no início. Não havia `AGENTS.md` adicional no checkout.

Legenda: **C** = observado no código; **L** = exercitado nesta execução; **I** = integração confirmada nesta execução. Documentação antiga que relata testes não equivale a nova execução.

| Capacidade / fluxo | Evidência (arquivo e símbolo) | Estado inicial | Reuso / lacuna | Aceite / evidência nova |
|---|---|---|---|---|
| Solução .NET 8 | `CryptoDash.sln`; `global.json` | C: SDK `8.0.0` inválido impedia `dotnet test` | Corrigido para `8.0.100`, roll-forward latestFeature | L: 113 testes antigos passaram; suíte ampliada: 121 |
| Login → API → usuário | `LoginPage` → `AuthController.Login` → `AuthService.LoginAsync` → `User`, `JwtTokenService.Generate` | C/L: JWT, senha BCrypt, rate limit | Reutilizar autenticação; mesa filtra o `sub` do JWT por proprietário | I: HTTP anônimo 401; outro usuário não acessa carteira nos testes |
| Aportes → razão local | `NextAportCard`/`AportExecuteModal` → `AportsController` → `AportsService.ExecuteAsync` → `AportExecuted`/`Transaction`; `AportReminderJob` | C/L: chave e fingerprint, índice único, transação | Reutilizar o princípio de atomicidade/idempotência. Não é ordem em exchange | L: testes antigos de aporte, preço, concorrência; novas tabelas não escrevem no razão pessoal |
| Carteira → custo e posição | `PortfolioPage` → `PortfolioController` → `PortfolioService` → `HoldingRecalculator.ApplyAsync` → holdings/transactions | C/L: custo médio ponderado e token de concorrência | Preservar contratos BRL. Modelo pessoal é global, não multicarteira | L: invariantes existentes; nova mesa usa account/wallet e razão em USDT |
| Conciliação | `ReconciliationService.CheckAsync`/`RecalculateAsync`; `ReconciliationJob` | C/L: agrupamento somente por CoinId | Reutilizar comparação independente; não serve para exchange nem duas contas | L: `TradingEngine.Reconciles` por carteira verifica caixa, quantidade, reservas, custo, taxa e P&L; isolamento e pausa compartilhada testados |
| Histórico e indicadores | `PriceChartModal` → `MarketController` → `MarketService` → `PriceHistory`; `PriceHistoryJob`; `IndicatorCalculator` | C/L: diário BRL, HasIntraday; MA arredonda em 2 casas; volatilidade multiplica por sqrt(365) | Não usar como candle operacional de 1h. Não aplicar anualização diária em dados horários | I: snapshot Binance BTCUSDT 1h, UTC, volume BTC, SHA-256; motor usa decimal sem arredondar SMA antes da comparação |
| CoinGecko | `CoinGeckoPriceFeed`, `CoinGeckoMarketDataFeed.GetMarketChartAsync` | C: captura horário; histórico agrega preços diários; volume 24h usa última observação; falha retorna vazio | Preservar dashboard. OHLC aproximado não é candle de Binance. Retenção: 2 anos, backfill até 365 dias | L: testes antigos de fabricação/frescor. Integração corrente CoinGecko não exercitada |
| Alternative.me | `AlternativeMeFearGreedFeed.GetCurrentAsync` → `MarketIndicatorsJob` | C: timestamp reduzido a data; falha retorna null; `MarketService.GetOverviewAsync` usa 50/Neutral sem dado | Não transportar esse fallback para mesa; manter como lacuna do dashboard pessoal | Nova tela informa sentimento indisponível e não o usa no replay. Integração atual não exercitada |
| Notícias e digest | `NewsFeed`/`DigestCard` → `NewsController` → `NewsService` → `NewsCache`/`AiDigest`; `NewsFetchJob`, `AIDigestJob`; CryptoPanic/Anthropic | C: PublishedAt, origem, payload/cache, digest diário, tokens/modelo; não há histórico suficiente de disponibilidade por evento nem preço financeiro por chamada | Preservar digest; não usar notícia presente em decisão passada. Jobs opcionais (`Jobs:Enabled=false`) para demo | I: script inicia sem jobs nem chave Anthropic. Zero chamadas de IA no caminho da mesa |
| Banco / migrations | `AppDbContext.OnModelCreating`, migrations existentes, `DbSeeder.SeedAsync` | C: Npgsql + snake_case; SQLite EnsureCreated em desenvolvimento | Novas seis tabelas isoladas; monetários numeric(28,12), índices únicos e FKs. SQLite existente requer banco de demo novo, não migra automaticamente | I: PostgreSQL 16 atualizado do esquema anterior com transação sentinela preservada; HTTP também verificado com PostgreSQL |
| Frontend e navegação | `App.tsx`, React Query, `apiClient`, Zustand | L: 18 testes e build existentes passaram | Reutilizar auth/cache; rotas `/trading`, `/trading/lab`, `/trading/performance`; lazy loading | I: login, navegação a partir da carteira, replay, laboratório/segunda estratégia, desempenho, teclado e viewport 390px exercitados com API |
| Deploy / configuração | Dockerfiles, compose dev/prod, `.env*.example`, nginx, `StartupValidation` | C: segredos por env; guard de seed/JWT; API Dockerfile tentava restaurar solução sem copiar csproj de testes | Corrigido restore do projeto da API; npm ci com lock; compose exclusivo da demo em loopback; produção não alterada | L: builds locais; configuração de demo sem chaves. Sem deploy real nesta execução |
| Backup / restauração | `deploy/scripts/backup.sh`, `docker-compose.prod.yml`, `docs/specs/01-backup-verificavel.md` | C: arquivo parcial, pipefail, gzip + CREATE TABLE, retenção após validação; volume no mesmo host | Reaproveitar backup, pendentes offsite, criptografia e ensaio periódico. Relato antigo não é aceite novo | Ensaio PostgreSQL desta execução registrado no README deste diretório; script de produção não foi rodado no host real |
| Specs e prontidão | `docs/specs/01`–`15`; `tests/CryptoDash.Application.Tests` | C: specs misturam checklists e relatos; não há mesa quantitativa no commit inicial | Cruzar código e teste; não declarar prontidão de trading com base em dashboard | Esta matriz, teste HTTP e registro de continuidade substituem alegações sem evidência |
| Maestri | busca por `Maestri/maestri` no checkout | C: somente documentos de produto/prompt; contrato de integração ausente | Sem envio implementado. Contrato de integração continua pendente | Não confirmado em integração; nenhuma mensagem enviada a agentes ou terceiros |

## Ambiente e segurança

Exemplos de configuração foram examinados com campos de chave e senha ocultados. Nenhuma credencial Binance foi solicitada. A mesa só cria `Environment=Replay` no servidor; não existe endpoint de ativação live nem adaptador de envio à bolsa.

`npm ci` inicialmente relatou 19 alertas. `npm audit fix` aplicou apenas atualizações compatíveis do lockfile, reduzindo para 8: 4 moderados, 2 altos e 2 críticos. Restam famílias React Router 6 e ferramentas de teste Vitest/tinypool/vite-node. A correção completa sugerida pelo npm muda versões principais; não foi forçada nesta entrega. O servidor de desenvolvimento foi exposto somente em loopback. O build estático não contém servidor Vitest.

## Delimitação da auditoria

I aqui significa integração local com HTTP, banco PostgreSQL ou arquivo histórico oficial, conforme a linha. Não significa integração com Binance de negociação, testnet, feeds correntes, produção GCP, backup remoto ou Maestri. Essas afirmações não foram testadas e não são apresentadas como prontas.
