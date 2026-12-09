# Revisão v2: aprovação condicional do método, sem aprovação de estratégia

**Resultado: CONDITIONAL_PASS_RESEARCH_ONLY.** A revisão passou nas 14 validações registradas. Isso permite considerar o método apenas para pesquisa sob os nulos e hipóteses avaliados. A v1 continua REJECT_CALIBRATION, a semanal L60 continua REJECT e nenhuma operação ou validação prospectiva foi ativada.

Protocolo, implementação e testes publicados em `c97a594f202abd2406f441ad13c74be498b1b3f3` ANTES de executar os novos testes. Hash do congelamento: `6349c5279264bf4040da8da5451537a8e72c49eef97eb31490b40a69b14be8de`. Não houve emenda, escolha de seed favorável ou alteração de limite após os resultados.

## Revisão conservadora

- Mantidos todos os 158 ensaios, 18 grupos, dados e critérios financeiros originais.
- DSR mínimo 0,95; confiança da guarda global REFORÇADA de 0,95 para 0,975, dando margem ao controle externo de erro de 5%.
- Acrescentada confiança empírica de grupo; o score local é o menor entre essa confiança e a referência normal. Caudas não são truncadas nem winsorizadas.
- Erro-padrão nunca inferior ao analítico nem ao da v1; escala linear de bootstrap evita desvio indefinido sobre marcadores infinitos.
- Draw degenerado recebe estatístico nulo +infinito, continua na penalização global e conta como evento adverso na validação. Grupo afetado fica sem score/elegibilidade; não há descarte nem re-sorteio. Variância observada inválida continua causando falha.
- 20 mil caminhos para calibrar e dois lotes independentes de 20 mil para validar cada nulo, incluindo agora t5 com sinais negativos.

## Controle de erro registrado

Todos os 14 limites superiores unilaterais de 95% ficaram abaixo de 5%. Os maiores limites entre os dois lotes de cada cenário foram:

| Cenário | Maior limite superior de erro |
|---|---:|
| Bootstrap condicional dos retornos vistos | 2,150% |
| Normal independente | 2,326% |
| Normal agrupado | 2,425% |
| Quase duplicados | 2,643% |
| t5 agrupado | 2,482% |
| Normal com sinais negativos | 2,326% |
| t5 com sinais negativos | 2,337% |

As taxas e contagens dos dois lotes permanecem no JSON e no relatório automático; não se escolheu o lote favorável. O objetivo externo de 5% não foi afrouxado: a margem interna ficou mais estrita. As comparações são testes nulos da camada estatística e do bootstrap condicional, não demonstração de controle em todo mercado/regime possível.

Não apareceram eventos degenerados nos 60 mil caminhos empíricos desta revisão. O limite superior de 95% dessa frequência foi aproximadamente 0,005%, abaixo do teto pré-fixado de 0,1%. Isso não prova inexistência de degenerações futuras. Os testes mecânicos forçam draws degenerados e confirmam contagem, marcador desfavorável, bloqueio do grupo e rejeição quando a qualidade é insuficiente. Nenhum grupo ficou bloqueado nesta execução.

## Estratégia e limites da evidência

Na mesma janela comum de calibração, 20/01/2022 a 31/12/2024, a semanal L60 teve guarda DSR **0,849642** e confiança global conservadora **0,344696**. Ela falha tanto em 0,95 quanto na guarda global de 0,975. São diagnósticos sobre 1.077 dias já vistos, diferentes da avaliação original completa; não substituem o DSR histórico ou os gates financeiros.

O método passou condicionalmente, mas continua sem criar novas observações independentes. Persistem pressupostos de estacionariedade, adequação do bloco, limitação dos cenários sintéticos e uso de dados de desenvolvimento já explorados. Nenhuma candidata foi homologada e os resultados negativos anteriores não foram reescritos.

## Verificação e entrega

Passaram 14 testes novos +49 herdados, totalizando **63 testes de pesquisa**. O verificador conferiu os 158 casos, 18 grupos, 14 lotes de validação, limites binomiais, bloqueios, pisos e 12 checkpoints de retornos reais via indexação direta. Também regenerou os lotes sintéticos para conferir máximos elegíveis. O CI reproduz resultados e evidência com seeds/dependências fixos, decisões e máscaras exatas e tolerância numérica 1e-9.

Holdout não copiado nem acessado; dinheiro real e Testnet desabilitados; teto de IA US$10/dia UTC preservado; zero chamadas de IA; app/DB local intactos. Aprovação condicional de método não autoriza abrir o holdout, operar real ou iniciar paper prospectivo automaticamente.
