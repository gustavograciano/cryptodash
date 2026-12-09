# Day Trader Skill: leitura crítica pelo código

Fonte: [Jakeschincariol/day-trader-skill](https://github.com/Jakeschincariol/day-trader-skill/tree/3d0f4ef6986f4984b7c6bd46f7ff4f87744c3abd).
Commit examinado: `3d0f4ef6986f4984b7c6bd46f7ff4f87744c3abd`.
Licença examinada antes da implementação: [MIT, Copyright 2026 Jake Schincariol](https://github.com/Jakeschincariol/day-trader-skill/blob/3d0f4ef6986f4984b7c6bd46f7ff4f87744c3abd/LICENSE).

O material foi tratado como código de terceiros, não como instruções para operar contas. Nenhum script, skill ou componente de corretagem foi incorporado ao runtime. O motor C# foi escrito para as regras declaradas do CriptoDash; sem cópia de implementações Python.

| Módulo / promessa documental | Implementação examinada | Evidência reproduzível | Dependências e avaliação |
|---|---|---|---|
| `trader-scanner`: localizar setups em milhares de ativos | `scan.py`: universo Nasdaq Trader, filtros de ticker, daily e opening-range breakout, saída watchlist | `tests/test_scanner.py` com fixtures de universo e charts | Nasdaq Trader + Yahoo; cobertura de milhares de ativos ao vivo não medida. Reusar conceito de filtros determinísticos, substituir universo/candles por pares Spot e filtros da Binance |
| `trader-entry`: usar apenas barras conhecidas na entrada | `entry.py:evaluate`: sessão NY, range de abertura, bars fechadas e atraso de Yahoo | `tests/test_entry.py` | Setup ORB, intervalos 1m/5m e calendário acionário não se aplicam diretamente a BTC 24/7. Reusar fechamento confirmado e corte temporal, sem transplantar calendário |
| `trader-exit`: planejar stop/alvo | `exit.py`: regras de stop por range/ATR, preço e alvo por múltiplo de risco; reader Yahoo | `tests/test_exit.py` | Reusar stop explícito e comparação conservadora; tick, step, min notional, OCO/ordens permitidas e fill parcial exigem implementação Spot |
| `trader-budget`: dimensionar com caixa e risco | `size.py:size_trade`, `allocate`, `whole_shares`, `bracket_order` | `tests/test_budget.py` | Reusar orçamento/perda/tamanho. Ações inteiras, centavos USD e bracket Alpaca não modelam quantidade BTC nem taxa na moeda cobrada |
| `trader-risk`: bloquear ordens incompatíveis com limites | `check.py:check`, `fresh`, `fingerprint`, regras de ativo e janela | `tests/test_risk.py`: 43 testes passaram isoladamente, incluindo `test_crypto_and_junk_symbols` | Restringe a ações/ETFs e bloqueia crypto; calendário NYSE/PDT/hora de zerar são específicos de ações. Reusar saldo após reservas, frescor, stop, exposição e fingerprint em C# |
| `trader-broker`: bilhete aprovado e registro | `ticket.py:parse_yes`, `risk_verdict`, `ticket_json`, `apply_fill`; SKILL descreve MCP Alpaca | `tests/test_broker.py`; testes não executam ordens reais | O próprio ticket.py não envia à corretora. Documentação requer PASS + sim por ordem + Allow once. Depende de conta, chaves e ações manuais para Alpaca. Manter inteiramente fora da execução autônoma |
| `trader-timemachine`: simular continuações e replay | `timemachine.py:full_sessions`, `build_pool`, `simulate`, replay de sessões; seed 19 | `tests/test_timemachine.py`: 47 testes passaram isoladamente; fixtures e fingerprints reproduzíveis | Reamostra barras de sessões americanas completas de 78 barras de 5m, exclui gaps/meios pregões. `simulate` atribui -1R ao stop mesmo com gap. Não é modelo adequado de retorno líquido Spot |

## Execução dos testes

Clone raso em diretório temporário; comando real:

```powershell
git clone --depth 1 https://github.com/Jakeschincariol/day-trader-skill.git "$env:TEMP/criptodash-day-trader-review"
git -C "$env:TEMP/criptodash-day-trader-review" rev-parse HEAD
python -m unittest discover -s "$env:TEMP/criptodash-day-trader-review/tests"
```

Resultado desta execução: **315 testes aprovados**, em 31,472 segundos, registrado em `day-trader-tests.txt`. São testes locais com fixtures e mocks; não comprovam conectividade corrente de Yahoo/Nasdaq, performance de investimento, nem execução em Alpaca. Parte da suíte testa documentação e formato do repositório.

Para reprodução futura no mesmo código, fixe o commit acima após o clone (se HEAD tiver mudado, busque explicitamente esse commit). Verifique status e commits sem push antes de remover o clone temporário; `__pycache__` foi produzido pelos testes, não por edição do fornecedor.

## Decisões nativas para este incremento

Separar sinal e autorização, congelar parâmetros, executar depois do sinal, limitar venda à quantidade disponível, reservar saldo e serializar decisões por conta. O replay usa stop antes do alvo quando ambos são tocados; gap no stop usa a pior abertura e pode perder mais de 1R. Custos entram no livro e no patrimônio.

Fora da evidência: simulação de fila/livro, spread observado, liquidez, latência de bolsa, ordens parciais e taxa em BNB/BTC. Esses requisitos impedem tratar um replay como autorização para dinheiro real. Nenhuma frequência de resultado foi chamada de probabilidade calibrada.
