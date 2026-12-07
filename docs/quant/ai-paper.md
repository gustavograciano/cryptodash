# Paper IA com notícias e memória

O mandato `news-memory-paper-v1` é um experimento prospectivo separado das regras SMA e reversão reprovadas. Não altera a pesquisa publicada e não comprova rentabilidade. A página `/trading/ai-paper` acompanha uma carteira virtual de R$ 1.500: R$ 500 em BTC e R$ 1.000 livres. Nenhum saldo real ou conta Binance é acessado.

## Abertura e avaliação

`POST /api/v1/trading/ai-paper` exige autenticação e o proprietário configurado. Uma única ativação por usuário usa a chave fixa `brl-1500-v1`; repetir a chamada retorna o cenário existente. `AiPaper:Enabled` é falso por padrão. Na demonstração local autorizada fica habilitado. O GET é somente leitura e isolado por usuário.

A cotação de abertura é o ponto médio do book público BTCBRL. Os filtros de lote, tick e notional vêm de `exchangeInfo`, no domínio público fixo da Binance. A quantidade inicial tem doze casas decimais e não é arredondada artificialmente para um lote negociável. Eventual poeira permanece no saldo. Os R$ 500 são a base de avaliação deste experimento, sem representar preço de compra histórico ou fiscal; não existe fill ou comissão de abertura.

O feed BTCBRL e seus candles ficam separados de BTCUSDT. Não há conversão cambial implícita. Patrimônio = caixa livre + reservado + BTC livre e reservado × preço. Resultado = patrimônio − R$ 1.500; inclui a oscilação do BTC inicial. O benchmark mantém exatamente o BTC inicial e R$ 1.000 em caixa. Comissões simuladas já entram nos saldos. Lucro realizado e não realizado são separados.

O período começa na ativação e encerra novas intenções à próxima meia-noite de São Paulo. A última marca anterior ao fim é congelada; mais de trinta segundos de ausência de cotação é apresentado como atraso. Não inventamos o fechamento de um período offline. Proteções virtuais existentes continuam após o fim, por isso o relatório distingue a marca diária dos saldos correntes. Não há liquidação automática de toda a posição ao encerrar o dia.

## Decisão e execução

Os oito especialistas continuam usando a Anthropic e o diário de aprendizado. Orion pode propor `HOLD`, `BUY` ou `SELL` apenas no encaminhamento final a Bolt. Aegis emite `Veto` ou `AllowPaperExperiment`. BUY/SELL exige hipótese direcional, trecho exato de notícia ainda disponível e fresca, e referência a uma memória própria anterior do analista, presentes no snapshot da reunião. Memórias `Pending` são hipóteses sem resultado validado. O filtro verifica vínculos e validade temporal; não certifica a interpretação econômica da IA.

Reunião incompleta, rejeitada, vencida, falta de notícia, memória, revisão de risco, feed ou conciliação resulta em HOLD. Uma reunião tem até dez minutos; sua conclusão vale por três minutos para aplicação. A decisão é registrada mesmo sem ordem. Sem evidência pertinente, não existe obrigação de operar.

O aplicador usa um novo escopo e relê o saldo depois da reunião. O ID da reunião é a chave única da intenção. Intenção, decisão, reserva e versão da conta são confirmadas na mesma transação. Conflito exige nova leitura; reinício não repete o POST pago. Uma ordem só pode receber fill em um evento público estritamente posterior à decisão. Preço posterior incompatível com reserva, exposição ou limite por entrada recusa a execução.

Limites fixos: R$ 150 por entrada; exposição máxima de 50%; perda planejada por operação de 1%; risco/perda diário de 3%; drawdown de 10%; seis intenções de ordem por dia UTC e intervalo mínimo de cinco minutos. Stop de 2%, alvo de 4%. O stop é observado no stream e não garante a perda máxima em saltos ou indisponibilidade. Somente spot virtual, sem short ou alavancagem. A pausa cancela entradas e suspende novas propostas; proteções continuam.

Custos assumidos: comissão de 0,10% e slippage adverso de 0,05% por fill. Não representam a tarifa VIP ou a execução efetiva de uma conta real. Lotes e mínimo da abertura ficam fixados no experimento; não é uma validação de filtros em produção.

## Operação local e orçamento

O teto Anthropic existente continua global, durável e de até US$ 5 por dia UTC, incluindo reservas de uso desconhecido. O worker prioriza a carteira IA ativa; no máximo uma nova reunião automática a cada quinze minutos, com deduplicação e teto de reuniões do diário. A coleta pública ocorre independentemente das chamadas pagas. Teto esgotado impede novas reuniões; proteções do motor seguem funcionando. O computador deve permanecer ligado e conectado. Não houve implantação no servidor compartilhado.

`scripts/verify-ai-paper-live.py` lê o cenário local e gera evidência parcial, sem ativar carteira, chamar modelo ou enviar intenção. Os testes isolados cobrem abertura, taxas, lote/poeira, cotação posterior, isolamento de moedas, idempotência, concorrência, reinício por novo contexto e fim do dia. A suíte de CI também mantém os testes existentes de reconexão/reinício do transporte e o checksum do estudo publicado.

Dinheiro real permanece desabilitado. Nenhuma API privada da Binance é chamada por esse fluxo e não é necessário conectar banco ou conta de corretora.
