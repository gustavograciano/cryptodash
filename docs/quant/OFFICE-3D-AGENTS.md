# Escritório 3D e agentes Anthropic — incremento 5

Em `/trading/office`, o prédio passa a ser uma cena Three.js navegável: visão dos dezesseis andares, entrada no andar e aproximação da mesa. Mini robôs têm materiais físicos, visor, movimentos de caminhada/digitação, elevador, sala de alinhamento e monitores vinculados às métricas do motor. A direção visual segue a referência de vidro, madeira, metal e luz quente; os modelos são procedurais, sem equivaler a uma renderização arquitetônica fotográfica.

Clique no andar, depois no robô ou na mesa. Também existem seletores e botões acessíveis por teclado. Arraste para girar, use a roda ou os controles para aproximar. No celular, abra **Equipe e atividades**. As abas **Atividade**, **Conversas** e **Resultado** apresentam tarefas, destinatários, origem das falas, consumo e evidência financeira. A reprodução de movimentação usa uma conversa registrada e não gera novas chamadas.

> O [incremento 7](OFFICE-SPECIALISTS.md) amplia para oito especialistas de IA, fontes públicas com validade e consultas limitadas antes do parecer. As quantidades e o fluxo de cinco gerações abaixo descrevem o incremento 5.

> O [incremento 6](WALLET-DESKS.md) acrescenta robôs de carteira, páginas de mesas e limites/resultados individuais. Os quatro consultores de IA permanecem compartilhados.

## Quem faz o quê

Há quatorze robôs de função, além de [um robô e uma mesa por carteira](WALLET-DESKS.md): quatro agentes Anthropic (Orion, analista; Nova, tendência; Lyra, reversão; Aegis, risco) e dez representações de serviços determinísticos. A distinção aparece em cada mesa. Atlas, Sigma, Íris, Vault, Echo, Vera, Bolt, Pulse, Vega e Athena exibem fatos dos serviços, sem fingir outra inteligência generativa.

Uma reunião contém cinco gerações reais: Orion → equipe, Nova → Orion, Lyra → Orion, Aegis → Orion, Orion → Bolt. Cada geração recebe um snapshot imutável e as falas anteriores aceitas. Os agentes independem dos sinais um do outro; um consenso fictício não é requisito do motor. Robôs se deslocam entre a sala de alinhamento e suas mesas conforme o ciclo registrado. Não há chat social livre ou chamadas contínuas a cada quadro da animação.

**Os pareceres são consultivos.** Não existe dependência do serviço de agentes para enviar ordens ou modificar pausa, regras e saldos. A única ferramenta oferecida ao modelo registra uma fala. As métricas de P&L pertencem às carteiras vinculadas, incluindo todo o motor; não são lucro atribuível ao modelo. As duas estratégias continuam reprovadas na pesquisa. Dinheiro real permanece desabilitado e nenhuma corretora adicional foi conectada.

## Configuração privada

Padrão: agentes desativados, orçamento zero, reuniões automáticas desativadas. Configure exclusivamente no ambiente do backend, fora do Git e do frontend:

```dotenv
OfficeAgents__Enabled=true
OfficeAgents__AutoMeetings=false
OfficeAgents__OwnerUserId=1
OfficeAgents__DailyBudgetUsd=5
OfficeAgents__Model=claude-haiku-4-5-20251001
OfficeAgents__ApiKey=<configurar-em-arquivo-privado>
```

Não cole chaves no chat. Arquivos de configuração local devem ficar no diretório privado de backup do proprietário. A demonstração local lê a chave desse diretório e a injeta somente no processo da API. A configuração do digest de notícias é separada e fica vazia na demonstração.

**Convocar analista** cria a reunião. `AutoMeetings=true` permite ao worker solicitar uma reunião para cada nova decisão fechada da primeira carteira Paper do proprietário. O fingerprint persistido inclui usuário, carteira, correlação da decisão, versão da pesquisa, modelo e protocolo dos agentes: o mesmo contexto reutiliza a reunião, inclusive após reinício. Não é geração a cada preço recebido. O host precisa permanecer ligado; não foi realizado soak de 24 horas.

## Orçamento durável

Teto validado entre zero e US$ 10 por dia UTC, compartilhado entre instâncias que usam o mesmo banco. O relógio é UTC de sistema, separado da calibração Binance do paper. Tabelas novas `office_agent_runs`, `office_agent_calls`, `office_agent_budgets` persistem reuniões, chamadas e reservas.

