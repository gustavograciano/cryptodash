import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { apiClient } from '@/lib/apiClient';
import './workspace.css';

type Target = { asset: string | null; weight: number; reason: string };
type Metrics = { from: string; to: string; days: number; finalEquity: number; netPnl: number; returnPct: number; cagrPct: number | null; maxDrawdownPct: number; sharpe: number | null; trades: number; winRatePct: number | null; exposurePct: number; costsPaid: number };
type Trade = { asset: string; entryDate: string; exitDate: string | null; entryPrice: number; exitPrice: number | null; days: number; netReturnPct: number | null; entryReason: string; exitReason: string | null };
type Agent = { id: string; agent: string; name: string; family: string; market: string; entry: string; exit: string; signal: Target; signalDate: string; paper: Metrics | null; paperCurve: { date: string; equity: number }[]; paperTrades: Trade[]; development: Metrics | null; recent: Metrics | null; cutStatus: string };
type Report = { version: string; state: string; error: string | null; paperStart: string; paperDays: number; capitalUsdt: number; costPerSidePct: number; dataAsOf: string | null; source: string; realMoneyEnabled: boolean; agents: Agent[]; benchmark: Agent | null; notes: string[] };

const COLORS = ['#80d9cd', '#d6bd88', '#79b1db', '#b69ad8', '#7bc4aa', '#d5ad73', '#d798ae', '#8abfc8', '#e8a87c', '#a3d977'];
const n = (v: number | null | undefined, d = 2) => v == null ? '—' : v.toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
const signed = (v: number | null | undefined, d = 1) => v == null ? '—' : `${v > 0 ? '+' : ''}${n(v, d)}%`;
const tone = (v: number | null | undefined) => v == null ? '' : v > 0 ? 'positive-text' : v < 0 ? 'negative-text' : '';
const position = (t: Target) => t.asset == null ? 'Caixa' : t.asset === 'BTC-CARRY' ? 'Carry BTC (delta neutro)' : `${n(t.weight * 100, 0)}% ${t.asset.replace('USDT', '')}`;
const cut: Record<string, [string, string]> = {
  AguardandoInicio: ['Aguardando início', 'waiting'], EmObservacao: ['Em observação', 'waiting'], Manter: ['Manter', 'positive'], Cortar: ['Cortar', 'negative'],
};

