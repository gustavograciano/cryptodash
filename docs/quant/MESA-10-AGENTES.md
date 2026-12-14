# Mesa de 10 agentes — uma estratégia por agente (somente paper)

Pedido do Gustavo (14/12/2026): cada agente roda uma estratégia diferente, para diversificar, e o resultado de cada um fica separado para cortar as perdedoras.

## O que foi feito

- `StrategyDesk` (Application): 10 regras diárias determinísticas, sem LLM e sem notícia. Decisão no fechamento UTC, execução no dia seguinte, custo de 0,10% de taxa + 0,05% de slippage por lado (0,30% ida e volta, o mesmo dos estudos anteriores).
- Cada agente tem carteira virtual própria de 1.000 USDT. O resultado é recalculado a partir das velas diárias públicas da Binance: mesma regra + mesmos dados = mesmo resultado. Não há worker, ordem, Testnet nem dinheiro real.
- `GET /api/v1/trading/agents` (somente leitura) e a página `/trading/agents` mostram, por agente: posição para o próximo dia e motivo, P&L do paper, queda máxima, operações, status da regra de corte e o histórico 2018–2024 e 2025–2026.
- Paper prospectivo começa em `StrategyDesk:PaperStart` (padrão 2026-12-15).

| Agente | Estratégia | Família | Entrada | Saída |
|---|---|---|---|---|
| Atlas | Momentum 60 dias | Tendência | fechamento > de 60 dias atrás | fechamento ≤ de 60 dias atrás |
| Orion | Cruz dourada / da morte | Médias | média 50 > média 200 | média 50 < média 200 |
| Bolt | Rompimento Donchian | Rompimento | fecha acima da máxima de 20 dias | fecha abaixo da mínima de 10 dias |
| Pulse | MACD 12/26/9 | Osciladores | MACD > sinal | MACD < sinal |
| Vera | RSI(2) | Reversão | RSI(2) < 10 e preço > média 200 | fecha > média 5, ou 10 dias |
| Lyra | Bollinger 20/2 | Reversão | fecha abaixo da banda inferior | volta à média 20, ou 10 dias |
| Iris | Padrões de candle | Price action | martelo ou engolfo de alta abaixo da média 20 | estrela cadente, engolfo de baixa, ou 5 dias |
| Vault | Alvo de volatilidade | Risco | preço > média 100; tamanho 50% ÷ vol 30d | preço < média 100 |
| Nova | Rotação semanal 10 moedas | Momentum relativo | domingo: maior alta de 30 dias, se positiva | troca na semana seguinte ou caixa |
| Echo | Carry de funding | Carry | funding médio 3d ≥ 0,010%/8h: spot comprado + perpétuo vendido | funding < 0,005%/8h |

Parâmetros são os de livro, escolhidos antes de rodar, sem otimização.

## Histórico (1.000 USDT por agente, custos incluídos)

Reproduzir: `dotnet run --project tests/CryptoDash.StrategyDeskRunner -- <data/dev> <holdout/data> --funding BTCUSDT-funding.csv --out saida.json`. Resultado completo em `research/strategy-desk/historico-2018-2026.json`.

| Agente | 2018–2024 retorno | Sharpe | Queda máx. | 2025–2026 retorno | Sharpe | Queda máx. |
|---|---:|---:|---:|---:|---:|---:|
| Atlas · Momentum 60d | +1310% | 1,03 | 61% | +0,1% | 0,14 | 29% |
| Orion · Cruz dourada | +506% | 0,77 | 67% | −46% | −0,96 | 53% |
| Bolt · Donchian | +1387% | 1,11 | 54% | −19% | −0,39 | 38% |
| Pulse · MACD | +688% | 0,87 | 54% | −14% | −0,15 | 29% |
| Vera · RSI(2) | +37% | 0,32 | 37% | +7,2% | 0,39 | 12% |
| Lyra · Bollinger | −41% | −0,02 | 69% | −13% | −0,20 | 36% |
| Iris · Candles | −2% | 0,12 | 46% | −51% | −2,01 | 51% |
| Vault · Alvo de vol | +1047% | 1,13 | 38% | +3,9% | 0,21 | 25% |
| Nova · Rotação | +1668% | 0,92 | 89% | −78% | −0,92 | 83% |
| Echo · Carry | +30% | 5,36 | 1,4% | −0,5% | −0,91 | 0,5% |
| Referência: segurar BTC | +581% | 0,75 | 81% | −36% | −0,33 | 53% |

## Leitura honesta

- 2018–2024 foi um mercado de alta forte: quase toda regra de tendência "ganha" ali. Isso não é evidência de vantagem; o estudo anterior (158 variantes) já mostrou que nenhuma passa em teste estatístico.
- 2025–2026 (queda de 36% do BTC): só Atlas, Vera e Vault ficaram no positivo, e por pouco. Padrões de candle e rotação de altcoins foram os piores.
- O período 2025–2026 já foi aberto antes (holdout do TSMOM60) e as regras foram escolhidas por quem conhecia o passado. Os números são descritivos, não prova.
- Diversificar entre regras sem vantagem reduz a oscilação do conjunto, não cria lucro. Só o paper a partir de 15/12/2026 é evidência nova.
- Carry: rende metade do funding sobre o capital (metade fica de margem). Com funding baixo em 2025–2026 quase não operou. Ignora risco de base e liquidação.

## Regra de corte (pré-registrada)

Depois de 90 dias de paper, agente com resultado líquido negativo **e** Sharpe negativo aparece como "Cortar". Antes disso, "Em observação". A regra está em `StrategyDesk.CutStatus` e não muda sem novo registro.
