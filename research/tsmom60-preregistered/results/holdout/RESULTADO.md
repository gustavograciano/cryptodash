# TSMOM 60d BTC reprovada no holdout

**Veredito oficial do protocolo B v0.4 em 09/12/2026.** A estratégia passou em três dos quatro critérios obrigatórios. O PSR contra o Sharpe diário do hold ficou abaixo de 0,95. As comparações usaram a precisão integral.

| Critério | TSMOM60 | Referência | Resultado |
|---|---:|---:|---|
| C1 · Retorno líquido positivo | +0,138475% | > 0% (hold −36,485648%) | Passou |
| C2 · Sharpe anualizado pelo menos igual ao do hold | 0,132070 | −0,333568 | Passou |
| C3 · Drawdown máximo menor em módulo | −28,515328% | −52,971766% | Passou |
| C4 · PSR contra o Sharpe diário fixo do hold | 0,7405606555 | ≥ 0,95 | Reprovou |

**DSR com o histórico completo de tentativas: 1,0788464779321388 × 10⁻¹⁰ (limite 0,95).** A estratégia não sobrevive à correção pelo histórico completo das 158 tentativas. A variância populacional congelada dos Sharpes diários é 0,008434259750555216. O DSR é um diagnóstico adicional ao veredito de C1–C4.

## Resultado em USDT

O teste cobriu 699 retornos diários entre 01/01/2025 e 30/11/2026. Ambas as carteiras começaram com 250 USDT. O saldo final inclui taxa e slippage de 0,15% por lado.

| Medida | TSMOM60 | Comprar e manter BTC |
|---|---:|---:|
| Saldo final | 250,346188 | 158,785879 |
| Custo acumulado | 11,676511 | 0,612975 |
| Compras / vendas simuladas | 15 / 15 | 1 / 1 |
| Dias de exposição | 339 de 699 | 699 de 699 |

## Registro da abertura

Gustavo autorizou esta abertura única após reconhecer o uso de 2025 em outras regras. Esse uso limita a independência histórica do teste. O runner conferiu o arquivo BTCUSDT diário e o calendário antes de calcular as métricas. O período está consumido para testes confirmatórios de qualquer hipótese ou ativo. A candidata encerra aqui e permanece bloqueada para promoção. O teste consumiu US$ 0 de IA e operou apenas em simulação.

| Registro | Valor |
|---|---|
| Execução UTC | 2026-12-09 12:00:50.085729 a 12:00:50.715897 |
| Commit do código | `a892f3ed19442e8dcbdf3b5c188973a4e60437bd` |
| SHA-256 do protocolo B v0.4 | `03f84bb68ae45f607e90e9c8aee0ba69f5224dbf0b4322bdf2771b90df4fed08` |
| SHA-256 do arquivo BTCUSDT diário | `ec27919ab13a5761ce1c7a708e00de018ff3e490426a3755a5f50bfc616967ed` |
| SHA-256 da lista das 158 tentativas | `1d1aeea2338663503b4a34f82164da2ae2b245450510a7b7bdf378c9c43f687b` |
| SHA-256 do laudo oficial completo, com os dois livros de operações | `5534d7e1f08ecf47f40b8c1c324f14b1feb6097b52e5770f8b2ac48c7c583d80` |

As regras e os hashes anteriores à abertura estão no [protocolo congelado](../../../../PROTOCOLO-HOLDOUT-TSMOM60.md) e no [manifesto](../../FREEZE.json).
