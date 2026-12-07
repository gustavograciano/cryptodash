# Continuidade — 07/12/2026

## Incremento 3 — adaptador Spot Testnet

Base `3566f8d`. Adaptador com host Testnet fixo, HMAC, metadados atuais, intenções duráveis, Unknown sem reenvio, consulta/cancelamento, fills parciais e deduplicação REST/stream, comissões por ativo, conciliação externa e pausa. Tabelas e sessão independentes de paper/replay. UI `/trading/testnet`, perfil Docker isolado e runner público/autenticado preparado. Produção não pode ser habilitada.

157 testes .NET, 18 frontend e build aprovados; regressões replay/paper preservadas. Aceite HTTP com processo real passou em SQLite/PostgreSQL, incluindo aceite/resposta perdida/restart sem repetir POST, parcial/cancelamento, proteções, pausa, rejeição e divergência. Migração aditiva preserva o livro paper restaurado do backup. Probe público da Testnet passou.

Gustavo informou que ainda não possui credenciais. **Aceite autenticado e transporte User Data Stream na Binance não foram executados.** Não confundir relatórios de matching engine controlado com ordens enviadas ao fornecedor. Chaves HMAC exclusivas Testnet devem ser configuradas fora do Git; nunca pedir os valores no chat. Passos e comandos em `SPOT-TESTNET.md`.

Este incremento usa ordens explícitas de teste, sem promoção automática das estratégias paper. Sem OCO/proteção automática da entrada; posição sem stop confirmado bloqueia compras adicionais acima do mínimo notional. Pendências e limites completos no documento. As notas abaixo são históricas.

## Incremento 2 — stream e paper contínuo

Base `12982ca`; agora há worker público REST/WebSocket, relógio paper calibrado, backfill paginado e candles indexados, duas carteiras iniciadas juntas, execução em preço observado, evidência bruta por decisão/fill, UI de saúde e perfil Docker persistente. Dinheiro real continua desabilitado: não foi implementado adaptador de ordens.

Novos comandos: `python scripts/verify-paper.py` (fixture com socket/processo reais) e `python scripts/probe-paper-public.py` (Binance pública, limitado no tempo). Aceite controlado passou em SQLite/PostgreSQL; probe público passou com 201 candles, reconexão e reinício. O host local estava cerca de 47 s atrasado; a calibração isolada resolveu a classificação incorreta de eventos futuros mantendo frescor de 15 s.

Veja `PAPER-TRADING.md` e relatórios `paper-*.json`. Não foi realizado soak de 24 h nem deploy externo. O perfil `docker-compose.paper.yml` mantém o worker no servidor e aplica restart; é preciso um host continuamente ativo. O host de teste fica só em `tests/`, com guard Testing/loopback, não na API publicada.

O primeiro CI identificou que `dotnet test` não compila o executável de aceite. O workflow agora compila `CryptoDash.PaperHarness` explicitamente antes do script; o script também falha imediatamente com o comando necessário se faltar o binário.

Pendências: soak em host escolhido, alertas/relatório diário, arquivamento e métricas históricas completas; pesquisa fora da amostra; Testnet, exchangeInfo e conciliação externa; contrato Maestri. Alertas npm herdados permanecem 8. Não habilitar dinheiro real.

## Registro anterior — incremento 1

Primeiro incremento vertical implementado sobre `8d96c84`: demo offline de BTCUSDT/1h, sinal/risco/ordem/reserva/fill/razão, PostgreSQL e SQLite novos, três telas, duas regras experimentais, pausa persistente e falha de conexão injetada.

Verificações: 113 testes antigos após corrigir SDK; 121 na suíte ampliada; frontend 18 testes; build React; aceite HTTP com reinício real nos dois bancos; migração PostgreSQL do esquema anterior preservando sentinela; 315 testes da skill externa. Veja resultados e limites nos documentos deste diretório.

Falhas encontradas durante implementação e corrigidas: migração inicialmente gerada com provider SQLite (descartada e regenerada para Npgsql); ordem de coleções EF não garantida no PostgreSQL (ordenação temporal explícita); tamanho da reserva após lucro; relógio compartilhado de estratégias; import lazy do frontend e origem CORS do teste em porta alternativa. Uma compilação foi interrompida por DLL da API de demo aberta; passou após encerrar o processo de teste.

Próxima fatia: feed público/ingestão contínua com dataset escalável e worker paper, sem alterar o motor para olhar o futuro. Não habilitar dinheiro real nem tratar filtros fixos como exchangeInfo atual. O caminho de Testnet e live não está implementado. Não há contrato Maestri no checkout.

Reproduzir: comandos em `README.md` e `scripts/verify-quant.py`; jobs externos desabilitados na demo. `quant-verification.yml` executa testes/build e aceite SQLite no GitHub. Leia o resultado remoto antes de afirmar CI verde.

Pendência de dependências: npm audit caiu de 19 para 8 após correções compatíveis; atualização principal de router/Vitest precisa de incremento próprio. Não há deploy de produção nesta entrega.
