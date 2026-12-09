# Verificação executada — 07/12/2026

## Backend

`dotnet test CryptoDash.sln`: a primeira tentativa falhou pelo SDK inválido no global.json. Após correção, os 113 testes antigos passaram. A suíte ampliada passou com **121 testes**, incluindo snapshot oficial, próximo evento elegível, repetição, reinício de contexto, isolamento das duas estratégias, conciliação, precisão de parâmetros, gap de stop maior que 1R, bloqueio por limite ausente/inválido e conflito de concorrência após pausa.

O teste de corrida reproduz um processador com estado antigo que tenta salvar depois da pausa: recebe conflito, e seu novo evento não aparece no banco. Não é um teste de envio à Binance, que não está implementado.

## HTTP e reprodução

`python scripts/verify-quant.py` executado com SQLite novo e PostgreSQL 16 vazio. Reinício **real** do processo entre eventos 320 e 321 e entre falha de conexão/retomada; replay completo e repetição de evento conferidos com Python Decimal independente. Os dois relatórios JSON registram os mesmos valores econômicos, inclusive para a segunda estratégia.

| Regra experimental | Patrimônio final USDT | Taxas USDT | BTC remanescente |
|---|---:|---:|---:|
| trend-sma-v1 | 9.719,297574262900 | 190,009319837100 | 0 |
| mean-reversion-v1 | 9.929,155861238400 | 120,918869761600 | 0,05769 |

Ambas começaram com 10.000 USDT e usaram os 744 candles do mesmo snapshot. Os resultados negativos permanecem registrados; a segunda estratégia tem posição em aberto e seu patrimônio é marcado ao fechamento.

## Frontend

Comandos executados: `npm ci`, `npm test`, `npm run build`; **18 testes passaram**. Build TypeScript/Vite concluído. Continua um aviso de chunk principal maior que 500 KB (já existia no baseline); a mesa é carregada por rota lazy.

Com API SQLite em loopback e jobs desabilitados, foram exercitados no navegador:

- Login e link da carteira pessoal para a mesa; estado vazio e criação de carteira virtual.
- Replay de 744 eventos e seleção da trilha; horário e regra, risco, ordem, comissão e lançamentos visíveis.
- Laboratório, escolha da reversão à média e execução em conta nova; desempenho mostrou as duas carteiras no mesmo snapshot.
- Botão de pausa acionado com Enter; estado “Entradas pausadas” observado.
- Perda de conexão injetada; retomada recusada com motivo 422; recomposição do snapshot observada.
- Navegação entre as três telas; viewport amplo e **390×844**; ambiente e pausa visíveis no celular. Posições precedem o gráfico em telas estreitas.
- Paginação da tabela de sinais da página 1 para 2; todas as páginas acessíveis por botões.

A verificação visual encontrou uma falha no posicionamento do import lazy e uma origem CORS incompatível com a porta de teste. O import foi corrigido e o teste usou a origem de loopback exata. Não foram alteradas preferências do navegador ou contas reais.

## Banco, migração e restauração

PostgreSQL 16 em container temporário, porta 55433. Migrou-se primeiro até `20260905214341_AddPriceHistoryHasIntraday`, inseriu-se o lançamento sentinela, e aplicou-se `20261207032316_AddVirtualTradingDesk`. Valores antigos conferidos depois da migração. O schema novo só adiciona tabelas da mesa.

`pg_dump -Fc` + `pg_restore --exit-on-error` em outro banco temporário preservaram a sentinela, uma carteira e 78 fills. Não foi testado o agendamento de produção nem backup offsite.

## Terceiros e segurança

Day Trader Skill no commit documentado: **315 testes locais passaram**, saída em `day-trader-tests.txt`. Isso não confirma feeds correntes ou execução de corretora.

Revisão manual do incremento: autorização por proprietário, ambiente Replay imposto no servidor, ausência de chaves/LLM no caminho de execução, fronteira transacional e token da conta, idempotência, custos e ausência de lookahead nos testes. Sem bloqueador identificado para o **escopo de replay delimitado**. Testnet/live não estão aprovados.

`npm audit` inicial: 19 alertas. Após `npm audit fix` compatível: 8 alertas remanescentes, documentados na auditoria. Analisadores do compilador/xUnit executados; scanner SAST dedicado (`semgrep`) não disponível neste ambiente. Não se afirma varredura SAST completa. Externos assinados, segredos de produção e contas reais não foram acessados.

## Verificação remota

Workflow adicionado: `.github/workflows/quant-verification.yml`, com teste .NET, aceite HTTP SQLite, npm ci/test/build. A conclusão da execução remota deve ser consultada no PR; os resultados locais acima não são apresentados como se fossem CI remoto.
