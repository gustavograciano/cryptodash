# Calibração implementada, mas não aprovada para adoção — 08/12/2026

**Resultado: REJECT_CALIBRATION.** A regra foi implementada e testada, porém não demonstrou todos os requisitos de controle de erro fixados previamente. Nenhum limiar, cenário, grupo ou seed foi alterado para obter aprovação. A semanal L60 continua REJECT no estudo original.

Protocolo, 18 grupos definidos por ativo/família, código e testes foram publicados em `6c63980b9d54f41417e44dfb5633b4ec3f507332` antes dos novos testes. Hash do congelamento: `7cfe1551cdf3105a98457a9484fd99498e25b8256732026e3129994c11dd1a83`. Não houve emenda posterior. Todos os 158 ensaios permanecem na análise, incluindo os ruins e os cinco auxiliares do experimento semanal.

## O que mudou na avaliação estatística

A referência de seleção passa a ser estimada sob um nulo conjunto de retornos centrados, por blocos de 14 dias compartilhados entre todas as estratégias. O método conserva dependência transversal e temporal dentro dos blocos, calcula referência de máximo por grupo e usa erro-padrão nunca inferior ao analítico PSR. A dispersão das médias econômicas de grupos distintos não é usada como se fosse variância de estimação.

O DSR por grupo >=0,95 sozinho não aprova: há também confiança global conservadora >=0,95, baseada no máximo dos 158 ensaios e no limite binomial Monte Carlo de 99%. Assim, os grupos não criam 18 chances separadas de escolher um falso vencedor. A aproximação de N efetivo por correlação média é somente um diagnóstico e não entra nos gates.

Essa extensão studentizada e empírica é uma avaliação nova, explicitamente exploratória, e não uma substituição silenciosa da fórmula canônica. A calibração usa somente o período comum de 20/01/2022 a 31/12/2024, com 1.077 dias já vistos. Seus scores não são diretamente intercambiáveis com o DSR original da semanal calculado sobre 1.764 dias.

## Validação do próprio método

Cada cenário usa 5.000 caminhos de calibração e outros 5.000 de validação, com seeds distintas fixadas. A regra exige limite superior unilateral de 95% da taxa de QUALQUER falso positivo entre os 158 ensaios <=5% em TODOS os cenários.

| Nulo de validação | Falsos positivos globais | Taxa observada | Limite superior 95% | Estado |
|---|---:|---:|---:|---|
| Bootstrap condicional dos retornos | 181/5.000 | 3,62% | 4,085% | PASS |
| Normal independente | 172/5.000 | 3,44% | 3,895% | PASS |
| Normal agrupado | 219/5.000 | 4,38% | 4,886% | PASS |
| Normal quase duplicado | 195/5.000 | 3,90% | 4,381% | PASS |
| Agrupado com caudas t5 | 254/5.000 | 5,08% | 5,621% | REJECT |
| Agrupado com correlações negativas | 243/5.000 | 4,86% | 5,390% | REJECT |

No último caso, a estimativa pontual ficou abaixo de 5%, mas a incerteza ultrapassou o limite exigido; não é evidência definitiva de inflação do erro verdadeiro. No t5, a estimativa pontual também ultrapassou 5%. Os resultados não autorizam afirmar controle de erro em todos os nulos registrados.

Houve ainda **uma coluna/draw degenerado no bootstrap empírico**, com desvio abaixo da tolerância numérica. O protocolo manda registrar esse evento e invalidar a calibração, sem reamostrar silenciosamente até desaparecer. É um motivo adicional de rejeição.

## Resultado diagnóstico da semanal

Na janela comum, o score de diagnóstico por grupo foi **0,845179**, e a confiança global conservadora foi **0,339475**. Ambos ficaram abaixo de 0,95. Não representam probabilidade de lucro futuro. Além dessa reprovação dos scores, o próprio calibrador foi rejeitado; nenhum desses números deve substituir os critérios oficiais do estudo anterior.

Os gates financeiros originais, os trades, os retornos completos e o DSR original `6,34608107899415e-16` continuam intactos. Nenhuma estratégia foi reclassificada ou encaminhada a dinheiro real, Testnet ou paper prospectivo.

## Verificações e limites

Passaram **16 testes novos +33 herdados**. O verificador conferiu os 158 casos, 18 grupos e seis validações com contas separadas para referências, intervalos binomiais e gates. Quatro reamostragens dos retornos reais foram comparadas à indexação direta, independente da otimização de somas circulares. A correlação e os resultados antigos também foram conferidos.

A validação empírica é condicional aos dados vistos e à adequação dos blocos/estacionariedade. Os nulos sintéticos verificam a camada de seleção sob distribuições conhecidas, não a estimação do nulo a partir de um mercado. Mesmo se todos os cenários passassem, isso seria elegibilidade condicional para pesquisa, sem validação independente de estratégia.

O estudo desta versão termina com o método não adotado. Qualquer novo método ou tratamento de degeneração exige outro protocolo publicado antes de novos testes, preservando este resultado negativo. Holdout não copiado nem acessado; dinheiro real e Testnet desabilitados; teto de IA US$10/dia UTC e app/DB local intactos; zero chamadas de IA.
