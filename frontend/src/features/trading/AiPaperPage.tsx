import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { apiClient } from '@/lib/apiClient';
import { WorkspaceHeader, stateLabel } from './WorkspaceHeader';
import type { Detail } from './types';
import AiPaperExplanation from './AiPaperExplanation';
import AutoEvaluationPanel from './AutoEvaluationPanel';
import './workspace.css';
import './ai-paper.css';

interface Scenario { walletId: string; startedAt: number; endsAt: number; localDate: string; seedQuantity: number; seedPrice: number; lastMarkAt: number; lastEquityBrl: number; lastPriceBrl: number }
interface Intent { id: string; createdAt: number; requestedAction: string; state: string; reason: string; decisionId: string }
interface Report { dailyBudgetUsd: number; scenario: Scenario; wallet: Detail; resultBrl: number; holdBenchmarkBrl: number; differenceFromHoldBrl: number; ended: boolean; markState: string; decisions: Intent[] }
const brl = (value: number) => (Math.abs(value) < .005 ? 0 : value).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
const time = (value: number) => new Date(value).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo' });
const action = (value: string) => ({ BUY: 'Comprar', SELL: 'Vender', HOLD: 'Aguardar' }[value] ?? value);

export default function AiPaperPage() {
  const client = useQueryClient();
  const query = useQuery({ queryKey: ['ai-paper'], queryFn: async () => (await apiClient.get<Report | null>('/trading/ai-paper')).data, refetchInterval: 5000 });
  const start = useMutation({ mutationFn: async () => (await apiClient.post<Report>('/trading/ai-paper', {})).data,
    onSuccess: data => client.setQueryData(['ai-paper'], data) });
  const pause = useMutation({ mutationFn: async () => apiClient.post(`/trading/wallets/${query.data!.scenario.walletId}/pause`, { paused: !query.data!.wallet.summary.paused }),
    onSuccess: () => client.invalidateQueries({ queryKey: ['ai-paper'] }) });
  const report = query.data; const s = report?.scenario; const w = report?.wallet;
  const fills = w?.decisions.flatMap(d => d.orders.flatMap(o => o.fills.map(f => ({ ...f, side: o.side, reason: o.reason, kind: o.kind })))).sort((a, b) => b.time - a.time) ?? [];
  return <div className="trading-workspace"><WorkspaceHeader /><main className="ai-paper-page">
    <div className="ai-paper-heading"><div><span className="ai-paper-eyebrow">EXPERIMENTO · BTC/BRL · SALDO VIRTUAL</span><h1>Uma carteira. Decisões rastreáveis.</h1><p>Indicadores, notícias e memória orientam o analista. O motor confere os limites e simula a execução.</p></div><Link to="/trading/office">Ver a equipe no escritório →</Link></div>
    <p className="ai-paper-notice">Dinheiro real desabilitado · Anthropic até US$ {report?.dailyBudgetUsd?.toLocaleString('pt-BR') ?? '—'}/dia, compartilhados por toda a equipe (UTC). O computador precisa permanecer ligado e conectado. Novos gatilhos de candles fechados podem convocar a equipe; cotação contínua e fontes consultadas a cada dois minutos.</p>
    {(query.isError || start.isError || pause.isError) && <p role="alert">Não foi possível concluir a operação. Recarregue para conferir o estado; a ativação é única e preserva o saldo existente.</p>}
    {query.isPending ? <p role="status">Consultando o experimento…</p> : !report ? <section className="ai-paper-card"><h2>R$ 500 em BTC + R$ 1.000 livres</h2><p>A quantidade de BTC será calculada na cotação pública da ativação. O teste acompanha vinte e quatro horas desde a ativação, sem reconstruir operações anteriores.</p><button onClick={() => start.mutate()} disabled={start.isPending}>{start.isPending ? 'Obtendo cotação…' : 'Ativar teste virtual de R$ 1.500'}</button></section> : s && w && <>
      <div className="ai-paper-status"><span>{report.ended ? 'Período encerrado' : w.summary.paused ? 'Pausado' : 'Em acompanhamento'} · {stateLabel(w.paper?.state ?? w.summary.feedState)}</span><span>Última avaliação: {time(s.lastMarkAt)} {report.markState === 'Stale' && '· cotação atrasada'}</span><button onClick={() => pause.mutate()} disabled={pause.isPending || report.ended}>{w.summary.paused ? 'Retomar paper' : 'Pausar novas decisões'}</button></div>
      <section className="ai-paper-metrics" aria-label="Resultado do teste virtual">
        <article><span>Patrimônio {report.ended ? 'na última cotação do período' : 'atual'}</span><strong>{brl(s.lastEquityBrl)}</strong><small>Base: R$ 1.500,00</small></article>
        <article><span>Resultado líquido parcial</span><strong className={report.resultBrl < 0 ? 'negative' : 'positive'}>{brl(report.resultBrl)}</strong><small>{(report.resultBrl / 15).toFixed(3)}% desde a ativação</small></article>
        <article><span>Se mantivesse o BTC e o caixa</span><strong>{brl(report.holdBenchmarkBrl)}</strong><small>Diferença da estratégia: {brl(report.differenceFromHoldBrl)}</small></article>
        <article><span>Execuções simuladas</span><strong>{fills.length}</strong><small>{brl(w.summary.fees)} em taxas acumuladas</small></article>
      </section>
      <AutoEvaluationPanel walletId={s.walletId} />
      <div className="ai-paper-columns"><section className="ai-paper-card"><h2>Saldo e período</h2><dl><dt>Caixa livre / reservado</dt><dd>{brl(w.freeCash)} / {brl(w.lockedCash)}</dd><dt>BTC livre / reservado</dt><dd>{w.freeQuantity.toFixed(12)} / {w.lockedQuantity.toFixed(12)}</dd><dt>Resultado realizado / em aberto</dt><dd>{brl(w.summary.realizedPnl)} / {brl(w.unrealizedPnl)}</dd><dt>Cotação de referência</dt><dd>{brl(s.lastPriceBrl)} por BTC</dd><dt>Abertura</dt><dd>{time(s.startedAt)}</dd><dt>Fim das novas decisões</dt><dd>{time(s.endsAt)}</dd><dt>Saldo BTC de abertura</dt><dd>{s.seedQuantity.toFixed(12)} BTC a {brl(s.seedPrice)}</dd><dt>Conciliação do razão</dt><dd>{w.reconciled ? 'Conferida' : 'Divergência: entradas suspensas'}</dd></dl><p>O BTC de abertura não é uma compra simulada. Seu custo inicial de R$ 500 serve à medição deste teste. Resultado inclui a oscilação desse BTC, mesmo sem novas operações.</p>{report.ended && <p>O resultado do período usa a última cotação recebida antes do fim das vinte e quatro horas. Se houver atraso, não representa um fechamento confirmado. Os saldos atuais podem incluir proteções posteriores.</p>}</section>
      <section className="ai-paper-card"><h2>Limites do experimento</h2><ul><li>Até R$ 150 por nova entrada e 50% do patrimônio inicial em exposição.</li><li>Risco planejado por operação: 1%; diário: 3%; drawdown: 10%. Stops dependem do preço recebido e podem ultrapassar esses valores.</li><li>Até seis intenções de ordem/dia UTC; intervalo mínimo de cinco minutos.</li><li>Taxa estimada de 0,10% por execução e slippage adverso de 0,05%. Não são as tarifas da sua conta.</li><li>Comprar ou vender exige notícia válida, memória anterior citada e parecer do revisor de risco. Na dúvida, aguardar. Proteções virtuais de stop e alvo do BTC existente podem vender sem nova reunião ou notícia.</li></ul><p>Política experimental sem validação de rentabilidade. As estratégias históricas reprovadas continuam reprovadas. A pausa suspende novas decisões; proteções virtuais continuam.</p><Link to={`/trading/office?wallet=${s.walletId}`}>Inspecionar agentes, notícias e memória →</Link></section></div>
      <section className="ai-paper-card"><h2>Decisões da equipe</h2><p>Uma decisão de aguardar também faz parte do teste. Consulte a reunião e suas evidências no escritório.</p>{report.decisions.length === 0 ? <p>Aguardando a primeira reunião concluída e sua validação pelo motor.</p> : report.decisions.map(i => <article className="ai-paper-event" key={i.id}><strong>{action(i.requestedAction)} · {i.state === 'PendingExecution' ? 'Intenção registrada; confira a execução abaixo' : i.state === 'Hold' ? 'Aguardar' : 'Recusada pelo motor'}</strong><small>{time(i.createdAt)} · reunião {i.id}</small><p><strong>Justificativa registrada:</strong> {i.reason}</p><AiPaperExplanation walletId={s.walletId} runId={i.id} /></article>)}</section>
      <section className="ai-paper-card"><h2>Execuções no mercado público</h2>{fills.length === 0 ? <p>Nenhuma execução simulada até agora.</p> : <div className="ai-paper-table"><table><thead><tr><th>Horário</th><th>Lado</th><th>Origem</th><th>BTC</th><th>Preço</th><th>Taxa</th><th>Realizado</th></tr></thead><tbody>{fills.map(f => <tr key={f.id}><td>{time(f.time)}</td><td>{action(f.side)}</td><td>{({ ObservedStop: 'Proteção: stop', ObservedTarget: 'Proteção: alvo', AiMarket: 'Proposta IA validada' } as Record<string, string>)[f.kind] ?? f.kind}</td><td>{f.quantity.toFixed(8)}</td><td>{brl(f.price)}</td><td>{brl(f.commission)}</td><td>{brl(f.realizedPnl)}</td></tr>)}</tbody></table></div>}</section>
    </>}
  </main></div>;
}
