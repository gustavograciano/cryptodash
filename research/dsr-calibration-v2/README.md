# Revisão conservadora da calibração v2

Estudo separado da v1, cujos arquivos e reprovação são preservados. Trata caudas com guarda empírica adicional, correlações de ambos os sinais com blocos conjuntos e degeneração como evento adverso, sem descarte/re-sorteio. Grupos atingidos ficam sem elegibilidade e continuam no máximo global.

`PROTOCOL.md`, `policy.json` e `freeze.json` devem ser publicados antes de testes ou simulações. Python 3.13 e dependências já fixadas no estudo anterior; sem novas instalações locais necessárias.

```text
python -I -m unittest discover -s research/dsr-calibration-v2/tests -v
python -I research/dsr-calibration-v2/scripts/run_revision.py
python -I research/dsr-calibration-v2/scripts/verify_revision.py
```

Reprodução isolada:

```text
python -I research/dsr-calibration-v2/scripts/run_revision.py --output .cache/replay
python -I research/dsr-calibration-v2/scripts/verify_revision.py --results .cache/replay --compare-to results/dev
```

Todos os 158 casos/18 grupos e gates financeiros originais permanecem. DSR mínimo 0,95, guarda global mais rigorosa de 0,975 e erro global superior exigido <=5%. São 20 mil caminhos para calibrar e dois lotes independentes de 20 mil para cada um dos sete nulos, sem parada antecipada nem ajuste após resultado.

Aprovação, se houver, é condicional ao nulo reamostrado/sintético e limitada aos grupos calculáveis. Não homologa estratégia, altera REJECT anterior, abre holdout ou ativa paper prospectivo/real. Dinheiro real/Testnet desabilitados; teto US$10/dia UTC, app/DB local e orçamento de IA intactos; zero chamadas de IA. Resultados e evidência compacta em `results/dev/`.
