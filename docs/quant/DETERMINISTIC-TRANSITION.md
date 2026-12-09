# Consolidação determinística — 09/12/2026

Nenhuma estratégia está aprovada. Esta versão não envia dinheiro real, não ativa a Testnet e não inicia o paper prospectivo da candidata. O sinal TSMOM60 é uma função determinística do backend, sem dependência de LLM, notícia, parecer, consenso ou memória própria anterior. A API de ativação recusa o pedido enquanto os próximos gates não forem cumpridos.

## Revisão dos nove PRs empilhados

Base revisada: `8d96c845b7dde2ba240eb9f960740e1d3a67d6b1`; topo `4b6174ac6c52ab9f2363d754c2ea4e19522ae1d5`; 47 commits. A consolidação reúne os componentes abaixo em um PR novo. Os PRs anteriores são substituídos, sem apagar seus branches ou reescrever os resultados históricos.

| PR | Mantido | Retirado do produto ativo |
|---|---|---|
| #1 | Livro paper, conciliação, recuperação/reinício, risco, adapter Testnet e escritório visual | Workers de estratégias SMA/bandas, reuniões e criação de replay/paper pela API |
| #2 | Correções de desenvolvimento: treino sem primeira abertura OOS, orçamento de risco e estado/custos contínuos | Nenhuma promoção dos resultados reprovados |
| #3 | Protocolo, cinco ensaios semanais e resultados como histórico | Ativação da variante semanal; candidata atual é diária fixa |
| #4–#5 | Código e evidências da calibração de DSR como pesquisa histórica | Usá-la para substituir o C4 B definido pelo usuário |
| #6 | Identidades e Sharpes das 158 tentativas corrigidas | Selecionar uma estratégia aprovada: nenhuma passou |
| #7 | Atribuição de IA, baseline e congelamento por fase | Rotas de prorrogação e reuniões novas |
| #8–#9 | Contabilidade e histórico separados de original/v1/v2 | ParallelPaperService automático e propostas LLM no caminho da ordem |

Os componentes legados continuam disponíveis para reproduzir testes sintéticos/históricos. Seus workers não são registrados no produto, os endpoints de criação/reunião retornam 410 e a implementação de modelo de reuniões foi substituída por recusa explícita. O gerador Anthropic antigo sem orçamento também saiu da DI e do Quartz. Os workflows que repetiam buscas/calibrações antigas foram arquivados; a CI preserva testes e integridade do desenvolvimento, sem criar novos ensaios intradiários.

## Separação dos experimentos locais

Os três executáveis publicados anteriormente continuam congelados até `1797367759634` (15/12/2026 17:49:19,634 São Paulo): original 5080, split v1 5081 e v2 5082. Cinco carteiras, três bancos. Esta consolidação não publica binários nesses diretórios, não migra esses bancos, não troca parâmetros, saldos, regras, memórias nem hashes. A nova DI recusa os três nomes de banco legado para impedir uma migração acidental. Os 12 DLLs foram conferidos antes e depois da instalação do encerramento.

O teto de US$ 10/dia UTC continua global e compartilhado; não vira US$ 10 por robô. Os testes antigos mantêm exatamente sua contabilidade congelada. Fases futuras têm identificador, ledger, intervalo, orçamento de IA e resultados próprios: candidata determinística com IA zero; resumo diário com envelope de US$ 0,01 dentro do teto global. Não somar os três experimentos como se fossem uma carteira de R$ 1.500: eles são comparações paralelas, com capital simulado repetido.

`scripts/retirement/Install-Guard.ps1` instala a tarefa `CriptoDash-End-Frozen-15m`, agendada para 17:49:20, sem encerrar o período antes do prazo. Ela também executa ao entrar no Windows e recupera uma execução perdida. Só interrompe processos cuja linha de comando pertence aos três diretórios de runtime conhecidos. Os lançadores foram copiados para backup antes de receberem a recusa de reinício após o prazo. Nada foi encerrado antecipadamente.

O guard e o relatório persistem em `C:\Users\gusta\backup-config-local\cryptodash-retirement`, fora do clone descartável. Resultado futuro: `final-15m.json` e SHA-256. O PC precisa estar ligado para executar no instante marcado; em suspensão/desligado, a tarefa roda na próxima oportunidade. Os próprios mandatos já têm expiração, e os lançadores não reabrem o teste depois dela.

O total desde a criação da carteira original inclui mudanças históricas de regras e intervalo (1h/15m), portanto não é atribuído a uma única estratégia. Somente `frozenPhase`, com baseline e regras congeladas, é usado na comparação de 15 minutos. A parcela anterior permanece histórica e não promove estratégia.

O relatório é de **patrimônio marcado, sem liquidação forçada** do paper antigo: lucro realizado, não realizado, valorização do BTC inicial, incremento sobre essa valorização, taxas já deduzidas, IA confirmada e reserva incerta. Também separa o total desde o início da fase congelada de sete dias. Cobrança sem resposta continua reservada; nunca é zerada para melhorar o líquido. O resultado final de 15/12 ainda não existe em 09/12.

