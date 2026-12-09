# Revisão da calibração: caudas, sinais negativos e degeneração

**Método: CONDITIONAL_PASS_RESEARCH_ONLY.** V1 e semanal originais continuam reprovadas, sem promoção retroativa.

Todos os 158 ensaios em 18 grupos; 1077 dias comuns já vistos. DSR mínimo 0,95; guarda global reforçada a 0,975; limite superior de erro permitido 5%.

| Nulo | Lote | Eventos adversos | Taxa | Limite superior 95% | Estado |
|---|---|---:|---:|---:|---|
| conditional_empirical_block_null | A | 396/20000 | 1.980% | 2.150% | PASS |
| conditional_empirical_block_null | B | 386/20000 | 1.930% | 2.098% | PASS |
| independent_normal | A | 430/20000 | 2.150% | 2.326% | PASS |
| independent_normal | B | 428/20000 | 2.140% | 2.316% | PASS |
| grouped_normal | A | 434/20000 | 2.170% | 2.347% | PASS |
| grouped_normal | B | 449/20000 | 2.245% | 2.425% | PASS |
| near_duplicate_normal | A | 491/20000 | 2.455% | 2.643% | PASS |
| near_duplicate_normal | B | 436/20000 | 2.180% | 2.358% | PASS |
| grouped_t5 | A | 460/20000 | 2.300% | 2.482% | PASS |
| grouped_t5 | B | 430/20000 | 2.150% | 2.326% | PASS |
| signed_group_normal | A | 430/20000 | 2.150% | 2.326% | PASS |
| signed_group_normal | B | 423/20000 | 2.115% | 2.290% | PASS |
| signed_group_t5 | A | 417/20000 | 2.085% | 2.259% | PASS |
| signed_group_t5 | B | 432/20000 | 2.160% | 2.337% | PASS |

Degenerações empíricas: 0/60000; limite superior 95% 0.0050%, permitido <=0,1%. Grupos sem score: `[]`. Eles permanecem na penalização global.

Semanal L60 na janela comum: guarda DSR 0.849642; confiança global 0.344696; gates estatísticos: False. Scores diagnósticos, sem homologação de estratégia.

Amostras degeneradas contam como adversas e não são descartadas. A aprovação condicional do método, se houver, só cobre grupos calculáveis sob os nulos testados, não rentabilidade futura. Holdout lacrado; dinheiro real/Testnet desabilitados; teto US$10/dia UTC preservado; zero chamadas de IA; app local intacto.
