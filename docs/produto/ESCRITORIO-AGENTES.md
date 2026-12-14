# Escritório dos agentes (`/trading/office`)

Visão principal da mesa de 10 agentes paper, pensada para virar produto (SaaS). Somente leitura: consome `GET /api/v1/trading/agents` e não envia ordem.

## O que a tela responde em 5 segundos
1. **O que cada robô está fazendo agora?** Um robô por agente, com losango e anel coloridos pela atividade: verde *posicionado*, cinza *em caixa*, azul *coletando funding*, vermelho *marcado para corte*. O balão sobre o robô mostra a posição, o último motivo da decisão e o P&L do paper.
2. **Como está a mesa?** Faixa de indicadores: agentes, quantos estão posicionados, patrimônio paper somado, melhor agente e contagem para a próxima decisão (fechamento diário UTC, mostrado no horário local).
3. **Por que ele fez isso?** Clique no robô (ou ← →): o inspetor traz *Agora* (posição, último motivo, P&L, próxima reavaliação, status de corte, o que faria entrar/sair), *Regra*, *Resultados* (paper × histórico × segurar BTC) e *Operações*.

## Decisões de UX
- **Linguagem de produto, não de código:** "Vigiando o mercado", "Segurando posição", "Caixa (100% USDT)".
- **Duas visões com o mesmo dado:** Escritório 3D (descoberta, demonstração) e Cartões (uso diário, celular, navegador sem WebGL). A escolha fica salva; sem WebGL cai nos cartões sozinho.
- **Filtros por atividade e busca**; quem fica fora do filtro aparece apagado no 3D em vez de sumir, para manter o mapa mental da sala.
- **Onboarding em 6 passos** na primeira visita (`localStorage cd.office.tour.v1`), reabre pelo botão "?".
- **Estado vazio honesto:** antes do início do paper a tela diz "Paper ainda não começou" e mostra o histórico como descritivo.
- **Acessibilidade:** navegação por teclado (← → Esc), `prefers-reduced-motion`, rótulos ARIA nos balões e lista de agentes no dock.
- **Paper visível em todo lugar:** selo "Modo paper · dinheiro real bloqueado" fixo na barra superior.

## Próximos passos para SaaS (não implementados)
- Multi-tenant: escritório por workspace, convite de membros, papéis (dono, leitor).
- Agentes configuráveis pelo usuário a partir de um catálogo de estratégias, com pré-registro da regra de corte.
- Alertas (e-mail/Telegram) quando um robô muda de atividade.
- Linha do tempo do dia ("replay" das decisões) e comparação lado a lado de dois agentes.
- Planos: limite de agentes e de histórico por plano; demonstração pública com dados atrasados.

O prédio de 16 andares anterior continua em `/trading/office/predio` como histórico.