export default function StrategyDeskPage() {
  const query = useQuery({ queryKey: ['strategy-desk'], queryFn: async () => (await apiClient.get<Report>('/trading/agents')).data, refetchInterval: 15 * 60_000 });
  const [selected, setSelected] = useState<string | null>(null);
  const data = query.data;
  const agent = data?.agents.find(a => a.id === selected) ?? data?.agents[0];
  const curve = useMemo(() => {
    if (!data) return [];
    const rows = new Map<string, Record<string, number | string>>();
    for (const a of [...data.agents, ...(data.benchmark ? [data.benchmark] : [])])
      for (const p of a.paperCurve) rows.set(p.date, { ...(rows.get(p.date) ?? { date: p.date }), [a.agent]: p.equity });
    return [...rows.values()];
  }, [data]);

  return <div className="workspace-page"><main className="research-main">
    <nav style={{ display: 'flex', gap: 20, fontSize: 14 }}><Link to="/trading">Mesa quantitativa</Link><Link to="/trading/office">Escritório dos agentes</Link><Link to="/trading/research">Histórico de pesquisa</Link><Link to="/portfolio">Portfólio</Link></nav>
    <header className="research-intro"><div>
      <p>CRIPTODASH · MESA DE 10 AGENTES · SOMENTE PAPER</p>
      <h1>Dez agentes, dez estratégias, uma carteira virtual cada.</h1>
      <p>Cada agente segue uma única regra diária, decidida no fechamento UTC e executada no dia seguinte, com {n(data?.costPerSidePct ?? 0.15)}% de custo por lado. Nenhum agente usa IA ou notícia, e nenhum envia ordem real.</p>
    </div><div className="research-snapshot"><span>Paper desde {data?.paperStart ?? '—'}</span><strong>{data ? `${data.paperDays} dia(s)` : '—'}</strong><p>Último fechamento: {data?.dataAsOf ?? '—'} · {n(data?.capitalUsdt ?? 0, 0)} USDT por agente</p></div></header>

    {query.isLoading && <p role="status">Carregando os 10 agentes…</p>}
    {query.isError && <p className="workspace-error" role="alert">Não foi possível consultar a mesa. Nenhuma posição foi alterada.</p>}
    {data?.error && <p className="workspace-error" role="alert">{data.error}</p>}
    {data?.state === 'Disabled' && <p className="workspace-error">Mesa desativada na configuração (StrategyDesk:Enabled).</p>}
    {data && <div className="research-risk-note">{data.notes.map(t => <p key={t} style={{ margin: '4px 0' }}>{t}</p>)}</div>}

    {data && data.agents.length > 0 && <>
      <div className="research-table-wrap"><table>
        <caption>Clique em um agente para ver a regra e as operações. P&L do paper em USDT, líquido de custos. Histórico: retorno total e Sharpe anualizado no período.</caption>
        <thead><tr><th>Agente</th><th>Estratégia</th><th>Posição para o próximo dia</th><th>Paper P&L</th><th>Paper %</th><th>Queda máx.</th><th>Operações</th><th>Status</th><th>2018–2024</th><th>2025–2026</th></tr></thead>
        <tbody>{[...data.agents, ...(data.benchmark ? [data.benchmark] : [])].map(a => {
          const [label, cls] = cut[a.cutStatus] ?? [a.cutStatus, ''];
          const isRef = a.id === 'buy-and-hold';
          return <tr key={a.id} aria-selected={a.id === agent?.id} onClick={() => !isRef && setSelected(a.id)} style={{ cursor: isRef ? 'default' : 'pointer', opacity: isRef ? .75 : 1 }}>
            <td><strong style={{ fontWeight: 500 }}>{a.agent}</strong><br /><small>{a.family}</small></td>
            <td>{a.name}</td>
            <td>{position(a.signal)}<br /><small style={{ color: '#9db7c7' }}>{a.signal.reason}</small></td>
            <td className={tone(a.paper?.netPnl)}>{a.paper ? n(a.paper.netPnl) : '—'}</td>
            <td className={tone(a.paper?.returnPct)}>{signed(a.paper?.returnPct, 2)}</td>
            <td>{a.paper ? `${n(a.paper.maxDrawdownPct, 1)}%` : '—'}</td>
            <td>{a.paper?.trades ?? '—'}</td>
            <td>{isRef ? 'Referência' : <span className={`workspace-state ${cls}`}>{label}</span>}</td>
            <td className={tone(a.development?.returnPct)}>{signed(a.development?.returnPct, 0)}<br /><small>Sharpe {n(a.development?.sharpe)}</small></td>
            <td className={tone(a.recent?.returnPct)}>{signed(a.recent?.returnPct, 0)}<br /><small>Sharpe {n(a.recent?.sharpe)}</small></td>
          </tr>;
        })}</tbody>
      </table></div>

      <section className="research-test-panel">
        <div className="research-chart-title"><h3>Patrimônio paper por agente (USDT)</h3><p>Cada linha é uma carteira separada de {n(data.capitalUsdt, 0)} USDT.</p></div>
        {curve.length > 1 ? <div className="research-curve" style={{ height: 360 }}><ResponsiveContainer><LineChart data={curve}>
          <CartesianGrid stroke="#2b465a" /><XAxis dataKey="date" stroke="#9db7c7" fontSize={11} /><YAxis stroke="#9db7c7" fontSize={11} domain={['auto', 'auto']} />
          <Tooltip contentStyle={{ background: '#132c40', border: '1px solid #426178' }} formatter={(v: number) => n(v)} /><Legend />
          {data.agents.map((a, k) => <Line key={a.id} dataKey={a.agent} stroke={COLORS[k % COLORS.length]} dot={false} strokeWidth={a.id === agent?.id ? 3 : 1.4} />)}
          {data.benchmark && <Line dataKey={data.benchmark.agent} stroke="#ffffff" strokeDasharray="5 4" dot={false} />}
        </LineChart></ResponsiveContainer></div>
          : <p>O paper começa em {data.paperStart}. A posição de cada agente para o primeiro dia já aparece na tabela; a curva surge depois do primeiro fechamento.</p>}
      </section>

      {agent && <section className="research-bottom-grid">
        <div><h2>{agent.agent} · {agent.name}</h2>
          <p><strong>Mercado:</strong> {agent.market}</p><p><strong>Entrada:</strong> {agent.entry}</p><p><strong>Saída:</strong> {agent.exit}</p>
          <p><strong>Decisão do fechamento de {agent.signalDate}:</strong> {position(agent.signal)}. {agent.signal.reason}.</p>
          {[['Histórico 2018–2024', agent.development], ['Histórico 2025–2026', agent.recent], ['Paper', agent.paper]].map(([label, m]) => {
            const x = m as Metrics | null;
            return <div key={label as string} className="research-cost-row"><span>{label as string}<br /><small>{x ? `${x.from} a ${x.to}` : 'sem dados ainda'}</small></span>
              <span>{x ? <><strong className={tone(x.returnPct)}>{signed(x.returnPct, 1)}</strong><br /><small>queda máx. {n(x.maxDrawdownPct, 1)}% · Sharpe {n(x.sharpe)} · {x.trades} operações · acerto {x.winRatePct == null ? '—' : `${n(x.winRatePct, 0)}%`} · custos {n(x.costsPaid)} USDT</small></> : '—'}</span></div>;
          })}
        </div>
        <div><h2>Operações no paper</h2>
          {agent.paperTrades.length === 0 ? <p>Nenhuma operação no paper ainda.</p> :
            <div className="research-table-wrap"><table><thead><tr><th>Ativo</th><th>Entrada</th><th>Saída</th><th>Dias</th><th>Resultado</th><th>Motivo</th></tr></thead>
              <tbody>{[...agent.paperTrades].reverse().map(t => <tr key={`${t.asset}${t.entryDate}`}><td>{t.asset.replace('USDT', '')}</td><td>{t.entryDate}<br /><small>{n(t.entryPrice)}</small></td><td>{t.exitDate ?? 'aberta'}<br /><small>{t.exitPrice ? n(t.exitPrice) : ''}</small></td><td>{t.days}</td><td className={tone(t.netReturnPct)}>{signed(t.netReturnPct, 2)}</td><td><small>{t.entryReason}{t.exitReason ? ` → ${t.exitReason}` : ''}</small></td></tr>)}</tbody></table></div>}
        </div>
      </section>}
      <footer className="workspace-footer"><span>{data.version} · {data.source}</span><span>Dinheiro real: {data.realMoneyEnabled ? 'ATIVO' : 'bloqueado'} · Testnet: bloqueada</span></footer>
    </>}
  </main></div>;
}
