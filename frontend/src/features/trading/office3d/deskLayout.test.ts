import { describe, expect, it } from 'vitest';
import { agentPage, floorPages, visibleCrew } from './deskLayout';
import type { CrewRobot, WalletDesk } from './crewTypes';

const robot = (id: string, floor = 12, wallet = true): CrewRobot => ({ id, floor, name: id, role: 'fixture', color: '#abcdef',
  kind: wallet ? 'Strategy' : 'System', state: 'WaitingData', task: '', metricLabel: '', metricValue: '', metricSource: '',
  walletId: wallet ? id : null, calls: 0, costUsd: 0, desk: wallet ? { walletId: id } as WalletDesk : null });
describe('wallet desk navigation', () => {
  it('reaches every wallet without duplicates, overlapping slots or a hidden seventh desk', () => {
    const robots = [robot('nova', 12, false), ...Array.from({ length: 14 }, (_, i) => robot(`wallet-${String(i).padStart(2, '0')}`)), robot('lyra', 11, false)];
    expect(floorPages(robots, 12)).toBe(3);
    const visited: string[] = [];
    for (let page = 0; page < 3; page++) {
      const shown = visibleCrew(robots, { 12: page }).filter(a => a.floor === 12);
      expect(shown.length).toBeLessThanOrEqual(6); expect(new Set(shown.map(a => a.seat)).size).toBe(shown.length);
      for (const a of shown) expect(agentPage(robots, a)).toBe(page);
      visited.push(...shown.map(a => a.id));
    }
    expect(new Set(visited).size).toBe(15); expect(visited).toContain('wallet-13');
    expect(visibleCrew(robots, { 12: 2 }).find(a => a.id === 'lyra')?.seat).toBeUndefined();
  });
  it('keeps identity and navigation independent of input order, environment or the same strategy', () => {
    const robots = Array.from({ length: 8 }, (_, i) => robot(`wallet-${i}`));
    expect(visibleCrew(robots, { 12: 1 })).toEqual(visibleCrew([...robots].reverse(), { 12: 1 }));
    expect(agentPage(robots, robots[7])).toBe(1);
    expect(visibleCrew(robots, { 12: 99 }).map(a => a.id)).toEqual(['wallet-6', 'wallet-7']);
    expect(visibleCrew([], {})).toEqual([]); expect(floorPages([], 12)).toBe(1);
  });
});
