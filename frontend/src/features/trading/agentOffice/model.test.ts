import { describe, expect, it } from 'vitest';
import { activityOf, firstSentence, matches, nextDecision, positionLabel, summarize, taskLine, type Agent, type DeskReport } from './model';

const base: Agent = {
  id: 'tsmom60', agent: 'Atlas', name: 'Momentum 60 dias', family: 'Tendência', market: 'BTC', entry: 'Fechamento acima do de 60 dias atrás. Outra frase.', exit: 'Abaixo.',
  signal: { asset: null, weight: 0, reason: 'Queda de 41,7% em 60 dias' }, signalDate: '2026-12-13', paper: null, paperCurve: [], paperTrades: [], development: null, recent: null, cutStatus: 'AguardandoInicio',
};
const metrics = (returnPct: number, netPnl: number) => ({ from: 'a', to: 'b', days: 1, finalEquity: 1000 + netPnl, netPnl, returnPct, cagrPct: null, maxDrawdownPct: 1, sharpe: 1, trades: 1, winRatePct: null, exposurePct: 1, costsPaid: 0 });

describe('modelo do escritório', () => {
  it('classifica a atividade pelo sinal e pela regra de corte', () => {
    expect(activityOf(base)).toBe('watching');
    expect(activityOf({ ...base, signal: { asset: 'BTCUSDT', weight: 1, reason: '' } })).toBe('holding');
    expect(activityOf({ ...base, signal: { asset: 'BTC-CARRY', weight: 1, reason: '' } })).toBe('carry');
    expect(activityOf({ ...base, signal: { asset: 'BTCUSDT', weight: 1, reason: '' }, cutStatus: 'Cortar' })).toBe('cut');
  });
  it('descreve posição e tarefa em linguagem simples', () => {
    expect(positionLabel({ asset: 'ETHUSDT', weight: .5, reason: '' })).toBe('50% em ETH');
    expect(positionLabel(base.signal)).toBe('Caixa (100% USDT)');
    expect(taskLine(base)).toBe('Queda de 41,7% em 60 dias');
    expect(firstSentence('Média 3d ≥ 0,010%: compra spot.')).toBe('Média 3d ≥ 0,010%');
  });
  it('conta o próximo fechamento UTC', () => {
    expect(nextDecision(new Date('2026-12-14T21:30:00Z')).label).toBe('2h 30min');
  });
  it('resume a mesa e filtra', () => {
    const r = { capitalUsdt: 1000, agents: [base, { ...base, id: 'macd', agent: 'Pulse', signal: { asset: 'BTCUSDT', weight: 1, reason: '' }, paper: metrics(2, 20) }, { ...base, id: 'x', agent: 'Iris', paper: metrics(-1, -10) }] } as unknown as DeskReport;
    const s = summarize(r);
    expect(s).toMatchObject({ agents: 3, positioned: 1, inCash: 2, paperStarted: true, paperPnl: 10, paperEquity: 3010 });
    expect(s.best?.agent).toBe('Pulse'); expect(s.worst?.agent).toBe('Iris');
    expect(matches(base, 'watching', 'momentum')).toBe(true);
    expect(matches(base, 'holding', '')).toBe(false);
  });
});
