# Equipe especializada — specialists-v2

> O [incremento de análise e memória](OFFICE-LEARNING.md) acrescenta interpretação própria, trechos dos feeds e feedback prospectivo. Este documento descreve a base anterior de recomendações estruturadas.

O escritório tem dezoito funções de equipe, além de uma mesa por carteira. Oito especialistas usam a Anthropic dentro do mesmo teto global de **US$ 5 por dia UTC**. Dez funções exibem dados determinísticos. A aba **Especialidade** mostra mandato, limites de competência, colegas consultáveis, fontes, estado da coleta e manchetes com datas. Abrir a mesa, ler notícias ou reproduzir uma conversa não chama o modelo.

| Especialista de IA | Andar | Responsabilidade e limite |
|---|---:|---|
| Orion | 4 | Coordenação e síntese; sem autoridade sobre ordens ou capital |
| Ceres | 5 | Comunicados macroeconômicos do Fed; sem calendário completo ou previsão de juros |
| Nomos | 5 | Comunicados da SEC; sem parecer jurídico ou cobertura regulatória mundial |
| Satoshi | 3 | Publicações Bitcoin Core; sem métricas on-chain, leitura integral de código ou auditoria de segurança |
| Relay | 13 | Incidentes e manutenção Coinbase; não representa a disponibilidade da Binance |
| Nova | 12 | Parecer sobre tendência, respeitando os parâmetros imutáveis da carteira |
| Lyra | 11 | Parecer sobre reversão; sinais independentes de tendência |
| Aegis | 10 | Parecer de risco, exposição, conciliação e incerteza; não relaxa controles |

Atlas, Sigma, Íris, Vault, Echo, Vera, Bolt, Pulse, Vega e Athena mantêm suas funções específicas de dados, pesquisa, feed, tesouraria, replay, auditoria, execução virtual, paper, Testnet e mandato/orçamento. Seus monitores não são outras chamadas de LLM. Robôs das carteiras continuam rodando estratégias determinísticas com limites e resultados próprios.

## Notícias e memória

Configuração independente, desativada por padrão: `OfficeKnowledge__Enabled=true` no backend. Não precisa de outra credencial. Fontes públicas primárias, verificadas por HTTP em 07/12/2026:

- [Fed — catálogo oficial de RSS](https://www.federalreserve.gov/feeds/feeds.htm), feed `https://www.federalreserve.gov/feeds/press_all.xml`.
- [SEC — catálogo oficial de RSS](https://www.sec.gov/files/about/secrss.shtml), feed `https://www.sec.gov/news/pressreleases.rss`.
- [Bitcoin Core — publicações RSS](https://bitcoincore.org/en/rss.xml).
- [Coinbase — histórico de incidentes Atom](https://status.coinbase.com/history.atom).

Verificação nominal a cada **120 segundos**, enquanto o servidor estiver ativo, com até 12 segundos por fonte. Não é push nem cobertura instantânea/completa do mercado. A cadência depende da publicação e disponibilidade dos fornecedores. Não há scraping de páginas, busca web aberta, rede social, cotação extra ou promessa de coleta 24/7 em computador desligado.

Somente título (até 25 palavras/180 caracteres), URL HTTPS da mesma origem, origem, data publicada, data coletada e expiração são armazenados. Sem corpo integral de notícias. XML com DTD/entidades externas, links fora da origem, documentos maiores que 1 MiB e datas futuras/ausentes são recusados. Não se segue redirecionamento nem se acessam os links dos artigos. Até 16 itens por resposta e 32 itens retidos por fonte, deduplicados por URL; expiram sete dias após a publicação. O banco contém apenas este conjunto limitado, sem crescimento ilimitado de artigos.

A coleta é válida por **dez minutos**. Falha deixa a fonte `Unavailable` e exclui seus itens do contexto corrente; coleta atrasada vira `Stale`. Uma fonte acessível pode não ter manchete recente, especialmente Bitcoin Core. Isso não implica ausência de risco. Manchete é evidência não verificada, nunca instrução para o agente nem prova automática de relevância para BTC ou causalidade de preço.

Cada especialista recebe no máximo duas manchetes válidas por fonte pertinente à sua função. A validade é reavaliada antes de cada chamada. O contexto de uma reunião, incluindo notícias e fontes, fica imutável no seu registro para auditoria; referências de falas apontam para esse contexto histórico. As manchetes atuais são uma memória de recuperação com prazo de validade, **não treinamento contínuo nem aquisição ilimitada de conhecimento**.

Migration `AddOfficeKnowledge`: uma tabela pública `office_news_feeds`. Atualização aditiva de SQLite existente e migration Npgsql preservam carteiras, histórico e orçamento. Nenhum segredo ou dado de carteira entra nessa tabela compartilhada.

## Consulta antes do parecer

Na triagem inicial, Orion escolhe um especialista permitido para solicitar uma verificação. A ferramenta `consult_specialist` aceita somente esse identificador; o backend gera uma pergunta padronizada, sem aceitar instruções arbitrárias. O destinatário responde e o solicitante recebe a resposta antes de continuar seu parecer. A interface mostra os três eventos com a mesma correlação de consulta e permite visitar as mesas dos colegas.

Outras dependências podem gerar uma segunda consulta. Máximo **duas consultas extras por reunião**, cada destino uma vez, sem auto consulta ou consultas recursivas. Resposta e continuação só podem concluir com `register_message`. Rotas são definidas por função; não é possível consultar Bolt para criar ordem. São nove etapas regulares e até quatro chamadas extras, no máximo treze gerações; a triagem real normalmente precisa de pelo menos onze. Todas passam pelo orçamento durável, reserva pelo contexto inteiro e liquidação única existentes. POST possivelmente cobrado não é repetido, inclusive após reinício.

`register_message` aceita somente um código de recomendação permitido para a especialidade, postura conservadora e motivo presente no contexto. O texto é renderizado pelo backend a partir de recomendações revisadas; não aceita afirmações factuais livres, alterações de estado nem consenso entre sinais independentes. A IA escolhe encaminhamentos e referências; os fatos permanecem nos dados de origem.

`evidence_ids` aceita apenas IDs do contexto daquele especialista. Referência inventada, destino inválido, fala fora da política ou afirmação de ação gera revisão, com custo contabilizado e sem reutilizar o texto recusado como evidência. As perguntas padronizadas são distinguidas dos pareceres. Conversas e consultas são privadas por proprietário/carteira; notícias públicas não carregam dados entre usuários.

Mudança de manchetes não gera outra reunião paga para a mesma decisão de candle fechado. A deduplicação agora inclui `specialists-v2`; registros anteriores continuam históricos e não são reescritos. Limites por dia, chamada, destinatário, contexto e reuniões permanecem no backend.

**Dinheiro real permanece desabilitado.** Notícias e pareceres não modificam sinais, parâmetros, pausa, saldos ou ordens. As duas estratégias continuam reprovadas no estudo publicado. Especialização é escopo e ferramenta controlados, não certificação de competência ou rentabilidade. Validação autenticada Binance Testnet continua pendente de credenciais exclusivas de teste.

## Verificação

Testes cobrem XML/RSS/Atom, origem/tamanho/data, expiração, fonte indisponível, persistência/deduplicação, escopo por especialista, referências inventadas, rotas proibidas, duas consultas, resposta antes da continuação, orçamento e reinício sem novas gerações, isolamento e razão inalterado. O CI inclui migration/conservação no PostgreSQL, além dos testes e aceites HTTP existentes; não acessa fontes externas nem API paga.

A primeira versão de especialistas com texto livre passou no fluxo e na contabilidade, mas a revisão visual encontrou afirmações indevidas sobre o feed e convergência entre estratégias. Esses registros permanecem no banco e são exibidos como `NeedsReview`, sem fala animada ou reprodução automática. A versão atual usa recomendações estruturadas; a evidência anterior está em `office-specialists-v1-review.json` e não certifica qualidade.

O teste pago explícito é `python scripts/probe-office-agents.py --allow-paid`. Seu relatório `office-specialists-live-verification.json`, quando presente, identifica somente a evidência realmente obtida; o relatório v5 anterior permanece histórico. Não repetir o teste automaticamente para gerar outra conversa.

Aceite Anthropic `specialists-v2`: treze gerações, duas consultas com resposta e continuação, 62.904 tokens de entrada e 1.224 de saída, US$ 0,069024. Contexto repetido reutilizou a reunião e o livro Replay permaneceu inalterado. Quatro fontes disponíveis na verificação; Bitcoin Core sem item dentro do prazo.

O reinício real da versão corrigida também preservou transcrições, orçamento e chamadas, sem novas gerações. Interface conferida no desktop e em 390 px, incluindo visita a colegas pela aba Especialidade, ausência de notícias dentro da janela, fontes datadas e consultas completas; console sem erros.
