// Modelo de apresentação da mesa de 10 agentes: traduz o relatório da API em linguagem de produto.
// Somente leitura: nada aqui envia ordem ou altera a regra de cada agente.

export type Target = { asset: string | null; weight: number; reason: string };
export type Metrics = {
  from: string; to: string; days: number; finalEquity: number; netPnl: number; returnPct: number; cagrPct: number | null;
  maxDrawdownPct: number; sharpe: number | null; trades: number; winRatePct: number | null; exposurePct: number; costsPaid: number;
};
export type Trade = {
  asset: string; entryDate: string; exitDate: string | null; entryPrice: number; exitPrice: number | null; days: number;
  netReturnPct: number | null; entryReason: string; exitReason: string | null;
};
export type Agent = {
  id: string; agent: string; name: string; family: string; market: string; entry: string; exit: string; signal: Target; signalDate: string;
  paper: Metrics | null; paperCurve: { date: string; equity: number }[]; paperTrades: Trade[]; development: Metrics | null; recent: Metrics | null; cutStatus: string;
};
export type DeskReport = {
  version: string; state: string; error: string | null; paperStart: string; paperDays: number; capitalUsdt: number; costPerSidePct: number;
  dataAsOf: string | null; source: string; realMoneyEnabled: boolean; agents: Agent[]; benchmark: Agent | null; notes: string[];
};

/** O que o robô está fazendo agora, em uma palavra que vira cor, ícone e animação. */
export type Activity = 'holding' | 'carry' | 'watching' | 'cut';
export type Tone = 'positive' | 'negative' | 'neutral' | 'waiting' | 'info';

export const AGENT_COLORS: Record<string, string> = {
  tsmom60: '#5fd3c4', 'golden-cross': '#e0bd6e', donchian: '#6ea8e8', macd: '#b18cf0', rsi2: '#6fd39a',
  bollinger: '#f0a35e', candles: '#ee8fb4', 'vol-target': '#8ad0e0', rotation: '#f2d35b', 'funding-carry': '#9fb7ff',
};
export const agentColor = (id: string) => AGENT_COLORS[id] ?? '#9fb2c2';

export const ACTIVITY: Record<Activity, { label: string; verb: string; tone: Tone; color: string; help: string }> = {
  holding: { label: 'Posicionado', verb: 'Segurando posição', tone: 'positive', color: '#4fd1a5', help: 'A regra mandou comprar. O robô carrega a posição virtual e reavalia no próximo fechamento.' },
  carry: { label: 'Coletando funding', verb: 'Coletando funding', tone: 'info', color: '#7aa7ff', help: 'Comprado no spot e vendido no perpétuo: sem exposição ao preço, recebendo a taxa de funding.' },
  watching: { label: 'Em caixa', verb: 'Vigiando o mercado', tone: 'neutral', color: '#9fb2c2', help: 'A condição de entrada não foi atendida. O dinheiro virtual fica parado até a regra mandar entrar.' },
  cut: { label: 'Marcado para corte', verb: 'Marcado para corte', tone: 'negative', color: '#f07b86', help: 'Depois de 90 dias de paper, terminou com resultado e Sharpe negativos. A regra pré-registrada manda desligar.' },
};

export const CUT_STATUS: Record<string, { label: string; tone: Tone; help: string }> = {
  AguardandoInicio: { label: 'Aguardando início', tone: 'waiting', help: 'O paper ainda não começou. A posição mostrada é a que o robô abriria no primeiro dia.' },
  EmObservacao: { label: 'Em observação', tone: 'waiting', help: 'Menos de 90 dias de paper: ainda cedo para julgar.' },
  Manter: { label: 'Manter', tone: 'positive', help: '90 dias ou mais sem cair na regra de corte.' },
  Cortar: { label: 'Cortar', tone: 'negative', help: 'Resultado líquido e Sharpe negativos após 90 dias.' },
};

export function activityOf(a: Agent): Activity {
  if (a.cutStatus === 'Cortar') return 'cut';
  if (a.signal.asset === 'BTC-CARRY') return 'carry';
  return a.signal.asset ? 'holding' : 'watching';
}

const pt = (v: number, d = 0) => v.toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
export const coin = (asset: string) => asset.replace('USDT', '');

/** Posição em linguagem simples: "100% em BTC", "Caixa", "Carry BTC". */
export function positionLabel(t: Target) {
  if (!t.asset) return 'Caixa (100% USDT)';
  if (t.asset === 'BTC-CARRY') return 'Carry BTC · delta neutro';
  return `${pt(t.weight * 100)}% em ${coin(t.asset)}`;
}

/** Quando o robô volta a decidir. Nova só troca às segundas; os outros decidem todo fechamento diário UTC. */
export function cadenceLabel(a: Agent) {
  return a.id === 'rotation' ? 'Toda segunda-feira, no fechamento UTC' : 'Todo dia, no fechamento UTC';
}

/** Próximo fechamento diário UTC (00:00 UTC). */
export function nextDecision(now: Date) {
  const next = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate() + 1));
  const minutes = Math.max(0, Math.round((next.getTime() - now.getTime()) / 60000));
  return { at: next, label: `${Math.floor(minutes / 60)}h ${String(minutes % 60).padStart(2, '0')}min` };
}

/** Frase curta para o balão sobre o robô. */
export function taskLine(a: Agent) {
  const act = activityOf(a);
  if (act === 'holding') return `${positionLabel(a.signal)} · ${a.signal.reason}`;
  if (act === 'carry') return `Funding a favor · ${a.signal.reason}`;
  if (act === 'cut') return `Regra de corte atingida · ${a.signal.reason}`;
  return a.signal.reason;
}
export function firstSentence(text: string) {
  const cut = text.split(/(?<=\.)\s|:\s/)[0].replace(/\.$/, '');
  return cut.length > 90 ? `${cut.slice(0, 87)}…` : cut;
}

export type DeskSummary = {
  agents: number; positioned: number; inCash: number; toCut: number; paperStarted: boolean;
  paperEquity: number; paperPnl: number; best: Agent | null; worst: Agent | null; recentLeader: Agent | null;
};
export function summarize(r: DeskReport): DeskSummary {
  const acts = r.agents.map(activityOf);
  const withPaper = r.agents.filter(a => a.paper);
  const paperPnl = withPaper.reduce((s, a) => s + a.paper!.netPnl, 0);
  const byPaper = [...withPaper].sort((a, b) => b.paper!.returnPct - a.paper!.returnPct);
  const byRecent = [...r.agents].filter(a => a.recent).sort((a, b) => b.recent!.returnPct - a.recent!.returnPct);
  return {
    agents: r.agents.length,
    positioned: acts.filter(x => x === 'holding' || x === 'carry').length,
    inCash: acts.filter(x => x === 'watching').length,
    toCut: acts.filter(x => x === 'cut').length,
    paperStarted: withPaper.length > 0,
    paperEquity: r.agents.length * r.capitalUsdt + paperPnl,
    paperPnl,
    best: byPaper[0] ?? null, worst: byPaper.at(-1) ?? null, recentLeader: byRecent[0] ?? null,
  };
}

export type Filter = 'all' | Activity;
export const matches = (a: Agent, f: Filter, q: string) =>
  (f === 'all' || activityOf(a) === f) &&
  (!q || `${a.agent} ${a.name} ${a.family}`.toLocaleLowerCase('pt-BR').includes(q.toLocaleLowerCase('pt-BR')));