## Preenchimento BTCBRL

`AiPaperQuoteFeed` permanece apenas como fonte histórica de abertura de saldo/marcação; o midpoint não é um fill. No motor preparado para paper BTCBRL, compra consome asks e venda consome bids do book público posterior ao sinal. A quantidade inteira exige profundidade; o VWAP é arredondado adversamente ao tick e a comissão é cobrada separadamente, sem adicionar o antigo slippage fixo.

Book ausente, antigo, anterior ao sinal, cruzado, desordenado, com spread >1% ou sem liquidez suficiente não gera fill. O payload do book, update ID e horário ficam na evidência da observação usada pelo fill. Essa proteção não altera os executáveis congelados. Um snapshot REST é uma aproximação de execução, sem garantia de latência/fila de uma bolsa real. A pesquisa histórica BTCUSDT mantém o custo fixo pré-registrado, pois não dispõe de books históricos.

## Resumo diário

`DailyDigestWorker` é separado de execução: não recebe serviços de ordens ou intenções. Faz no máximo uma geração por dia UTC e proprietário, com Haiku fixado, 192 tokens de saída, entrada limitada e contagem prévia. Usa cinco manchetes públicas como relatos não verificados e um diário descritivo; os valores de carteiras, quando presentes, são cumulativos e não se passam por PnL diário. IDs, fontes e URLs ficam no registro. Abrir a página apenas lê o resumo, sem geração paga.

Reserva durável de US$ 0,01 e chave diária global impedem geração duplicada por reinício ou segunda instância. Resposta desconhecida não é repetida e mantém reserva; custo que viole o envelope suspende o orçamento global para revisão. Não há cache pago, ferramentas de operação, reenvio de POST pago ou reunião recursiva. A contagem de tokens é uma estimativa do provedor, por isso há margem de 2×, limite de bytes e conferência de uso efetivo. Credenciais e dados privados ficam fora do Git.

Configuração separada: `DailyDigest__Enabled`, `DailyDigest__ApiKey`, `DailyDigest__SharedBudgetConnectionString`, `DailyDigest__Directory`. O envelope é fixo em US$ 0,01 e o orçamento compartilhado deve apontar ao banco global existente. **Desativado nesta entrega**, sem nova chamada paga; não há candidata operando para relatar. Não reutilize a configuração/banco de execução dos testes congelados para subir a aplicação nova.

Referências: [contagem de tokens Anthropic](https://platform.claude.com/docs/en/build-with-claude/token-counting), [book público Binance](https://developers.binance.com/docs/binance-spot-api-docs/rest-api/market-data-endpoints).

## Validação e segurança

Testes .NET cobrem livro/risco, proposta histórica, rejeição de workers/modelo no produto, sinal diário determinístico, book, limite global e resumo idempotente, inclusive resposta perdida. A fixture REST/WebSocket de paper continua testando reconexão e processo reiniciado com posição. A fixture Testnet testa assinatura, fill parcial, resposta perdida, cancelamento e conciliação sem credenciais de bolsa. São fixtures locais, não testes autenticados na Binance.

`python -I scripts/verify-deterministic.py` verifica a API de produção com SQLite temporário: autenticação, 410 nos caminhos retirados, 422 na candidata, nenhum saldo criado, escritório somente leitura e zero chamada paga. `dotnet run --project tests/CryptoDash.ResearchRunner -- --verify-dev` chama apenas o desenvolvimento pré-2025; saídas vão a `.cache`, sem sobrescrever a referência congelada. Os testes de pesquisa verificam prefixo, custos, continuidade, critérios e amostras degeneradas. Nenhum deles lê o arquivo lacrado.

Na revisão SAST/DI/HTTP foram removidos os caminhos de geração paga sem orçamento. A auditoria de dependências encontrou [React Router vulnerável](https://github.com/advisories/GHSA-x8j4-g9rr-8j87) e [SQLite nativo antigo](https://github.com/advisories/GHSA-2m69-gcr7-jv3q); esta versão usa React Router 7.18.7 e SQLitePCLRaw bundle 3.0.5. Os runtimes antigos não receberam essa atualização para preservar o congelamento; sua retirada continua agendada. Não houve avaliação autenticada em bolsa nem operação real.

## Limite da alegação de holdout

O arquivo lacrado BTC diário 2025–2026 **não foi aberto nesta entrega**. Entretanto, o estudo C# legado já avaliou 2025 em outras regras e publicou resultados. O arquivo bruto legado que continha 2025 foi removido desta consolidação, a carga foi bloqueada e a CI deixou de reproduzi-lo. Isso não desfaz a exposição passada. A ressalva está no novo protocolo e exige reconhecimento no eventual OK separado para abertura única; não se pode anunciar 2025 como totalmente intocado em todo o projeto.
