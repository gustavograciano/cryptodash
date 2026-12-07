# Mesas e robôs por carteira — incremento 6

O escritório gera um robô de estratégia para cada carteira Replay ou Paper do proprietário autenticado. Carteiras com a mesma estratégia e parâmetros distintos recebem robôs separados. A identidade é `wallet-` seguida do UUID completo, preservada após reinício; o nome curto serve apenas para navegação. Não são criados saldos, carteiras ou resultados para preencher salas.

## Uso

Entre no andar 12 (tendência) ou 11 (reversão). Além do consultor compartilhado, aparecem as mesas das carteiras. Cada página exibe até seis mesas em duas fileiras, com Anterior/Próxima quando necessário. O seletor e a lista permitem abrir qualquer carteira e levam automaticamente à página do robô. A visão do prédio mostra a página atual de cada andar.

Clique no robô ou em sua mesa. A carteira acompanhada passa a ser exatamente a carteira desse robô. A troca pelo seletor também acompanha a mesa quando uma carteira está em foco. As consultas usam chaves de cache com sessão e carteira, e nenhum resultado de outra carteira é apresentado durante o carregamento.

- **Atividade:** ambiente, regra, último sinal/decisão, disponibilidade do feed, recusa de risco ou pausa da conta.
- **Resultado:** capital, patrimônio, resultado realizado/não realizado, comissões, caixa e BTC livres/reservados. O total líquido vem do motor; taxas já estão incluídas e não são descontadas novamente na tela.
- **Limites:** períodos, banda quando aplicável, stop/alvo simulados, risco por operação, drawdown, exposição, taxas, filtros e hash dos parâmetros persistidos. Também apresenta os limites efetivos compartilhados da conta.
- **Conversas:** reuniões dos analistas sobre a carteira selecionada, com fonte/custo/histórico preservados.

Para uma nova configuração, use **Adicionar carteira de replay** e crie o experimento no laboratório. Ao voltar ao escritório, sua mesa aparece pela consulta periódica. Os parâmetros continuam fixados na criação. O paper mantém a criação conjunta das duas estratégias e o worker existente. Este incremento não acrescenta estratégias econômicas nem altera o motor.

## Controle próprio e agregado

Cada carteira conserva seus parâmetros, caixa, posição, custos e resultado. A pausa existente pertence à **conta**: pausar uma carteira pelo controle da conta afeta suas irmãs. Os limites agregados de exposição, perda/risco diário e ordens usam a configuração mais restritiva dessa conta, conforme o motor já implementado. A aba Limites distingue a configuração da carteira desses limites compartilhados. Carteiras de outra conta não herdam sua pausa.

O estado de paper considera também evento atrasado, sessão desabilitada e calibração do relógio. Replay sem decisão aparece como aguardando dados. A visão é uma leitura do estado registrado; uma decisão histórica não representa uma autorização nova de ordem.

## Agentes e custos

No incremento 6, os quatorze robôs de função eram mantidos (o [incremento 7](OFFICE-SPECIALISTS.md) amplia para dezoito funções, com oito especialistas de IA): quatro consultores Anthropic e dez representações de serviços. Os robôs adicionais de carteira têm `kind=Strategy` e representam o motor determinístico de cada instância. O resultado financeiro fica exclusivamente na mesa da carteira; Nova e Lyra mostram consumo de consultoria, sem escolher arbitrariamente uma carteira para atribuir lucro.

Criar/exibir uma mesa, mudar de página ou reproduzir movimento não gera chamadas de IA. As reuniões continuam no protocolo existente e dentro do teto global de US$ 5/dia UTC. Analistas recebem identidade e parâmetros da carteira no snapshot. A geração automática continua ligada à primeira carteira Paper elegível, conforme a configuração existente; não é multiplicada pelo número de avatares.

**Dinheiro real permanece desabilitado.** Nenhuma nova integração com corretora, promoção automática de estratégia ou autoridade de ordem da IA foi adicionada. Os resultados reprovados da pesquisa permanecem inalterados. Spot Testnet conserva sessão própria e credenciais pendentes; suas posições não são apresentadas como carteiras Replay/Paper.

## Implementação e limites

`GET /api/v1/trading/office/agents` acrescenta `desk` aos robôs de carteira, com UUID/conta, parâmetros e versão, métricas, estado e limites. Robôs de função retornam `desk=null`. O read model consulta apenas as contas do usuário e a última decisão de cada carteira, em uma consulta compacta por listagem. Não carrega o histórico/candles separadamente para cada robô. Consultas de uma carteira alheia continuam retornando 404.

O limite de vinte contas e as restrições existentes de criação permanecem. A cena renderiza até seis robôs por andar/página, mantendo acesso às demais páginas. Mudança de população/página recompõe a cena e libera os recursos GPU anteriores; atualização de preço/resultado não recria a topologia. A aproximação destaca somente o rótulo do robô selecionado.

Não há migration: a identidade e configuração usam as carteiras já persistidas. Não é necessário reiniciar o livro, resetar orçamento ou substituir parâmetros. Faça backup operacional antes de atualizar a demonstração compilada.

## Verificação

```powershell
dotnet test CryptoDash.sln
python scripts/verify-wallet-desks.py
cd frontend
npm test
npm run build
```

O aceite HTTP usa banco e processo isolados, com IA paga e fornecedores desativados: nove carteiras, oito da mesma regra, comparação de parâmetros/versões/valores com o livro, pausa entre irmãs, outra conta independente, isolamento de usuário e reinício. Veja [wallet-desks-verification.json](wallet-desks-verification.json). O CI repete esse aceite.

Testes de layout percorrem todas as páginas sem perda/duplicação de identidades ou sobreposição de posições. A inspeção no navegador incluiu primeira/segunda página, troca de carteira, limites e resultados, criação de mais uma carteira via laboratório e surgimento de seu robô, inclusive resultado negativo. Também foi conferida a leitura em 390 px e a ausência de erros de console. Os dados de QA ficam em host/banco temporários e não são acrescentados à demonstração do usuário.
