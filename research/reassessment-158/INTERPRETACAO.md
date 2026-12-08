# Resultado: nenhuma das 158 configurações passa

**0/158 passes estatísticos e 0/158 passes completos de pesquisa.** A calibração v2 passou condicionalmente nos testes do método, mas a aplicação de seus limites aos ensaios não homologou nenhuma estratégia.

O procedimento de reavaliação foi publicado em `12f875b9ad47d7a4e333ac6e3b68fa5c0bb63fca` antes da classificação conjunta. Hash do congelamento: `ae2b42139410ff0af54b2da65e2915725a93ffabfd72de8bf8096f0baaba8caa`. A calibração, os parâmetros, as seeds e os resultados anteriores não foram alterados.

| Verificação | Quantidade |
|---|---:|
| Ensaios presentes exatamente uma vez | 158 |
| Grupos preservados | 18 |
| Guarda DSR combinada >=0,95 | 0 |
| Confiança global conservadora >=0,975 | 0 |
| Ambos os testes estatísticos | 0 |
| Três gates financeiros nos períodos originais | 27 |
| Aprovação completa de pesquisa | 0 |

Os 27 casos que atendiam retorno líquido positivo, Sharpe superior ao hold pareado e drawdown menor em seus períodos originais também reprovam na barreira estatística necessária. Lucro histórico ou drawdown menor não substituem essa barreira. Não foi preciso gerar novos backtests, hipóteses ou calibrar novamente para concluir a reprovação.

## Exemplos mais próximos pelos scores publicados

| Ensaio | Guarda DSR, mínimo 0,95 | Confiança global, mínimo 0,975 | Resultado |
|---|---:|---:|---|
| Momentum BTC walk-forward | 0,917905 | 0,597816 | REJECT_STATISTICAL |
| BTC momentum diário L30 | 0,917905 | 0,597816 | REJECT_STATISTICAL |
| BTC SMA150 | 0,927420 | 0,586130 | REJECT_STATISTICAL |

O maior valor de confiança global observado foi 0,597816; a maior guarda DSR foi 0,927420. São máximos de casos que podem ser diferentes, não scores combinados para formar uma aprovação. Os valores são diagnósticos da busca, não probabilidades de lucro futuro. O ranking é descritivo e não autoriza selecionar um vencedor alternativo.

## Períodos, controles e integridade

Os scores estatísticos se referem à janela comum de 20/01/2022 a 31/12/2024. Os financeiros originais preservam suas próprias datas, custos e holds pareados. Não foram misturados períodos para declarar aprovação. Como todos falharam na etapa estatística necessária, nenhum ficou pendente de validação de janela pareada para uma possível aprovação nesta rodada.

Todos os 158 checklists estão em `results/dev/all-158.json`, com ID, grupo, três gates financeiros, quatro verificações estatísticas, intervalos, papel, veto de robustez e motivo de rejeição. O resumo por grupo está em `results/dev/groups.json`; nenhum ensaio ruim, controle ou sensibilidade foi omitido. Os quatro auxiliares semanais continuam sem poder de substituir a candidata, e as grades fixas já vistas não viram validação independente de seleção.

Passaram nove testes novos de limites, períodos incompatíveis, controles e veto original. O verificador conferiu os 158 IDs, métricas e flags, todos os 18 agregados e o resumo. O CI reproduz a classificação com decisões exatas e tolerância numérica 1e-9. Os arquivos de origem e congelamentos anteriores continuam imutáveis.

Esta conclusão vale para os ensaios e dados avaliados; não prova inexistência de estratégia viável em todo o mercado. Não houve nova observação independente. Holdout não copiado nem acessado, dinheiro real e Testnet desabilitados, teto de IA US$10/dia UTC preservado, zero chamadas de IA e app/DB local sem alterações. Nenhuma negociação ou paper prospectivo novo foi ativado.
