# Paper IA com notícias e memória

O mandato `news-memory-paper-v1` é um experimento prospectivo separado das regras SMA e reversão reprovadas. Não altera a pesquisa publicada e não comprova rentabilidade. A página `/trading/ai-paper` acompanha uma carteira virtual de R$ 1.500: R$ 500 em BTC e R$ 1.000 livres. Nenhum saldo real ou conta Binance é acessado.

## Abertura e avaliação

`POST /api/v1/trading/ai-paper` exige autenticação e o proprietário configurado. Uma única ativação por usuário usa a chave fixa `brl-1500-v1`; repetir a chamada retorna o cenário existente. `AiPaper:Enabled` é falso por padrão. Na demonstração local autorizada fica habilitado. O GET é somente leitura e isolado por usuário.

A cotação de abertura é o ponto médio do book público BTCBRL. Os filtros de lote, tick e notional vêm de `exchangeInfo`, no domínio público fixo da Binance. A quantidade inicial tem doze casas decimais e não é arredondada artificialmente para um lote negociável. Eventual poeira permanece no saldo. Os R$ 500 são a base de avaliação deste experimento, sem representar preço de compra histórico ou fiscal; não existe fill ou comissão de abertura.

O feed BTCBRL e seus candles ficam separados de BTCUSDT. Não há conversão cambial implícita. Patrimônio = caixa livre + reservado + BTC livre e reservado × preço. Resultado = patrimônio − R$ 1.500; inclui a oscilação do BTC inicial. O benchmark mantém exatamente o BTC inicial e R$ 1.000 em caixa. Comissões simuladas já entram nos saldos. Lucro realizado e não realizado são separados.

POST `/{walletId}/complete-24h` estende um cenário ainda ativo até StartedAt + 24h, de forma idempotente, com decisão de auditoria e CAS da conta. Não reabre cenários encerrados, não encurta prazo, não altera saldos nem remove pausa.

O período começa na ativação e encerra novas intenções vinte e quatro horas após a abertura. A última marca anterior ao fim é congelada; mais de trinta segundos de ausência de cotação é apresentado como atraso. Não inventamos o fechamento de um período offline. Proteções virtuais existentes continuam após o fim, por isso o relatório distingue a marca diária dos saldos correntes. Não há liquidação automática de toda a posição ao encerrar o dia.

## Decisão e execução

Os oito especialistas continuam usando a Anthropic e o diário de aprendizado. Orion pode propor `HOLD`, `BUY` ou `SELL` apenas no encaminhamento final a Bolt. Aegis emite `Veto` ou `AllowPaperExperiment`. BUY/SELL exige hipótese direcional, trecho exato de notícia ainda disponível e fresca, e referência a uma memória própria anterior do analista, presentes no snapshot da reunião. Memórias `Pending` são hipóteses sem resultado validado. O filtro verifica vínculos e validade temporal; não certifica a interpretação econômica da IA.

Reunião incompleta, rejeitada, vencida, falta de notícia, memória, revisão de risco, feed ou conciliação resulta em HOLD. Uma reunião tem até dez minutos; sua conclusão vale por três minutos para aplicação. A decisão é registrada mesmo sem ordem. Sem evidência pertinente, não existe obrigação de operar.

O aplicador usa um novo escopo e relê o saldo depois da reunião. O ID da reunião é a chave única da intenção. Intenção, decisão, reserva e versão da conta são confirmadas na mesma transação. Conflito exige nova leitura; reinício não repete o POST pago. Uma ordem só pode receber fill em um evento público estritamente posterior à decisão. Preço posterior incompatível com reserva, exposição ou limite por entrada recusa a execução.

Limites fixos: R$ 150 por entrada; exposição máxima de 50%; perda planejada por operação de 1%; risco/perda diário de 3%; drawdown de 10%; seis intenções de ordem por dia UTC e intervalo mínimo de cinco minutos. Stop de 2%, alvo de 4%. O stop é observado no stream e não garante a perda máxima em saltos ou indisponibilidade. Somente spot virtual, sem short ou alavancagem. A pausa cancela entradas e suspende novas propostas; proteções continuam.

Custos assumidos: comissão de 0,10% e slippage adverso de 0,05% por fill. Não representam a tarifa VIP ou a execução efetiva de uma conta real. Lotes e mínimo da abertura ficam fixados no experimento; não é uma validação de filtros em produção.

## Operação local e orçamento

