# Reavaliação dos 158 ensaios, 08/12/2026

Aplicar a calibração v2 publicada em 414ea8f, sem novo fit, hipótese, seed, parâmetro, trade ou observação. Publicar este procedimento/código/testes e hashes antes de executar a classificação conjunta. Os scores já foram calculados e os dados já foram vistos; isso é reavaliação auditável, não nova evidência independente nem pré-registro anterior ao estudo.

Exatamente 153 registros históricos +5 casos do experimento semanal, todos presentes uma vez. Conferir integridade e congelamentos anteriores. Recalcular os gates a partir dos números não arredondados; não confiar apenas nas flags salvas. Não excluir os ensaios ruins, controles ou sensibilidades da contagem.

Barreira estatística necessária: método v2 aprovado condicionalmente com suas 14 validações e qualidade cumpridas, grupo calculável, guarda DSR combinada >=0,95 e confiança global conservadora >=0,975. Limiares e referências da v2 permanecem imutáveis. Nenhum score alternativo, variância ou N será escolhido para promover um resultado.

Conferir os três gates financeiros originais: retorno líquido >0, Sharpe >hold pareado e drawdown menor em magnitude que hold. Usar os JSONs originais em precisão completa e seus intervalos, custos e controles já pareados. Não recalcular custos com valores menores, não trocar hold e não apresentar esses valores como desempenho da janela comum quando não forem.

Os scores estatísticos referem-se exclusivamente à janela comum de 20/01/2022 a 31/12/2024. Financeiros originais podem ter outra janela. Portanto: se falha estatística, REJECT_STATISTICAL; se estatística passa e falha financeira, REJECT_FINANCIAL; se ambos passam, mas o papel é controle/sensibilidade/grade fixa sem validação de seleção, DIAGNOSTIC_ONLY; se o papel é elegível, mas as janelas divergem, REQUIRES_MATCHED_WINDOW_VALIDATION. Não combinar períodos diferentes para declarar PASS. Somente gates completos, papel elegível e intervalos compatíveis permitem PASS_DEVELOPMENT_RESEARCH_ONLY; nunca dinheiro real ou abertura automática do holdout.

Papéis elegíveis a candidato de pesquisa são os 15 procedimentos walk-forward e a semanal L60 fixada. As 81 configurações do guia e 57 fixas diárias continuam desenvolvimento de grades já vistas; os quatro auxiliares semanais são controles/sensibilidades. Nenhum auxiliar substitui a candidata. Reportar separadamente passes numéricos e elegibilidade; não ocultar resultados.

Preservar também o veto adicional de robustez da candidata semanal: sensibilidades e custos dobrados precisam permanecer positivos conforme seu relatório original. Falha desse veto impede aprovação e recebe REJECT_ORIGINAL_ROBUSTNESS; nenhum controle o substitui.

Publicar todos os 158 checklists, contagens agregadas e por grupo e os dez maiores scores de confiança global (desempate por guarda DSR e ID). Ranking é somente descritivo, sem escolher um novo vencedor ou refazer o teste até PASS. Os resultados originais não são sobrescritos. Se alguma candidata precisar de validação de janela compatível, declarar a pendência; não liberar por mistura de métricas. Falha de uma barreira necessária já determina reprovação, sem necessidade de novos backtests para resgatá-la.

Sem acesso/cópia do holdout, rede bloqueada na execução da pesquisa, dinheiro real/Testnet desabilitados, teto US$10/dia UTC preservado e zero chamadas de IA. App/DB local sem alterações. Testes mecânicos cobrem limites exatos, controles, períodos incompatíveis e lista completa; CI reproduz classificação e números. Esta entrega não inicia paper prospectivo nem negociações.
