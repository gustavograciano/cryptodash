import { describe, expect, it } from 'vitest';
import { brl, nextStep, signedBrl, statusOf, summarize, type B3FloorReport } from './model';

const contract = (symbol: string, available: boolean) => ({
  symbol, name: symbol, currentCode: `${symbol}Z26`, expiry: '2026-12-16', rollBy: '2026-12-14', expiryRule: '', pointValueBrl: 0.2, tickPoints: 5,
  tickValueBrl: 1, feePerSideBrl: 0.25, roundTripBrl: 2.5, roundTripPoints: 12.5, data: { available, bars: available ? 10 : 0, from: null, to: null, source: '' },
});
const metrics = (netBrl: number) => ({ from: 'a', to: 'b', sessions: 1, trades: 1, netBrl, grossBrl: netBrl, costsBrl: 0, winRatePct: null, maxDrawdownBrl: 0, sharpe: null, taxBrl: 0, afterTaxBrl: netBrl });
const agent = (id: string, role: string, status: string, paper: number | null) => ({
  id, agent: id, name: id, symbol: 'WIN', role, status, entry: '', exit: '', development: null, paper: paper == null ? null : metrics(paper), recentTrades: [], paperCurve: [], cutStatus: '',
});
const report = (data: boolean[], agents = [agent('orb-win', 'Controle', 'Rodando', 10), agent('orb-wdo', 'Controle', 'Rodando', -4), agent('setup-1', 'Vaga', 'AguardandoRegra', null)]): B3FloorReport => ({
  version: 'v', state: 'Rodando', message: null, paperStart: '2026-12-15', holdoutFrom: '2025-01-01', holdoutTo: '2026-12-14', capitalBrl: 10000,
  slippageTicks: 1, usdBrl: 5.8, realMoneyEnabled: false, contracts: [contract('WIN', data[0]), contract('WDO', data[1])], agents, notes: [],
});

describe('modelo do andar B3', () => {
  it('resume dados, controles e vagas', () => {
    const s = summarize(report([true, false]));
    expect(s).toMatchObject({ dataReady: 1, contracts: 2, controls: 2, running: 2, openSlots: 1, paperNetBrl: 6 });
  });
  it('sugere o próximo passo na ordem do plano', () => {
    const missing = report([true, false]);
    expect(nextStep(missing, summarize(missing))).toMatch(/coletor/);
    const ready = report([true, true]);
    expect(nextStep(ready, summarize(ready))).toMatch(/setups/);
    const full = report([true, true], [agent('orb-win', 'Controle', 'Rodando', 1)]);
    expect(nextStep(full, summarize(full))).toMatch(/90 pregões/);
  });
  it('formata reais e status desconhecido sem quebrar', () => {
    expect(brl(2.5)).toContain('2,50');
    expect(signedBrl(3)).toMatch(/^\+/);
    expect(statusOf('X').label).toBe('X');
  });
});