O teto Anthropic existente continua global, durável e de até US$ 10 por dia UTC, incluindo reservas de uso desconhecido. O worker prioriza a carteira IA ativa e verifica novos gatilhos a cada 30 segundos. Só admite uma tentativa paga por fechamento com BUY/SELL, sem aguardar uma reunião horária. Com `AiPaper:IntradayEnabled=true`, novas análises usam candles 15m e a série 1h permanece como referência no painel. Cooldown de 120 segundos, deduplicação persistida, máximo de 48 reuniões/dia e teto global continuam aplicados. Sem gatilho, não há chamada paga. Veja [o contrato por gatilho](TRADING-CRITERIA.md#avaliação-por-gatilho-e-fase-intradiária). A coleta pública ocorre independentemente das chamadas pagas. Teto esgotado impede novas reuniões; proteções do motor seguem funcionando. O computador deve permanecer ligado e conectado. Não houve implantação no servidor compartilhado.

`scripts/verify-ai-paper-live.py` lê o cenário local e gera evidência parcial, sem ativar carteira, chamar modelo ou enviar intenção. Os testes isolados cobrem abertura, taxas, lote/poeira, cotação posterior, isolamento de moedas, idempotência, concorrência, reinício por novo contexto e fim do dia. A suíte de CI também mantém os testes existentes de reconexão/reinício do transporte e o checksum do estudo publicado.

Dinheiro real permanece desabilitado. Nenhuma API privada da Binance é chamada por esse fluxo e não é necessário conectar banco ou conta de corretora.

## Explicações e auditoria

GET `/{walletId}/decisions/{runId}` retorna o snapshot imutável daquela reunião: notícias e memórias efetivamente citadas por cada especialista, referências explícitas do analista final, contexto apenas disponível, estado original e revisão atual. São leituras sem chamadas pagas, isoladas por usuário/carteira/reunião. Casos Pending não são aprendizado validado.

A auditoria detecta contradições operacionais específicas: descrever recuperação quando o snapshot está Ready, descrever duas carteiras numa conta com uma, ou afirmar sinais de estratégias clássicas sem indicadores calculados no mandato IA. As falas antigas ficam preservadas com alertas; novas respostas com esses problemas são recusadas. Isso não é verificação semântica completa nem certificação da interpretação econômica. Os prompts distinguem fatos atuais do motor e hipóteses históricas na memória. Bitcoin Core Ready com zero itens significa consulta sem publicações na janela, e não fonte indisponível.

No contexto pago do mandato IA, o conteúdo dos casos fica em HistoricalAnalysis, com escopo histórico explícito; IDs atuais continuam verificáveis e o diário original não muda. Nova e Lyra recebem mandatos de hipótese condicional no experimento, sem alegar cruzamento SMA ou banda calculada. As carteiras clássicas mantêm seus perfis e regras.

A janela foi estendida durante o acompanhamento e os filtros/prompt foram corrigidos no decorrer dele. O resultado é observação operacional de uma versão em evolução, não comparação controlada de estratégia imutável. Vinte e quatro horas não bastam para validar rentabilidade. A primeira revisão de memória exige o fechamento futuro de referência e mais vinte e quatro candles; pode ocorrer depois do fim da carteira.

Cobertura pública ampliada, roteamento e limites de contexto: [Bitcoin e cripto](CRYPTO-NEWS.md). A ampliação mantém a janela e o teto financeiro existentes.

## Indicadores e novo teto autorizado

Nova recebe SMA 5/20 e Lyra o envelope percentual de ±1%, calculados de candles horários já fechados com os parâmetros preservados. Notícias e memória continuam exigidas; indicadores não criam ordens por si. O teto autorizado passou para US$ 10/dia UTC, sem zerar consumo ou reservas. [Contrato do snapshot técnico](TECHNICAL-SNAPSHOT.md).

Novo incremento: [critérios claros de compra, venda e espera para Nova/Lyra, com notícias, memória e revisão de risco](TRADING-CRITERIA.md). O protocolo é versionado por reunião, com gatilhos verificáveis e sem dependência universal do Fed. Prazo, saldo e teto de US$ 10/dia UTC preservados.

Para compilar a interface do runtime local em `127.0.0.1:8088`, defina `VITE_API_URL=http://127.0.0.1:5080/api/v1` no ambiente do comando `npm run build`. O endereço padrão de desenvolvimento é outra porta; não copie um build padrão para esse runtime.
