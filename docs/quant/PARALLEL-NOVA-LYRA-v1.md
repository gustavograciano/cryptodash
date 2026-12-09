# Protocolo prospectivo: Nova e Lyra separadas (v1)

Autorização: novo experimento paralelo com capital virtual total R$1.500, sem alterar o teste original congelado, dinheiro real/Testnet desabilitados, teto TOTAL Anthropic US$10/dia UTC compartilhado com o original. Publicar este protocolo e código antes de ativar o paper; testes automatizados usam fixtures e nunca a API paga. Holdout não é usado.

## Capital e período

Divisão fixa50/50: Nova R$750 (R$250 em BTC + R$500 caixa); Lyra idem. Uma única cotação pública BTCBRL na ativação calcula ambas as quantidades. O BTC inicial é saldo de abertura, não compra nem custo fiscal histórico. Não copiar o desempenho, ordens ou memória do teste anterior; não transferir seu saldo. Os R$1.500 paralelos formam uma hipótese comparativa separada, não somam capital operável ao original.

Ativação uma única vez por proprietário, em transação com duas contas/carteiras distintas e seus hashes congelados. Ambas iniciam agora e terminam no horário já registrado no teste original (15/12/2026 às17h49 São Paulo), sem reconstruir o período anterior. Pausas individuais preservam proteções e não fazem transferências entre carteiras.

## Regras

Nova: exclusivamente gatilho de tendência do cruzamento SMA5/20 no último candle15m fechado; Lyra: exclusivamente fechamento na banda inferior/superior de±1% sobre SMA20 para reversão. Não selecionar parâmetros após observar resultados.

Cada uma só convoca reunião paga quando seu próprio gatilho for elegível, uma tentativa por candle, com notícias públicas pertinentes de Bitcoin, memória anterior própria e revisão Aegis. Orion consolida apenas a estratégia titular. O outro especialista de estratégia não participa como fonte de autorização, inclusive em consultas. Especialistas de notícias/risco continuam consultáveis. Memória pertence ao par agente/carteira, não é ajuste de pesos do modelo e não comprova competência. A primeira avaliação pode aguardar por falta de memória anterior.

Entradas até10% do capital inicial da subcarteira (R$75), exposição50%, risco planejado por operação1% (R$7,50), perda diária3% (R$22,50), drawdown10%, intervalo mínimo5min. Limites por carteira não compartilham saldo; sua soma mantém teto planejado R$150/entrada nas duas, exposição inicial R$750 e perda diária planejada R$45. Movimentos, gaps e execução podem ultrapassar perdas planejadas. Até SEIS intenções IA/dia UTC para o paralelo inteiro, com slots duráveis únicos e commit atômico com intenção/reserva. Slots consumidos não são reabertos por cancelamento/reinício. Stops e alvos não ficam bloqueados pelo limite discricionário. Taxa0,10% e slippage0,05% adverso por execução, preço público posterior à intenção.

Modelo, prompts, parâmetros, titular da estratégia e configuração têm hash persistido. Alteração bloqueia novas decisões; não substitui o congelamento. Notícias e novas memórias são entradas previstas. Ao término, últimas marcas anteriores ao fim e custos das chamadas criadas no período compõem o relatório; não fabricar execução offline.

## Isolamento operacional e orçamento

O original continua no processo, binários e banco atuais. O paralelo usa API5081, banco próprio e carteiras novas. Atualizar só o frontend compartilhado para acrescentar a página de comparação não modifica o backend congelado. Verificar hashes dos DLLs, registro de congelamento, término e seed do original antes/depois; não interromper seu processo.

A única escrita do paralelo no banco original é o registro aditivo `parallel_agent_reservations` e as operações atômicas sobre `office_agent_budgets`. Não atualizar cenários, carteiras, ordens, fills, memórias ou chamadas do original. Cada chamada paga reserva o envelope inteiro no MESMO registro diário usado pelo código original ANTES do POST. O débito condicional e a reserva são uma transação SQLite; ambos os processos respeitam spent+reserved<=US$10. Não há um segundo teto deUS$10.

O banco compartilhado precisa existir e conter o orçamento original; falha/ausência bloqueia chamadas. A conexão não cria um banco novo silenciosamente. Reservas sem confirmação ficam retidas, inclusive após crash entre os dois bancos. Não repetir POST após falha. Liquidação idempotente substitui reserva por custo conhecido; resposta recusada continua paga; violação de envelope bloqueia o orçamento global. Não é possível transacionar dois WALs atomicamente: orçamento central é reservado primeiro e nunca liberado sem confirmação, sacrificando disponibilidade em favor do teto. O diário de reserva central é fonte de custo do paralelo mesmo se a cópia local falhar após a liquidação.

O consumo novo reduz o saldo global disponível para o original e vice-versa. Não promete cota igual ou preservação de todo o orçamento para um teste. A ordem dos candidatos elegíveis favorece a carteira com reunião mais antiga, sem chamada adicional quando não há gatilho. As reuniões e os históricos permanecem em bancos separados, para que um worker não consuma a fila do outro.

## Relatório e avaliação

Por subcarteira e no conjunto: patrimônio de trading, realizado, posição em aberto, taxas, IA conhecida/provisionada, líquido, benchmark BTC+caixa e diferença líquida. Soma dos resultados individuais compõe o conjunto; o original não entra nessa soma. Marcas têm horários próprios e atrasos aparecem na tela.

IA baseada nos tokens/diário central, todas as tentativas pagas e provisão do envelope de chamadas Reserved/Sent/Unknown, descontada uma vez. USD/BRL contábil fixo5,6878, referência Frankfurter07/12/2026, sem IOF/spread e sem fatura. Custo de IA é despesa externa; não movimenta caixa virtual nem altera retroativamente risco. Realizado+aberto=trading; líquido conservador=trading−IA−provisão. Comparação BTC inicial mantido não é parcela para somar de novo.

Observar ambos no futuro, sem promover o melhor por retrospectiva, sem afrouxar critérios e sem liberar dinheiro real. Sete dias não validam rentabilidade robusta. Registrar custos, bloqueios, períodos offline e resultados adversos. Nenhum arquivo do estudo ou holdout é necessário para este experimento.
