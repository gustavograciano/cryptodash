import type { OfficeStatus, OfficeView } from '../agentOffice/AgentOfficeScene';
import { signedBrl, type B3Agent } from './model';

// Textos e cores do andar B3 dentro do mesmo escritório 3D do andar cripto.
export const B3_COLORS: Record<string, string> = { 'orb-win': '#f2b35b', 'orb-wdo': '#5fc48a', 'setup-1': '#8fa3b8', 'setup-2': '#8fa3b8', 'setup-3': '#8fa3b8' };
export const b3Color = (id: string) => B3_COLORS[id] ?? '#8fa3b8';

export const B3_STATUS: Record<string, OfficeStatus & { help: string }> = {
  Rodando: { act: 'holding', label: 'Operando', verb: 'Operando no paper', tone: 'positive', color: '#4fd1a5', help: 'Opera 1 contrato virtual por pregão, com custos e zeragem obrigatória às 17:50.' },
  AguardandoDados: { act: 'watching', label: 'Sem dados', verb: 'Esperando o MT5', tone: 'waiting', color: '#e9b65b', help: 'Ainda não há barras de 1 minuto. Rode o coletor no PC com o MetaTrader 5 da corretora aberto.' },
  AguardandoInicio: { act: 'watching', label: 'Aguardando início', verb: 'Esperando o 1º pregão', tone: 'neutral', color: '#9fb2c2', help: 'Há dados, mas o paper ainda não começou.' },
  AguardandoRegra: { act: 'watching', label: 'Vaga aberta', verb: 'Esperando um setup', tone: 'info', color: '#7aa7ff', help: 'Espera um setup do trader escrito como regra fixa, pré-registrado e aprovado no estudo.' },
  Cortar: { act: 'cut', label: 'Para cortar', verb: 'Marcado para corte', tone: 'negative', color: '#f07b86', help: 'Após 90 pregões de paper, resultado e Sharpe negativos. A regra manda desligar.' },
};
export function b3Status(a: B3Agent) {
  if (a.cutStatus === 'Cortar') return B3_STATUS.Cortar;
  return B3_STATUS[a.status] ?? { act: 'watching', label: a.status, verb: a.status, tone: 'neutral', color: '#9fb2c2', help: '' };
}

export function b3Task(a: B3Agent) {
  if (a.role === 'Vaga') return 'Aguardando regra escrita do trader';
  const last = a.recentTrades.at(-1);
  if (a.status === 'AguardandoDados') return 'Esperando barras de 1 min do MT5';
  if (last) return `${last.side > 0 ? 'Comprou' : 'Vendeu'} ${last.code} às ${last.entryTime} · ${last.exitReason.toLowerCase()} às ${last.exitTime}`;
  return 'Faixa 09:00–10:00 · zera às 17:50';
}
export const b3Footer = (a: B3Agent) =>
  a.role === 'Vaga' ? 'WIN ou WDO' : a.paper ? `Paper ${signedBrl(a.paper.netBrl)}` : `${a.symbol} · 1 contrato`;

export const b3View: OfficeView<B3Agent> = {
  status: b3Status,
  color: b3Color,
  screen: a => {
    const st = b3Status(a); const pnl = a.paper?.netBrl;
    return [
      { text: `${a.agent.toUpperCase()} · ${st.label}`, color: st.color, size: 30 },
      { text: a.role === 'Vaga' ? 'Setup do trader' : `Rompimento · ${a.symbol}`, size: 44 },
      { text: pnl != null ? `Paper ${signedBrl(pnl)}` : a.role === 'Vaga' ? 'Aguardando regra fixa' : a.status === 'AguardandoDados' ? 'Sem barras do MT5' : 'Paper ainda não começou',
        color: pnl == null ? '#a9bccb' : pnl >= 0 ? '#70edbc' : '#ff8d8a', size: 28 },
    ];
  },
  task: b3Task,
  footer: b3Footer,
  board: list => {
    const running = list.filter(a => a.status === 'Rodando').length; const slots = list.filter(a => a.role === 'Vaga').length;
    return [
      { text: 'ANDAR B3 · MINI ÍNDICE E MINI DÓLAR', color: '#e8cc87', size: 44 },
      { text: `${running} controle(s) operando · ${slots} vaga(s) para setups`, size: 32 },
      { text: 'Somente paper · zeragem às 17:50 · dinheiro real bloqueado', color: '#a9c0cc', size: 24 },
    ];
  },
  screenKey: a => `${a.status}/${a.cutStatus}/${a.paper?.netBrl}/${a.recentTrades.length}`,
};
