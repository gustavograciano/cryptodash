# Revisão v2 — caudas, correlação negativa e degeneração, 08/12/2026

Publicar protocolo, implementação, testes e hashes no GitHub ANTES de executar os testes desta revisão. A v1 reprovou em t5, sinais negativos e uma reamostragem degenerada; esses resultados são conhecidos e permanecem imutáveis. A revisão é motivada por falhas já vistas, não um pré-registro anterior à pesquisa original. Novos seeds são fixados antes dos novos testes. Não mudar seeds, limites ou cenários depois para obter PASS; qualquer erro de implementação exige emenda publicada antes de nova execução.

## O que permanece intacto

158 ensaios, 18 grupos por ativo/família da v1, janela comum de 20/01/2022 a 31/12/2024 (1.077 dias), blocos circulares de 14 dias, nulo de retornos centrados e índices de dias compartilhados entre TODAS as colunas. Sem novos trades, estratégias, escolha de vencedor ou acesso ao holdout. Os gates financeiros originais e o REJECT da semanal L60 não mudam. DSR mínimo 0,95 e exigência de limite superior de 95% do erro global <=5% permanecem. Sem dinheiro real/Testnet, teto US$10/dia UTC intacto, pesquisa offline, zero chamadas de IA e nenhuma alteração do app/DB local.

## Margem de simulação e caudas pesadas

Usar 20.000 caminhos de calibração e DUAS validações independentes de 20.000 caminhos cada, sem parada antecipada. Seeds empíricos 202612082101/102/103; seeds sintéticos sequenciais por tripla a partir de 202612082200. O custo é computacional local, não API. Batch 20 e estatísticas suficientes circulares limitam memória.

Manter a referência normal de DSR por grupo da v1 quando ela for calculável. Acrescentar uma confiança empírica contra o máximo do próprio grupo; o score local é o MENOR entre DSR normal e confiança empírica. Exigir score local >=0,95. A confiança empírica usa empates contra a candidata, correção (k+1)/(B+1) e limite superior exato Clopper–Pearson de 99%. Isso impede que a aproximação normal sozinha promova um caso de caudas pesadas.

O máximo global continua contendo todos os 158 ensaios, todos os grupos e suas dependências de ambos os sinais. Reforçar a guarda global para confiança conservadora >=0,975, alvo operacional de 2,5% para dar margem ao requisito externo de 5%, sem diminuir o limiar original de 0,95. Essa margem é uma escolha conservadora de engenharia fixada agora, não garantia sobre mercados futuros. Não estimar um N efetivo escolhido para aprovação.

## Denominadores e draws degenerados, sem descarte

Variância OBSERVADA nula ou dados não finitos continuam interrompendo a execução. Não criar correlação, retorno ou erro-padrão fictícios. Nas amostras nulas, verificar o numerador da variância V=Q−S²/T. Tolerância de cancelamento =8×(T+bloco)×eps×(|Q|+|S²/T|). Numerador <=essa tolerância é um draw/coluna degenerado. Numerador negativo além de quatro vezes essa margem ou dados inválidos causam falha numérica explícita. Não usar epsilon no denominador nem reamostrar até sumir.

Cada draw/coluna degenerado recebe estatístico **+infinito**, a hipótese nula menos favorável. Permanece nos máximos e contagens das caudas, inclusive globais. +Infinito é um marcador de incerteza, não Sharpe econômico. O grupo que tiver QUALQUER draw degenerado na calibração fica `UNSCORABLE`: referência normal indefinida, score local zero e nenhuma elegibilidade. O grupo NÃO é removido da penalização global. Os demais grupos só podem ser utilizáveis condicionalmente se todos os controles globais passarem. Não afirmar validade para grupos bloqueados.

Para estimar o erro-padrão sem tomar desvio de uma série contendo infinito, usar também a distribuição do retorno médio reamostrado dividida pelo desvio OBSERVADO, que é finito e fixo. Erro-padrão usado =MAIOR entre: erro analítico PSR da janela, erro usado na v1 publicada e desvio dessa estatística linear no bootstrap. Nunca reduzir o erro-padrão anterior. O Sharpe reamostrado dos casos não degenerados continua usando seu próprio desvio, como na v1.

Na validação, QUALQUER draw com coluna degenerada conta como evento adverso global, mesmo que nenhum caso seja aprovado. Taxa de erro para validação é a união de aprovação estatística indevida e evento degenerado; não contar duas vezes a sobreposição. Exigir ainda que o limite superior unilateral de 95% da frequência de draws empíricos degenerados, juntando calibração+A+B, seja <=0,1%. Se exceder, rejeitar o método. Ao menos um grupo deve permanecer calculável; todos bloqueados =>rejeição.

## Validações registradas e decisão

Preservar os cinco nulos sintéticos da v1: normal independente, normal agrupado, quase duplicados, t5 agrupado e normal com sinais alternados. Acrescentar t5 com sinais alternados, cobrindo caudas pesadas e correlações negativas juntas. Geradores não truncam nem winsorizam caudas e não tomam valor absoluto da correlação. Eles testam a camada de seleção sob nulos conhecidos, não estimam o nulo de um mercado.

Para o nulo empírico e os seis sintéticos, calibrar uma vez e validar em A e B com referências fixadas. São 14 validações; TODAS devem ter limite superior exato Clopper–Pearson unilateral de 95% da taxa de qualquer evento adverso <=5%. Sem média entre cenários, sem remover o pior. A calibração pode receber `CONDITIONAL_PASS_RESEARCH_ONLY` (ou a variante `WITH_UNSCORABLE_GROUPS`) apenas se todas passarem, a frequência degenerada cumprir o limite e houver grupo calculável. Caso contrário, `REJECT_CALIBRATION`.

Nenhum resultado reaprova a semanal L60, altera o DSR original, abre holdout ou ativa negociação. Scores desta janela são apenas diagnósticos; grupos bloqueados permanecem sem evidência. Aprovação condicional de método não é validação independente de estratégia. Persistem hipóteses de estacionariedade e adequação do bloco, dados já vistos, quantidades/execução simuladas e falta de validação prospectiva.

## Evidência e reprodução

Persistir referências e status dos 18 grupos, scores de todos os 158, erro-padrão e seus pisos, máximos de calibração por grupo (com marcadores infinitos), máximos elegíveis e flags adversas das validações, taxas/intervalos/limites, checkpoints e relatório. Compactar resumos suficientes em vez de um tensor de todas as trajetórias. CI reproduz valores com tolerância 1e-9 e exige decisões, contagens e máscaras exatamente iguais. Verificador separado checa as 14 taxas, limites binomiais, bloqueios, pisos e evidência dos draws.

Referências e distinção metodológica continuam as da [v1](../dsr-calibration/PROTOCOL.md): extensão empírica conservadora inspirada em DSR/PSR e teste conjunto de máximos; não é implementação canônica de DSR, SPA ou stepdown Romano–Wolf. A v1 não será sobrescrita nem renomeada como sucesso.
