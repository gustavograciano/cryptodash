# Paper prospectivo: extensão congelada de sete dias (v1)

Autorização: preservar a carteira de R$500 em BTC + R$1.000 em caixa, dinheiro real e Testnet desabilitados, Anthropic no máximo US$10 por dia UTC compartilhados por toda a equipe. Acrescentar sete dias ao encerramento existente, uma única vez, sem reset de saldo, risco, orçamento, memórias, ordens ou histórico. Só ativar enquanto o período original estiver ativo, com cotação fresca e razão conciliado. Pausa manual permanece preservada.

## Congelamento

A implantação registra `ai_paper_extensions` antes do novo trecho: horário UTC, término anterior e novo, snapshot de patrimônio/preço/quantidade/realizado, perfil e SHA256. A referência do novo trecho é a última marca pública anterior ao registro (separada pelo timestamp); custos prospectivos usam a criação de cada chamada a partir do registro.

O perfil contém hashes dos três binários Domain/Application/Infrastructure publicados, parâmetros da carteira, configuração dos feeds e gatilhos, modelo exato Anthropic, teto, proprietário e flags de segurança. Nunca contém credenciais. Reinícios usam o mesmo registro e não estendem mais sete dias. Alteração do perfil bloqueia novas reuniões, aplicação de propostas e execução de intenções discricionárias pendentes; proteções virtuais existentes seguem ativas. Uma atualização de backend exige um novo protocolo, não regrava o congelamento.

As regras de estratégia, indicadores, notícias, memória, parecer Aegis, dimensionamento e execução permanecem as da aplicação `16fa3f5`: perfil intraday-15m-v1 quando configurado, notícias e memória obrigatórias, entrada até R$150, exposição50%, risco planejado1%, trava diária3%, drawdown10%, seis intenções/dia, taxa0,10% e slippage0,05% adverso por lado. Dados externos e memórias posteriores podem mudar; isso é entrada prevista, não otimização de regras. Pesos do modelo hospedado não são controlados pelo aplicativo.

## Contabilidade congelada

- Trading = patrimônio na última marca do período − R$1.500.
- Realizado = soma de `RealizedPnl` das execuções até essa marca, incluindo taxas pelo custo médio original do motor. BTC inicial usa R$500 como base do experimento, não custo fiscal.
- Em aberto = trading − realizado. Compras não geram lucro realizado.
- BTC inicial mantido = quantidade inicial × preço marcado − R$500. É comparação alternativa, nunca parcela para somar de novo ao realizado/em aberto.
- Incremento do robô = trading − oscilação do BTC inicial mantido. Mede exposição/ações contra BTC+caixa, não demonstra habilidade ajustada ao risco.
- IA: todas as chamadas vinculadas por reunião a esta carteira e usuário, criadas no período, sem paginação, incluindo respostas rejeitadas e revisões de orçamento. Tokens conhecidos usam o custo já persistido em microsUSD. Não se usa o gasto global como se fosse só desta carteira.
- Reservas Reserved/Sent/Unknown sem liquidação têm custo incerto provisionado pelo envelope restante, sem supor chamada gratuita. A liquidação posterior substitui a provisão; não duplica custo.
- USD/BRL fixo5,6878, referência pública Frankfurter de2026-12-07 obtida antes da ativação: https://api.frankfurter.dev/v1/2026-12-07?base=USD&symbols=BRL . É conversão contábil, sem IOF/spread, não uma fatura ou conversão executada. Nunca tratar USDT como USD.
- Líquido conhecido = trading − IA conhecida; líquido conservador exibido = trading − IA conhecida − provisão. Diferença líquida contra hold desconta o mesmo custo, uma única vez. A despesa IA não altera o caixa fictício nem os limites operacionais da carteira.
- Resultados desde o congelamento usam patrimônio e realizado de base e um benchmark que mantém a quantidade existente nesse marco. Custos novos são selecionados pelo timestamp da chamada, mesmo se a reunião começou antes.
- Ao encerrar, patrimônio/preço/realizado ficam associados à última marca anterior ao fim; proteções posteriores não entram no realizado desse relatório. Liquidações de custo API de chamadas anteriores ainda podem corrigir a provisão. Não se inventa fechamento em períodos offline.

## Avaliação

Coletar o futuro, sem selecionar por desempenho intraperíodo, sem criar variantes e sem liberar dinheiro real. Sete dias não são evidência suficiente de rentabilidade robusta. Comparar trading/realizado/aberto/IA/hold, conciliação, bloqueios, perdas, reconexões e períodos sem dados. Nenhum ganho pontual aprova uma estratégia. Critérios e resultados históricos dos158 ensaios permanecem intactos; nenhum arquivo do holdout é lido. Sem consumo de IA nos testes automatizados.
