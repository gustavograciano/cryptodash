# Leitura dos resultados corrigidos — 08/12/2026

**Nenhum dos 153 ensaios passa todos os gates principais de desenvolvimento.** Os quinze procedimentos walk-forward reprovam; as 81 configurações horárias continuam sem lucro. Isso vale para esta grade, dados, custos e modelo de risco. Não demonstra que toda estratégia de cripto falha.

O congelamento foi publicado no commit `cfda7767db6d708df7e205ec20dc09d7cbd3dbbd` antes da primeira execução corrigida. Hash de `freeze.json`: `7186003fbbce6c57144acf569b677dea0a2e438c45f712b606be5f6b6a82a709`. Não houve mudança de código, regras ou limiar após observar esses resultados.

O guia 20 barras / ATR 1,5 / alvo nominal 2R termina com **91,36 USDT no BTC, 85,03 no ETH e 110,65 no DOGE**, partindo de 250. Quantidades de trades e acertos permanecem 530/187, 525/172 e 530/177, respectivamente. A separação explícita de taxa e slippage e as correções de marcação não resgatam essa família.

O momentum adaptativo diário no BTC produz **+121,48%, Sharpe 1,5714 e drawdown de −12,15%**, contra hold de **+965,01%, Sharpe 1,0839 e drawdown de −76,63%**, nas mesmas datas. São retornos de vários anos de desenvolvimento, não previsão diária nem resultado do paper de R$ 1.500. O risco da estratégia foi limitado; a exposição do hold é integral. O resultado anterior de +1.219% usava exposição sem o stop/dimensionamento diário anunciado e não deve ser comparado como se apenas um bug numérico tivesse sido corrigido.

O DSR principal desse momentum é **1,7902965369332258e-12**, abaixo de 0,95, com variância de todos os 153 Sharpes diários. A sensibilidade que exclui as variantes horárias da variância chega a **0,9687293844335918**. Ela ultrapassa 0,95, mas foi congelada como diagnóstico sem poder de aprovação; não foi escolhida depois para promover o resultado. A sensibilidade com os 138 ensaios fixos continua reprovando, em **3,6809550750727015e-12**. Essa grande diferença é visível no JSON e reforça a limitação do ajuste sobre uma busca heterogênea; não é evidência estatística robusta a escolhas de modelagem.

Foram reconciliados **93.740 fills em 181 livros**, incluindo controles pareados, com cálculo independente em `Decimal`. Caixa, quantidades, custos, risco de entrada e resultado líquido fecham; os retornos persistidos também reproduzem métricas e DSR. Os 32 arquivos do pacote legado continuam com os hashes recebidos. Os 19 testes incluem contraprovas temporais, cobrança de venda ao mudar de janela, risco com gaps, limite diário, drawdown inicial e bloqueio de holdout/rede.

Permanecem limitações: desenvolvimento já visto, dados de terceiros sem todos os checksums oficiais, universo de amplitude fixo, precisão apenas de candles, dependência entre ensaios e janelas distintas, ausência de filtros reais de lote/liquidez e de um teste final independente. O conjunto lacrado não foi copiado nem acessado pelos comandos. Nenhuma conclusão desta revisão autoriza abri-lo ou ativar dinheiro real.

O app local não foi alterado por esta entrega. Dinheiro real e Testnet continuam desabilitados, o limite de IA permanece **US$ 10 por dia UTC** e esta pesquisa realizou **zero chamadas de API de IA**.
