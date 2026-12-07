# Pesquisa quantitativa e escritório virtual — incremento 4

> A pesquisa abaixo permanece vigente. A interface e a coordenação evoluíram no [incremento 5: escritório 3D e agentes Anthropic](OFFICE-3D-AGENTS.md); descrições de ilustração e ausência de agentes neste documento registram a entrega anterior.

As duas regras foram avaliadas em um protocolo registrado antes do cálculo. **Ambas reprovaram**: o sistema executa os testes, mas as estratégias não passaram nos critérios econômicos. Dinheiro real continua bloqueado. A pesquisa não promove carteiras para paper ou Testnet.

## Resultado publicado

BTCUSDT Spot, candles de 1h em UTC de janeiro/2022 a dezembro/2025. Capital inicial de 10.000 USDT por trajetória; resultados líquidos de comissão, slippage e arredondamentos adversos.

| Medida | Tendência SMA | Reversão à média |
|---|---:|---:|
| Retorno de desenvolvimento, jan/2023–set/2025 | −13,00% | −14,25% |
| Operações encerradas no desenvolvimento | 306 | 225 |
| Drawdown horário | 15,02% | 15,13% |
| Trimestres positivos | 0/11 | 2/11 |
| Vizinhas positivas na sensibilidade | 0/8 | 0/8 |
| Risco conservador: maior entre DD horário e P95 dos blocos | 23,57% | 24,89% |
| Retorno com custos dobrados | −14,89% | −14,89% |
| Retorno da regra-base em conta contínua, sem refits trimestrais | −12,21% | −14,92% |
| Avaliação final reservada, out–dez/2025 | 0%, sem operações | 0%, sem operações |
| Walk-forward / sensibilidade / bootstrap / custos adversos | Reprovados | Reprovados |

Caixa e pico de patrimônio continuam entre os testes trimestrais. O bloqueio por drawdown permaneceu ativo até o período final: zero operações nessa janela **não demonstra rentabilidade**. O limite de 15% impede novas entradas, mas gaps, posições existentes e custos podem levar a perda observada além desse nível. Não foi reiniciado capital ou risco para produzir novos trades.

O arquivo [research-report.json](research-report.json) contém candidatos de treino, parâmetros escolhidos, janelas, curvas, trades, comissões e distribuições. SHA-256: `A2EFCD3C1AAA83D837FC1B54F07EFB26A7424446B7DEBD7B3A1F3325C1AEB7E9`. Geração registrada: `2026-12-07T13:58:33.1809466+00:00`.

## Testes implementados

O contrato completo está em [RESEARCH-PROTOCOL-v1.md](RESEARCH-PROTOCOL-v1.md), executado como `research-v1.1`.

1. **Walk-forward:** treino móvel de 12 meses, teste seguinte de três meses, avanço de três meses. Nove candidatos por treino; pontuação retorno líquido menos metade do drawdown, mínimo de 20 trades, desempate por ordem fixa. Onze janelas de desenvolvimento e uma final reservada. Aquecimento só com passado; nenhuma ordem antes da janela. Ordens de entrada usam a abertura seguinte. Cancelamento de pendências e liquidação com custos no último fechamento foram definidos no protocolo antes da execução.
2. **Sensibilidade:** nove trajetórias com fatores 0,8 / 1 / 1,2 em torno dos parâmetros escolhidos exclusivamente no treino de cada janela. O centro coincide exatamente com o walk-forward. Cada vizinha conserva seu próprio caixa e risco; o período final não participa. A exigência de seis vizinhas positivas e mediana positiva não foi relaxada após observar perdas.
3. **Bootstrap em blocos:** 5.000 trajetórias para cada bloco circular fixo de 3, 5 e 10 trades líquidos, mesma seed `20261207`, sorteio sem viés de módulo e percentis nearest-rank. Usa retorno líquido por capital antes da entrada, preservando dependência local dentro do bloco. Amostras menores que 100 trades são inconclusivas. O risco conservador considera também o drawdown horário, pois uma sequência de trades encerrados omite excursões intratrade. O fator de exposição mostrado é indicativo e nunca altera carteiras.

