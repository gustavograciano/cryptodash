import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '@/lib/apiClient';
import { WorkspaceHeader } from './WorkspaceHeader';
import AiPaperExplanation from './AiPaperExplanation';
import type { Detail } from './types';
import './workspace.css';
import './ai-paper.css';

const legacyBase = import.meta.env.VITE_PARALLEL_API_URL ?? 'http://127.0.0.1:5081/api/v1';
const v2Base = import.meta.env.VITE_SIGNAL_API_URL ?? 'http://127.0.0.1:5082/api/v1';
const money = (value: number) => (Math.abs(value) < .005 ? 0 : value).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
const time = (at: number) => new Date(at).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo' });
interface Attribution { tradingResultBrl: number; realizedBrl: number; unrealizedBrl: number; aiCostBrl: number; uncertainAiCostBrl: number; conservativeNetBrl: number; initialBtcChangeBrl: number; incrementalNetBrl: number }
interface FinancialGate { action: string; allowed: boolean; code: string; reason: string; exposureRoom: number; freeCash: number; minimumNotional: number; observedAt: number }
interface Sleeve { financialPreviews?: FinancialGate[]; agentId: string; name: string; strategy: string; evaluation: { state: string; reason: string } | null; report: {
  scenario: { walletId: string; lastMarkAt: number; lastEquityBrl: number; lastPriceBrl: number }; wallet: Detail;
  attribution: Attribution; markState: string; ended: boolean; freeze: { state: string; record: { rulesHash: string } } | null;
  decisions: { id: string; createdAt: number; requestedAction: string; state: string; reason: string; evidenceJson: string }[];
} }
interface Report { experiment: { startedAt: number; endsAt: number; parentWalletId: string; parentRulesHash: string }; sleeves: Sleeve[];
  total: { initialBrl: number; equityBrl: number; tradingResultBrl: number; realizedBrl: number; unrealizedBrl: number; aiCostBrl: number; uncertainAiCostBrl: number; netBrl: number; holdBenchmarkBrl: number; differenceFromHoldBrl: number; fills: number };
  dailyBudgetUsd: number; spentUsd: number; reservedUsd: number; realMoneyEnabled: boolean;
}
function SleeveCard({ sleeve, base, queryKey }: { sleeve: Sleeve; base: string; queryKey: string[] }) {
  const client = useQueryClient(); const r = sleeve.report; const a = r.attribution; const w = r.wallet;
  const pause = useMutation({ mutationFn: () => apiClient.post(`${base}/trading/wallets/${r.scenario.walletId}/pause`, { paused: !w.summary.paused }),
    onSuccess: () => client.invalidateQueries({ queryKey }) });
  const fills = w.decisions.flatMap(d => d.orders.flatMap(o => o.fills.map(f => ({ ...f, side: o.side })))).sort((x, y) => y.time - x.time);
  return <section className="ai-paper-card parallel-sleeve" aria-label={`Subcarteira ${sleeve.name}`}>
    <span className="ai-paper-eyebrow">SUBCARTEIRA · R$ 750</span><h2>{sleeve.name}</h2><p>{sleeve.strategy}</p>
    <p>{r.ended ? 'Período encerrado' : w.summary.paused ? 'Pausada' : 'Em acompanhamento'} · {w.summary.feedState} · {r.markState === 'Stale' ? 'Cotação atrasada' : time(r.scenario.lastMarkAt)}</p>
    <strong className={a.conservativeNetBrl < 0 ? 'negative' : 'positive'}>{money(a.conservativeNetBrl)} líquido com IA e provisão</strong>
    <dl><dt>Patrimônio virtual antes da IA</dt><dd>{money(r.scenario.lastEquityBrl)}</dd><dt>Realizado</dt><dd>{money(a.realizedBrl)}</dd><dt>Posição em aberto</dt><dd>{money(a.unrealizedBrl)}</dd>
      <dt>Trading antes da IA</dt><dd>{money(a.tradingResultBrl)}</dd><dt>IA conhecida / provisão</dt><dd>{money(a.aiCostBrl)} / {money(a.uncertainAiCostBrl)}</dd>
      <dt>Se mantivesse os R$ 250 em BTC</dt><dd>{money(a.initialBtcChangeBrl)}</dd><dt>Diferença contra BTC + caixa após IA</dt><dd>{money(a.incrementalNetBrl)}</dd>
      <dt>Caixa livre / reservado</dt><dd>{money(w.freeCash)} / {money(w.lockedCash)}</dd><dt>BTC livre / reservado</dt><dd>{w.freeQuantity.toFixed(8)} / {w.lockedQuantity.toFixed(8)}</dd>
      <dt>Taxas de execução simuladas</dt><dd>{money(w.summary.fees)}</dd><dt>Conciliação</dt><dd>{w.reconciled ? 'Conferida' : 'Divergente: entradas bloqueadas'}</dd></dl>
    <p><strong>Avaliação:</strong> {sleeve.evaluation?.reason ?? 'Aguardando a janela de indicadores.'}</p>
    <p>Regras: {r.freeze?.state === 'Frozen' ? 'congeladas' : 'divergência: novas decisões bloqueadas'}. <code>{r.freeze?.record.rulesHash}</code></p>
    <button onClick={() => pause.mutate()} disabled={pause.isPending || r.ended}>{w.summary.paused ? `Retomar ${sleeve.name}` : `Pausar ${sleeve.name}`}</button>
    {pause.isError && <p role="alert">Não foi possível alterar a pausa; confira o feed e recarregue.</p>}
    <h3>Execuções de {sleeve.name} · {fills.length}</h3>{fills.length === 0 ? <p>Nenhuma compra ou venda simulada desde a ativação.</p> : <div className="ai-paper-table"><table><thead><tr><th>Horário</th><th>Lado</th><th>BTC</th><th>Realizado</th></tr></thead><tbody>{fills.slice(0,12).map(f => <tr key={f.id}><td>{time(f.time)}</td><td>{f.side === 'BUY' ? 'Compra' : 'Venda'}</td><td>{f.quantity.toFixed(8)}</td><td>{money(f.realizedPnl)}</td></tr>)}</tbody></table></div>}
    {sleeve.financialPreviews && <div><h3>Prévia financeira · não é autorização de ordem</h3>{sleeve.financialPreviews.map(g => <p key={g.action}><strong>{g.action === 'BUY' ? 'Comprar' : 'Vender'}: {g.allowed ? 'Cabe nos limites atuais' : 'Vetado pelo motor'}</strong> · {g.code}<br />{g.reason}<br />Caixa: {money(g.freeCash)} · margem de exposição: {money(g.exposureRoom)} · mínimo: {money(g.minimumNotional)}. Nova verificação na aplicação.</p>)}</div>}
    <h3>Últimas decisões</h3>{r.decisions.length === 0 ? <p>Aguardando gatilho próprio e a primeira análise. A memória começa com observações deste experimento; a primeira avaliação pode aguardar por falta de memória anterior.</p> : r.decisions.slice(0,8).map(d => <article className="ai-paper-event" key={d.id}><strong>{d.requestedAction === 'BUY' ? 'Comprar' : d.requestedAction === 'SELL' ? 'Vender' : 'Aguardar'} · {d.state}</strong><small>{time(d.createdAt)}</small><DecisionTrace evidence={d.evidenceJson} /><p>{d.reason}</p><AiPaperExplanation walletId={r.scenario.walletId} runId={d.id} apiBase={base} /></article>)}
  </section>;
}
function DecisionTrace({ evidence }: { evidence: string }) {
  let trace: { Protocol: string; TechnicalSignal: string; StrategyAction: string; ApplicationAction: string; FinancialGate: { Code: string; Reason: string }; OrderCreated: boolean } | undefined;
  try { trace = JSON.parse(evidence).Trace; } catch { return null; }
  if (trace?.Protocol !== 'signal-financial-v2' || !trace.FinancialGate) return null;
  return <dl><dt>Sinal técnico fechado</dt><dd>{trace.TechnicalSignal}</dd><dt>Ação após notícias, memória e Aegis</dt><dd>{trace.StrategyAction} · calculada pelo backend</dd><dt>Controle financeiro</dt><dd>{trace.FinancialGate.Code}: {trace.FinancialGate.Reason}</dd><dt>Resultado da aplicação</dt><dd>{trace.ApplicationAction} · {trace.OrderCreated ? 'Intenção criada; execução depende do próximo evento válido.' : 'Nenhuma ordem criada.'}</dd></dl>;
}
export default function ParallelPaperPage({ version = 'v1' }: { version?: 'v1' | 'v2' }) {
  const client = useQueryClient(); const base = version === 'v2' ? v2Base : legacyBase; const queryKey = ['parallel-paper', version];
  const query = useQuery({ queryKey, queryFn: async () => (await apiClient.get<Report | null>(`${base}/trading/parallel-paper`)).data, refetchInterval: 10000 });
  const start = useMutation({ mutationFn: async () => (await apiClient.post<Report>(`${base}/trading/parallel-paper`, {})).data,
    onSuccess: data => client.setQueryData(queryKey, data) });
  const r = query.data;
  return <div className="trading-workspace">{version === 'v2' ? <header className="workspace-header"><a className="workspace-brand" href="/trading/signal-financial">CriptoDash <span>Paper v2</span></a><nav aria-label="Experimentos independentes"><a href="/trading/signal-financial">Sinal × veto</a><a href="http://127.0.0.1:8088/trading/parallel">Nova × Lyra v1</a><a href="http://127.0.0.1:8088/trading/ai-paper">Original congelado</a></nav><span className="workspace-lock"><i />Dinheiro real bloqueado</span></header> : <WorkspaceHeader />}<main className="ai-paper-page">
    <div className="ai-paper-heading"><div><span className="ai-paper-eyebrow">NOVO EXPERIMENTO · BTC/BRL · PAPER</span><h1>{version === 'v2' ? 'Sinal e veto. Decisões separadas.' : 'Nova e Lyra. Capital separado.'}</h1><p>Duas estratégias com R$ 750 cada. Resultado individual e conjunto, sem transferir saldo do teste original.</p></div><a href="http://127.0.0.1:8088/trading/ai-paper">Ver teste original congelado →</a></div>
    {version === 'v2' && <p className="ai-paper-notice">Experimento v2 prospectivo, com novo capital virtual de comparação e sem copiar operações ou memórias. Sinal técnico, avaliação de notícias/memória e veto financeiro ficam separados. <a href="http://127.0.0.1:8088/trading/parallel">Ver paralelo v1 preservado</a>.</p>}
    <p className="ai-paper-notice">Dinheiro real e Testnet desabilitados. O teto é único: US$ 10/dia UTC para o original e todos os experimentos paralelos juntos. Uma reserva sem confirmação continua consumindo orçamento. O computador precisa permanecer ligado, acordado e conectado.</p>
    {query.isPending ? <p role="status">Consultando as subcarteiras…</p> : query.isError ? <p role="alert">Não foi possível consultar o experimento paralelo. O teste original permanece separado. Confira se a instância paralela está ligada.</p> : !r ? <section className="ai-paper-card"><h2>Uma divisão, sem duplicar capital</h2><p>Nova: R$ 250 em BTC + R$ 500 em caixa. Lyra: R$ 250 em BTC + R$ 500 em caixa. Abertura na mesma cotação pública, sem criar operações anteriores. Encerramento na data do teste original.</p><button onClick={() => start.mutate()} disabled={start.isPending}>Ativar somente o experimento virtual paralelo</button>{start.isError && <p role="alert">Ativação não concluída. Recarregue para conferir; a operação é idempotente e exige o teste original congelado ativo.</p>}</section> : <>
      <p>Início: {time(r.experiment.startedAt)} · Fim: {time(r.experiment.endsAt)}. Gasto global hoje: US$ {r.spentUsd.toFixed(4)} + US$ {r.reservedUsd.toFixed(4)} reservados, de US$ {r.dailyBudgetUsd.toFixed(2)}.</p>
      <section className="ai-paper-metrics" aria-label="Resultado conjunto"><article><span>Patrimônio das duas antes da IA</span><strong>{money(r.total.equityBrl)}</strong><small>Capital total inicial: {money(r.total.initialBrl)}</small></article>
        <article><span>Líquido conjunto após IA e provisão</span><strong>{money(r.total.netBrl)}</strong><small>Realizado: {money(r.total.realizedBrl)} · aberto: {money(r.total.unrealizedBrl)}</small></article>
        <article><span>IA conhecida / provisão do paralelo</span><strong>{money(r.total.aiCostBrl)}</strong><small>Provisão: {money(r.total.uncertainAiCostBrl)}</small></article>
        <article><span>Se mantivesse BTC e caixa</span><strong>{money(r.total.holdBenchmarkBrl)}</strong><small>Diferença após IA: {money(r.total.differenceFromHoldBrl)} · {r.total.fills} execuções</small></article></section>
      <p>As marcas de preço de cada subcarteira têm horário próprio. Taxas e slippage já estão no trading; IA é descontada uma vez. Conversão contábil fixa: US$ 1 = R$ 5,6878, sem IOF/spread e sem conciliação com fatura. Os R$ 1.500 do teste original não entram nesta soma.</p>
      <div className="ai-paper-columns">{r.sleeves.map(s => <SleeveCard key={s.agentId} sleeve={s} base={base} queryKey={queryKey} />)}</div>
      <section className="ai-paper-card"><h2>Regras e isolamento</h2><p>Entrada até R$ 75 por subcarteira; exposição até 50%; risco planejado por operação 1%, diário 3% e drawdown 10%. Até seis intenções IA por dia UTC para o paralelo inteiro, sem impedir stops e alvos. Sem transferências entre Nova e Lyra.</p><p>Nova só pode ser autorizada por sua estratégia de tendência, Lyra pela reversão. Orion coordena evidências e Aegis revisa o risco de cada uma. Memórias e custos têm vínculo com a própria carteira. Estratégias experimentais; resultado positivo não libera dinheiro real.</p><p>O backend original e seu congelamento permanecem intactos. O consumo compartilhado de IA pode reduzir as chamadas disponíveis para qualquer dos testes.</p></section>
    </>}
  </main></div>;
}