Modelo fixado em Claude Haiku 4.5, contexto de entrada de 200.000 tokens e saída limitada a 1.024 tokens. Preços padrão verificados em 07/12/2026: US$ 1/milhão de entrada e US$ 5/milhão de saída ([preços oficiais](https://platform.claude.com/docs/en/about-claude/pricing), [modelos](https://platform.claude.com/docs/en/models/overview)). Por chamada, reserva-se **US$ 0,40512**, cobrindo conservadoramente duas vezes todo o contexto de entrada mais a saída máxima. Não se estima custo apenas pelo tamanho do prompt.

Após resposta com uso confirmado, o custo real usa os tokens retornados e libera a reserva uma única vez, em transação atômica. O cliente não solicita caching, pesquisa web, ferramentas de servidor ou modelo alternativo. Uso inesperado interrompe novas chamadas para revisão. Na última janela de um minuto do dia UTC não se inicia chamada paga.

Um POST com resultado desconhecido não é reenviado, nem após reinício. Sua reserva permanece retida no dia de origem; uma reunião abandonada é interrompida após expirar o lease. Não há devolução automática de custo incerto. Sem saldo para a reserva máxima, a próxima chamada não começa. Há também limite de quarenta e oito reuniões por dia.

Este teto controla o serviço de agentes desta instalação/banco, com as tarifas fixadas. Não é um limite global de faturamento da conta Anthropic: outras aplicações, digest e instalações com bancos separados não estão incluídos. Não apague o banco para reiniciar um orçamento consumido.

## Qualidade das falas

O teste inicial real detectou comparações numéricas inventadas e alegações incorretas de suspensão do paper. O histórico foi preservado. O protocolo `office-agents-v5` exige recomendações futuras, sem reapresentar números ou estados; fatos ficam nas mensagens do sistema. Um código de evidência é validado contra o snapshot. Texto recusado permanece como `AnthropicRejected`, fora dos prompts seguintes, sem repetir a chamada. A reunião termina com **Exige revisão** quando contém recusas; falas históricas não validadas ficam recolhidas na interface.

O filtro não prova a veracidade de toda linguagem natural. Por isso os agentes continuam sem autoridade de execução. Uma reunião concluída é aceite técnico de transporte, esquema, orçamento e persistência; não é validação de rentabilidade ou segurança financeira do parecer.

## Persistência e testes

Migration aditiva `20261207152531_AddOfficeAgents`, sem alterar dados econômicos. Em demos SQLite já existentes, a atualização cria somente as três tabelas novas em transação; um esquema parcialmente aplicado falha para revisão. Backup é obrigatório antes da atualização operacional.

```powershell
dotnet test CryptoDash.sln
python scripts/verify-research-office.py
cd frontend
npm test
npm run build
```

Os testes cobrem concorrência entre contextos de banco, teto, liquidação única, resposta desconhecida, lease/reinício, deduplicação, isolamento de usuário, preservação das carteiras, falas recusadas e ausência de novas ordens. O CI fornece PostgreSQL isolado para testar migração do esquema anterior preservando replay e orçamento concorrente; localmente esse teste é ignorado quando não há serviço configurado. Os aceites controlados e o CI desativam agentes pagos.

A verificação **paga e opcional**, somente em uma demo loopback com backend configurado e autorização de custo, é:

```powershell
python scripts/probe-office-agents.py --allow-paid
```

Veja [evidência de API real](office-agents-live-verification.json). O probe verifica cinco gerações, deduplicação, códigos de evidência e razão Replay inalterado. A prova de reinício é registrada após parar/iniciar a API compilada. O arquivo público contém apenas totais, hashes e resultados de testes; não inclui chave ou conteúdo de conversas.

## Renderização

WebGL 2 é necessário para a cena; sem aceleração gráfica, seletores e dados continuam acessíveis. Limites: até trinta quadros por segundo, pixel ratio máximo de 1,35, instancing de geometrias estáticas, pausa em aba oculta, suporte a movimento reduzido e descarte dos recursos GPU. A cena e o módulo Three.js são carregados apenas na rota do escritório. A memória gráfica varia conforme o dispositivo.

O entorno é um distrito 3D procedural, com edifícios de alturas variadas, fachadas com janelas iluminadas, coberturas, calçadas e avenidas no mesmo chão e perspectiva do escritório. Não usa fotografias de rua, pessoas, panorama JPEG ou HDR externo. Texturas de janelas são geradas localmente uma vez; geometrias estáticas compartilham materiais e são agrupadas quando possível. A cidade acompanha órbita e aproximação e é ocultada ao entrar nos andares. A remoção dos antigos arquivos fotográficos reduz o download inicial em aproximadamente 6,4 MB.
