# Experimento BTC momentum 60 dias com decisões semanais

Uma candidata, regras congeladas em `PROTOCOL.md` e `policy.json`. O motor anterior, seu congelamento e seus 153 resultados permanecem intactos. Há quatro casos auxiliares declarados antes dos testes; a penalização principal considera todos os 158 ensaios. Somente a semanal L60 pode ser candidata a um protocolo futuro; diagnósticos não promovem outra variante.

Publicar `freeze.json` e todos os arquivos de implementação antes de executar os testes ou dados históricos. Não chamar novamente o congelador após resultados para substituir o protocolo. Qualquer correção exige emenda registrada e publicada antes da reexecução.

Python 3.13 com as dependências fixadas do estudo anterior. Na raiz do repositório:

```text
python -I -m unittest discover -s research/strategy-study/tests -v
python -I -m unittest discover -s research/btc-weekly-momentum/tests -v
python -I research/btc-weekly-momentum/scripts/run_experiment.py
python -I research/btc-weekly-momentum/scripts/weekly_verify.py
```

Reprodução sem sobrescrever o resultado publicado:

```text
python -I research/btc-weekly-momentum/scripts/run_experiment.py --output .cache/replay
python -I research/btc-weekly-momentum/scripts/weekly_verify.py --results .cache/replay --compare-to results/dev
```

O runner verifica o congelamento próprio e o motor pai, os hashes dos resultados anteriores e os arquivos legados antes de simular. A verificação reconstrói caixa e cada marca diária com Decimal a partir dos fills e candles, recalcula métricas/DSR e reproduz o bootstrap pareado. O CI exige escolhas/decisões idênticas e números com tolerância 1e-9.

Resultados ficam em `results/dev/RESULTADO.md`, com JSONs, retornos, curvas e livro comprimidos ao lado. Desenvolvimento até 2024 já visto; nenhuma observação independente nova. Holdout bloqueado, rede bloqueada durante pesquisa, zero chamadas de IA. Nenhuma mudança no app local, dinheiro real ou Testnet; teto de US$10/dia UTC preservado.
