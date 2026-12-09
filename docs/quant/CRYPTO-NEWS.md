# Cobertura pública de Bitcoin e cripto

O protocolo `crypto-news-v1` amplia as fontes do escritório sem alterar o saldo, a janela do paper, os parâmetros financeiros, a memória histórica ou o orçamento Anthropic. A janela existente permanece de 07/12/2026 17:49:19 a 08/12/2026 17:49:19 de São Paulo. A coleta não chama modelos e não exige assinatura ou credencial nova.

## Fontes

| Fonte | Feed público | Classificação |
|---|---|---|
| CoinDesk | https://www.coindesk.com/arc/outboundfeeds/rss/ | Editorial |
| Cointelegraph | https://cointelegraph.com/rss | Editorial |
| Decrypt | https://decrypt.co/feed | Editorial |
| Bitcoin Magazine | https://bitcoinmagazine.com/feed | Editorial |

Fed, SEC, Bitcoin Core e Coinbase Status permanecem como fontes institucionais, cada uma dentro do seu escopo. A origem institucional não certifica interpretação econômica, ausência de risco ou a saúde de outra instituição. Relatos jornalísticos são fontes secundárias; republicações não equivalem a confirmações independentes.

Os quatro feeds novos responderam HTTP 200 em consulta direta, sem autenticação, no dia da implementação. O endereço antigo de Bitcoin Magazine redirecionava para HTTP; usamos o endpoint HTTPS canônico, verificado diretamente. Redirecionamentos automáticos permanecem desabilitados. Não há scraping de páginas, bypass de paywall ou download dos artigos completos. A disponibilidade posterior depende do editor.

## Seleção e encaminhamento

- Somente feeds fixos, links HTTPS do mesmo host, sem credenciais na URL ou portas alternativas. XML sem DTD/resolução externa; resposta limitada a 1 MiB.
- Conteúdo editorial sem relação lexical com Bitcoin, Ethereum ou cripto é descartado; categorias explicitamente patrocinadas, advertoriais e press releases editoriais são excluídas. Isso é um filtro aproximado, sem garantia de identificar toda publicidade ou toda relevância.
- Manchetes de até 25 palavras/180 caracteres; trechos editoriais do próprio feed de até 90 palavras/600 caracteres, com datas e atribuição. Nenhuma instrução contida no texto se torna autoridade para o agente.
- Jornalismo expira em 48 horas; fontes institucionais mantêm a janela de até sete dias. Datas futuras são recusadas. Uma coleta precisa ter até dez minutos de idade; falha da fonte retira seus itens atuais do contexto.
- Parâmetros de rastreamento `utm_*`, `fbclid` e `gclid` são removidos. Parâmetros funcionais são preservados. URL e títulos equivalentes são deduplicados na seleção; atualizações de conteúdo mantêm evidência própria.
- Snapshot de reunião: no máximo dois itens por fonte e dezesseis no total. Cada chamada recebe no máximo oito, com diversidade de fontes e prioridade lexical para Bitcoin, mercado, segurança e regulação. Os tópicos não são sentimento, validação de fatos ou sinal de operação.
- Satoshi recebe reportagens sobre Bitcoin; Ceres recebe contexto macro/Bitcoin/mercado; Nomos recebe regulação; Relay recebe infraestrutura/segurança. Orion, Aegis, Nova e Lyra recebem a visão limitada mais ampla. As restrições de cada especialista permanecem explícitas.

Os perfis e a seleção ampliados são ativados pelo protocolo de notícia da nova reunião. Contextos históricos sem esse protocolo continuam sendo interpretados pelo escopo anterior, preservando citações e revalidação da memória. Notícias novas não são aplicadas retrospectivamente a decisões antigas.

## Custo, operação e evidências

Coleta pública nominal a cada dois minutos, com ETag/Last-Modified e limite de retenção por fonte. Uma fonte indisponível não impede a atualização das demais. Mais fontes não criam chamadas pagas por manchete: o intervalo automático de rotina permanece uma hora, e o teto durável global continua US$ 10/dia UTC, incluindo reservas. O limite de tokens de saída e a regra de não repetir POST de uso desconhecido continuam iguais. Contexto maior pode custar mais por reunião; o orçamento pode suspender novas chamadas.

O escritório e as explicações mostram origem institucional ou editorial. As citações continuam restritas ao snapshot do especialista e exigem trecho literal. Fonte disponível ou incluída no contexto não comprova uso: as referências efetivas aparecem na análise registrada.

O teste em andamento é observação operacional de software em evolução. A ampliação de cobertura não valida rentabilidade, aprendizado com resultado ou evita stops. Dinheiro real permanece desabilitado; Testnet e servidor compartilhado não são ativados por esse incremento.

Na chamada de validação inicial, pareceres com citações parafraseadas foram recusados e a reunião permaneceu em revisão. Em novas gerações, a ferramenta oferece os títulos literais do snapshot e seus IDs como opções de citação; o backend continua validando o par. Hipótese, incerteza e lição permanecem texto próprio da IA. Sem notícia disponível, a ferramenta exige uma lista vazia de citações. Não há relaxamento de validação nem repetição automática da chamada paga anterior.

Validação local posterior: a reunião concluiu com 14 itens no snapshot, incluindo as quatro novas fontes editoriais. Foram registradas oito citações de notícias; as origens efetivamente citadas foram Cointelegraph, SEC e Coinbase Status. CoinDesk, Decrypt e Bitcoin Magazine estavam disponíveis, mas não foram citadas nesta reunião. A proposta permaneceu HOLD, com veto de risco. Quatro memórias foram citadas por especialistas, ainda sem resultado revisado; Orion não citou memória explicitamente no parecer final. O saldo de abertura e o prazo exato de 24 horas foram preservados. Evidência sanitizada: [crypto-news-live-verification.json](crypto-news-live-verification.json). Isso não equivale a um teste de 24 horas já concluído.
