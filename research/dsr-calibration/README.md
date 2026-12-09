# Calibração estatística do DSR: grupos e correlação

Etapa separada de pesquisa. Os 158 ensaios e decisões anteriores são preservados. Grupos definidos por metadados, nulo conjunto com blocos compartilhados, score de diagnóstico por grupo e proteção do máximo global. Não substitui retroativamente o DSR nem homologa estratégia. Ver `PROTOCOL.md` para regras e limitações; publicar `freeze.json` antes de executar testes ou calibração.

Python 3.13, dependências fixadas em `requirements.txt`, reutilizando o estudo anterior. Pesquisa offline, nenhum acesso ao holdout nem consumo de IA.

```text
python -I -m unittest discover -s research/dsr-calibration/tests -v
python -I research/dsr-calibration/scripts/run_calibration.py
python -I research/dsr-calibration/scripts/verify_calibration.py
```

Reprodução isolada sem sobrescrever os resultados:

```text
python -I research/dsr-calibration/scripts/run_calibration.py --output .cache/replay
python -I research/dsr-calibration/scripts/verify_calibration.py --results .cache/replay --compare-to results/dev
```

Dados publicados até 2024 já vistos; janela comum apenas para calibrar dependência. Validação de erro condicional ao bootstrap e cinco modelos sintéticos de estatísticos, não garantia de cobertura real no mercado. O nulo conjunto mantém todos os grupos e ensaios. Resultados da calibração em `results/dev/RESULTADO.md`, com referências, scores, correlações e amostras dos máximos por grupo.

O verificador usa cálculos separados para referências, limites binomiais e gates; compara quatro reamostragens de dados reais à indexação ingênua, e o CI reproduz toda a execução. Sem alterações no app/DB local; dinheiro real e Testnet desabilitados; teto de US$10/dia UTC preservado. Clones temporários são removidos após publicação e checks.
