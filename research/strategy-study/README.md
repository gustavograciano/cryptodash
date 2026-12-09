# Estudo de estratégias — desenvolvimento corrigido

Revisão exploratória de 08/12/2026. O pacote recebido é preservado byte a byte em `legacy/`, sem o conjunto lacrado. Nenhum comando desta revisão lê holdout, faz chamadas de rede/IA ou altera o app em execução. Dinheiro real e Testnet permanecem desabilitados; teto do runtime permanece US$ 10/dia UTC. O estudo consome zero desse orçamento.

## Correções e mudanças explícitas

- Treino encerra no último fechamento anterior ao teste. Abertura futura não entra no score de seleção.
- Walk-forward usa uma carteira contínua: mudanças que exigem venda executam e pagam custos; posição mantida conserva seu stop.
- Patrimônio inicial entra no drawdown; custos nas duas pontas e liquidação final entram em estratégia e controle pareados.
- Famílias diárias recebem o risco anunciado, ausente no código anterior: stop ATR14 × 1,5 fixo, limite de caixa, risco de entrada até 1% com custos, orçamento diário restante e trava de entradas após 3% de perda realizada. Isso muda o modelo econômico; não é só uma correção numérica.
- Livro completo de fills com caixa, quantidade, taxas, slippage, risco nominal/líquido/realizado. Verificação independente com `Decimal`.
- DSR principal fixado antes da reexecução sobre todo o registro: 81 guias +57 configurações diárias +15 seletores adaptativos =153. Variância de todos os Sharpes diários sem arredondar. Sensibilidades com N=138 ou variância das 57 diárias não promovem estratégias.

O desenvolvimento original já foi visto. O novo congelamento não transforma esses dados em evidência inédita. Contagem bruta de ensaios dependentes e janelas distintas não é estimativa exata de testes independentes. O benchmark hold usa exposição integral; estratégias usam risco limitado. Dados são a cópia de terceiros recebida, com hashes e validação estrutural; não se alega validação de todos os checksums oficiais Binance. A lacuna horária conhecida e barras sem volume continuam registradas. Stops intrabar têm apenas a precisão do candle.

## Reprodução isolada

Python 3.13, dependências fixadas em `requirements.txt`. Em ambiente Python já provisionado:

```text
python -I -m unittest discover -s research/strategy-study/tests -v
python -I research/strategy-study/scripts/run_guide.py --output .cache/replay
python -I research/strategy-study/scripts/run_families.py --output .cache/replay
python -I research/strategy-study/scripts/verify.py --results .cache/replay --compare-to results/dev-v2
```

As duas execuções usam o mesmo diretório de saída. Os comandos conferem `freeze.json`, os 32 hashes originais e os 20 datasets permitidos antes de simular. Não execute os scripts legados de reconstrução/estudo: foram mantidos apenas como evidência histórica.

`PROTOCOL-v2.md` e `policy.json` fixam regras, grades, custos e gates. `freeze.json` registra hashes de código, testes, política e manifesto legado. Publicar esse congelamento no GitHub antes da primeira execução corrigida. Depois disso, alterações exigem revisão registrada antes de nova execução, sem ajustar regras para salvar resultados.

`results/dev-v2/RESULTADO-v2.md` contém o relatório. O registro completo, folds de treino, retornos diários e livros comprimidos permanecem ao lado dele. O CI reproduz os resultados, compara números com tolerância 1e-9 e exige igualdade exata das escolhas, intervalos e decisões. Nenhuma candidata deste estudo está autorizada para dinheiro real, mesmo se passar gates exploratórios.

Referência da fórmula: Bailey e López de Prado, *The Deflated Sharpe Ratio: Correcting for Selection Bias, Backtest Overfitting and Non-Normality* (2014), [artigo dos autores](https://www.davidhbailey.com/dhbpapers/deflated-sharpe.pdf).