O cenário adverso dobra comissão de 0,1% para 0,2% e slippage de 0,05% para 0,1%, preservando a escolha do treino. O benchmark compra e mantém BTC com 100% de exposição; as regras têm teto de 25%. A regra-base sem otimização usa uma conta contínua: não tem os refits e fechamentos trimestrais do walk-forward. Essas diferenças aparecem na interface.

Os critérios são escolhas deste protocolo, não uma certificação universal. Bootstrap condicionado à amostra não prevê novos regimes, liquidez ou incidentes futuros; frequência de perda simulada não é probabilidade calibrada de perda futura. A pesquisa não calcula PBO/CSCV nem controla toda a multiplicidade de hipóteses. O período final já foi examinado; uma nova hipótese exige uma nova versão e outra validação. Referências de contexto: [Bailey et al., The Probability of Backtest Overfitting](https://www.davidhbailey.com/dhbpapers/backtest-prob.pdf) e [Politis e Romano, The Stationary Bootstrap](https://users.ssc.wisc.edu/~behansen/718/Politis%20Romano.pdf). Nosso reamostrador usa blocos circulares de tamanho fixo, e não os comprimentos aleatórios do stationary bootstrap.

## Dados e reprodução

Foram importados 48 ZIPs oficiais da Binance Vision, cada um com CHECKSUM conferido. São **35.063 candles**, não 35.064: falta a abertura de `2023-03-24 13:00 UTC`, e o candle das 12:00 teve fechamento de origem antecipado. A importação inicial parou nessa diferença antes de medir resultados. A emenda v1.1 preserva o fechamento original no manifesto, espera o horário nominal para decidir e não inventa OHLCV nem a barra ausente. A lacuna cancela entradas pendentes, preserva saídas e exige novamente uma janela consecutiva de aquecimento. Uma fonte alterada não pode substituir silenciosamente o snapshot fixado por hash.

Snapshot normalizado: [CSV gzip](data/BTCUSDT-1h-2022-2025.csv.gz), [manifesto](data/research-data-manifest.json), SHA-256 do CSV `F2DD0D40857AB03C9ED67F72B8C78E55CF9CB9AFCFBF9200A6EE2B41AA8563A9`. Veja a [licença e atribuição](data/RESEARCH-DATA-LICENSE.md): os dados e resultados derivados são para pesquisa pessoal/não comercial, sob CC BY-NC-SA 4.0 e os termos Binance Vision, separados da licença do código. Esse corpus não alimenta execução real.

Na raiz, com .NET 8 e Python 3:

```powershell
dotnet test CryptoDash.sln
dotnet run --project tests/CryptoDash.ResearchRunner -- --verify docs/quant/research-report.json
python scripts/verify-research-office.py
```

`--verify` recalcula tudo offline e exige o mesmo JSON byte por byte, preservando o instante de geração publicado. Arquivos de protocolo e resultado têm LF fixado em `.gitattributes`. O recálculo local levou aproximadamente um minuto. `scripts/import-research-data.py` permite conferir a origem pública; não é necessário baixar dados para reproduzir o estudo no CI. `--write` publica um novo artefato deliberadamente; não deve ser usado para esconder uma divergência de verificação nem para ajustar critérios a resultados conhecidos.

O motor compartilha sinal, risco, reserva, execução, custo e conciliação com o replay. O runner usa um grafo de trabalho limitado, totais completos do razão e cache de parâmetros invalidado quando a configuração muda. Isso permite anos de pesquisa sem alterar o limite do replay interativo original. Testes comparam esse caminho com o razão integral, inclusive liquidação de fronteira e comissões.

## Escritório com 16 andares

Abra `/trading/office` após o login. A ilustração interativa usa corte arquitetônico, elevador, salas, terraço e rótulos laterais inspirados na referência enviada. Clique, use Enter/espaço ou o seletor de andar. A coluna de inspeção apresenta estado, responsável, evidência e acesso à função. O layout adapta o prédio e os controles a celulares.

| Andar | Função ligada ao produto |
|---:|---|
| 16 · Terraço | Visão das carteiras virtuais do usuário |
| 15 · Diretoria | Mandato e bloqueio de dinheiro real |
| 14 · Binance Testnet | Estado real de configuração/sessão do adaptador de teste |
| 13 · Binance Paper | Carteiras paper e saúde do feed selecionado |
| 12 · Tendência | Parecer da pesquisa e carteira da regra, quando existir |
| 11 · Reversão à média | Parecer da pesquisa e carteira da regra, quando existir |
| 10 · Gestão de risco | Pausa, proteção, conciliação e disponibilidade |
| 9 · Execução | Ordens e fills de uma decisão registrada |
| 8 · Auditoria | Conferência do razão |
| 7 · Sala de replay | Acesso ao cenário histórico original |
| 6 · Reserva | Caixa livre, caixa bloqueado e exposição |
| 5 · Observatório | Qualidade do feed e lacunas |
| 4 · Analistas | Regras determinísticas e justificativas |
| 3 · Laboratório | Walk-forward, sensibilidade e bootstrap |
| 2 · Central de dados | Fonte, tamanho, hash e anomalias do snapshot |
| 1 · Térreo | Acesso à carteira pessoal |

A trilha dado → regra/analista → risco → execução → auditoria usa uma decisão da carteira selecionada e sua correlação. Sem carteira ou decisão, a tela mostra ausência de dados. Figuras nas salas são decoração; **não há agentes generativos conversando ou corretoras adicionais conectadas**. A mesa realiza zero chamadas de LLM; o digest pessoal continua separado. Um analista não elimina stops ou garante ganho.

O laboratório em `/trading/research` permite alternar estratégias/testes, examinar candidatos de treino por janela, selecionar vizinhas, comparar blocos, ocultar o benchmark e paginar trades. Ele apresenta um estudo publicado e versionado: abrir a tela não dispara otimização ou uma simulação em segundo plano.

## API, isolamento e verificação

`GET /api/v1/trading/research` retorna o estudo publicado. `GET /api/v1/trading/office?walletId=<id>` retorna os 16 andares, carteiras do proprietário, estado corrente e trilha. Ambos exigem JWT; anônimo recebe 401 e carteira de outro usuário recebe 404. Sem `walletId`, há preferência por carteira Paper do proprietário. A pesquisa não contém dados de contas pessoais. A consulta não cria ordens nem altera saldos. A tela atualiza o escritório a cada dez segundos; o cache privado é separado por sessão.

Não há novas entidades ou migrations neste incremento. `dotnet ef migrations has-pending-model-changes` com Npgsql confirmou ausência de mudanças no modelo.

Evidência local: 172 testes .NET, 18 testes frontend e builds aprovados; reprodução exata do relatório; aceites de replay, paper e Testnet controlada preservados. [office-verification.json](office-verification.json) registra recálculo independente com Python Decimal de todos os trades publicados, separação das janelas, quantidade de trajetórias, estados reais de pausa/trilha, autenticação e isolamento de proprietário. O workflow `quant-verification.yml` repete a reprodução e o aceite HTTP além das regressões existentes.

A interface foi exercitada com a API em execução no desktop e em 390 px: seleção de andares por clique/teclado/seletor, janelas, benchmark, vizinhas, blocos, troca de estratégia e paginação. Nenhum erro de console foi observado; permanecem avisos herdados de migração futura do React Router. Os oito alertas npm herdados não foram tratados neste incremento.

Durante a revisão, o bootstrap foi corrigido para usar exatamente a mesma seed registrada nos três tamanhos de bloco, antes da publicação final; nenhum parâmetro ou critério econômico foi alterado para melhorar o resultado. A evidência de reprodução refere-se ao relatório final com hash acima.

Sem deploy de produção ou soak de 24 horas nesta entrega. O aceite autenticado na Binance Spot Testnet continua pendente de credenciais exclusivas de teste, que Gustavo ainda não possui. Os testes controlados não substituem essa integração externa. Não há caminho de envio com dinheiro real.
