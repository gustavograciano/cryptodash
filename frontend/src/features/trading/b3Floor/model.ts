// Modelo de apresentação do andar B3 (WIN/WDO). Somente leitura: nada aqui envia ordem.

export type B3Trade = { date: string; code: string; side: number; entryTime: string; entry: number; exitTime: string; exit: number; points: number; netBrl: number; exitReason: string };
export type B3Metrics = {
  from: string; to: string; sessions: number; trades: number; netBrl: number; grossBrl: number; costsBrl: number; winRatePct: number | null;
  maxDrawdownBrl: number; sharpe: number | null; taxBrl: number; afterTaxBrl: number;
};
export type B3Agent = {
  id: string; agent: string; name: string; symbol: string; role: 'Controle' | 'Vaga' | string; status: string; entry: string; exit: string;
  development: B3Metrics | null; paper: B3Metrics | null; recentTrades: B3Trade[]; paperCurve: { date: string; equityBrl: number }[]; cutStatus: string;
};
export type B3Data = { available: boolean; bars: number; from: string | null; to: string | null; source: string };
export type B3Contract = {
  symbol: string; name: string; currentCode: string; expiry: string; rollBy: string; expiryRule: string; pointValueBrl: number; tickPoints: number;
  tickValueBrl: number; feePerSideBrl: number; roundTripBrl: number; roundTripPoints: number; data: B3Data;
};
export type B3FloorReport = {
  version: string; state: string; message: string | null; paperStart: string; holdoutFrom: string; holdoutTo: string; capitalBrl: number;
  slippageTicks: number; usdBrl: number; realMoneyEnabled: boolean; contracts: B3Contract[]; agents: B3Agent[]; notes: string[];
};

export type Tone = 'positive' | 'negative' | 'neutral' | 'waiting' | 'info';
export const STATUS: Record<string, { label: string; tone: Tone; help: string }> = {
  AguardandoDados: { label: 'Aguardando dados', tone: 'waiting', help: 'Ainda não há barras do MetaTrader 5. Rode o coletor no PC com o MT5 da corretora aberto.' },
  AguardandoInicio: { label: 'Aguardando início', tone: 'waiting', help: 'Há dados, mas o paper ainda não começou.' },
  Rodando: { label: 'Rodando em paper', tone: 'positive', help: 'Opera 1 contrato virtual por pregão, com custos e zeragem obrigatória.' },
  AguardandoRegra: { label: 'Vaga aberta', tone: 'info', help: 'Espera um setup do trader escrito como regra fixa e aprovado no estudo.' },
  Desativado: { label: 'Desativado', tone: 'neutral', help: 'Andar desligado na configuração da API.' },
};
export const CUT: Record<string, { label: string; tone: Tone }> = {
  AguardandoInicio: { label: 'Aguardando início', tone: 'waiting' }, EmObservacao: { label: 'Em observação', tone: 'waiting' },
  Manter: { label: 'Manter', tone: 'positive' }, Cortar: { label: 'Cortar', tone: 'negative' }, AguardandoRegra: { label: '—', tone: 'neutral' },
};
export const statusOf = (s: string) => STATUS[s] ?? { label: s, tone: 'neutral' as Tone, help: '' };

export const brl = (v: number | null | undefined, d = 2) =>
  v == null ? '—' : v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL', minimumFractionDigits: d, maximumFractionDigits: d });
export const signedBrl = (v: number | null | undefined, d = 2) => v == null ? '—' : `${v > 0 ? '+' : ''}${brl(v, d)}`;
export const sideLabel = (side: number) => side > 0 ? 'Compra' : 'Venda';

export type FloorSummary = { dataReady: number; contracts: number; controls: number; running: number; openSlots: number; paperNetBrl: number | null };
export function summarize(r: B3FloorReport): FloorSummary {
  const controls = r.agents.filter(a => a.role === 'Controle');
  const withPaper = controls.filter(a => a.paper);
  return {
    dataReady: r.contracts.filter(c => c.data.available).length, contracts: r.contracts.length,
    controls: controls.length, running: controls.filter(a => a.status === 'Rodando').length,
    openSlots: r.agents.filter(a => a.status === 'AguardandoRegra').length,
    paperNetBrl: withPaper.length ? withPaper.reduce((s, a) => s + a.paper!.netBrl, 0) : null,
  };
}

/** Próximo passo em uma frase, na ordem do plano do andar. */
export function nextStep(r: B3FloorReport, s: FloorSummary) {
  if (r.state === 'Desativado') return 'Ative B3Floor:Enabled na configuração da API.';
  if (s.dataReady < s.contracts) return 'Instalar o MT5 da corretora e rodar o coletor para trazer WIN e WDO em 1 minuto.';
  if (s.openSlots > 0) return 'Escrever os setups do trader como regra fixa e pré-registrar antes de olhar o período lacrado.';
  return 'Acompanhar o paper até 90 pregões e aplicar a regra de corte.';
}
