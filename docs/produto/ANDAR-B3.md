# Andar B3 (WIN/WDO): laboratório em paper

Cada andar do escritório cuida de um mercado. O andar B3 cobre mini índice (WIN) e mini dólar (WDO) e nasce como
laboratório: dados reais do MetaTrader 5, custos da B3 e um agente de controle. Dinheiro real continua bloqueado.

## Por que laboratório e não mesa de estratégias
Estudo de viabilidade de 14/12/2026 (Ibovespa e dólar à vista como aproximação, protocolo congelado):
- Custo deixa de ser o problema: ida e volta no WIN = R$ 2,50 por contrato (12,5 pts), ~5% do movimento de 1h. No BTC era 143%.
- Edge não apareceu: 0 de 50 regras de livro passaram (melhor DSR 0,32; mínimo 0,95).
- A chance real está nos setups do trader, escritos como regra fixa e testados com dados de futuro.

## Peças
| Peça | Onde | O que faz |
| --- | --- | --- |
| Contratos e calendário | `Application/Trading/B3/B3Market.cs` | Ponto, tick, emolumentos, código do contrato vigente (ex.: WINZ26, WDOF27), vencimento, "rolar até", feriados nacionais da B3, IR de day trade com compensação de prejuízo |
| Controle ORB | `Application/Trading/B3/B3Floor.cs` | Rompimento da faixa 09:00–10:00, 1 contrato, stop no lado oposto, zeragem às 17:50, uma operação por pregão |
| Fonte de dados | `Infrastructure/External/B3/B3CsvBarSource.cs` | Lê `WIN_M1.csv` e `WDO_M1.csv` gravados pelo coletor |
| Coletor | `tools/b3-coletor/coletor_mt5.py` | Lê WIN$/WDO$ em 1 min do MT5 aberto da corretora (somente leitura) |
| API | `GET /api/v1/trading/floors/b3` | Relatório do andar, somente leitura |
| Tela | `/trading/office/b3` | Contratos, controles, vagas, próximo passo |

## Regras de rigor
- Período lacrado (`B3Floor:HoldoutFrom` até a véspera de `PaperStart`) não é exibido. Fica para 1 teste pré-registrado.
- Os 3 agentes "Vaga" só viram estratégia depois de: regra escrita pelo trader → pré-registro → teste até 2024 → período lacrado 1x → paper.
- Regra de corte igual à da mesa cripto: 90 pregões de paper com resultado e Sharpe negativos = desligar.

## Configuração (`B3Floor` em appsettings)
`DataDirectory` (pasta do coletor), `PaperStart`, `HoldoutFrom`, `CapitalBrl`, `UsdBrl` (converte emolumentos do WDO), `SlippageTicks`,
`OpeningRangeEnd`, `FlatBy`.

## SaaS
Cada andar é um módulo. Mostrar dado da B3 a terceiros exige licença de distribuição da B3; até lá cada cliente traz o próprio MT5.
