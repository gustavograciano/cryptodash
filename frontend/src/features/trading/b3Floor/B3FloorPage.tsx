import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, NavLink, useSearchParams } from 'react-router-dom';
import { apiClient } from '@/lib/apiClient';
import RobotPortrait from '../office3d/RobotPortrait';
import { CUT, brl, nextStep, sideLabel, signedBrl, summarize, type B3Agent, type B3Contract, type B3FloorReport, type B3Metrics } from './model';
import { B3_STATUS, b3Color, b3Footer, b3Status, b3Task, b3View } from './view';
import '../agentOffice/agent-office.css';

// lazy() perde o genérico da cena; o cast devolve a assinatura original.
const AgentOfficeScene = lazy(() => import('../agentOffice/AgentOfficeScene')) as unknown as typeof import('../agentOffice/AgentOfficeScene').default;
const date = (iso: string | null | undefined) => iso ? new Date(`${iso.slice(0, 10)}T00:00:00Z`).toLocaleDateString('pt-BR', { timeZone: 'UTC' }) : '—';
const num = (v: number | null | undefined, d = 2) => v == null ? '—' : v.toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
const tone = (v: number | null | undefined) => v == null || v === 0 ? '' : v > 0 ? 'ao-up' : 'ao-down';
type Filter = 'all' | 'Controle' | 'Vaga';
type View = '3d' | 'cards';
const FILTERS: { id: Filter; label: string }[] = [{ id: 'all', label: 'Todos' }, { id: 'Controle', label: 'Controles' }, { id: 'Vaga', label: 'Vagas' }];
const LEGEND = ['Rodando', 'AguardandoDados', 'AguardandoRegra', 'Cortar'] as const;

function hasWebGL() {
  try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; }
}

export default function B3FloorPage() {
  const query = useQuery({ queryKey: ['b3-floor'], queryFn: async () => (await apiClient.get<B3FloorReport>('/trading/floors/b3')).data, refetchInterval: 60_000 });
  const [params, setParams] = useSearchParams();
  const selected = params.get('agente');
  const [filter, setFilter] = useState<Filter>('all');
  const [view, setView] = useState<View>(() => (localStorage.getItem('cd.office.view') as View) ?? (window.innerWidth < 900 ? 'cards' : '3d'));
  const [webgl] = useState(hasWebGL);
  const [sceneFailed, setSceneFailed] = useState(false);
  useEffect(() => { localStorage.setItem('cd.office.view', view); }, [view]);

  const data = query.data;
  const agents = useMemo(() => data?.agents ?? [], [data]);
  const visible = useMemo(() => agents.filter(a => filter === 'all' || a.role === filter), [agents, filter]);
  const dimmed = useMemo(() => new Set(agents.filter(a => !visible.includes(a)).map(a => a.id)), [agents, visible]);
  const summary = data ? summarize(data) : null;
  const agent = agents.find(a => a.id === selected) ?? null;
  const show3d = view === '3d' && webgl && !sceneFailed;
  const win = data?.contracts.find(c => c.symbol === 'WIN'); const wdo = data?.contracts.find(c => c.symbol === 'WDO');

  const select = useCallback((id: string | null) => {
    setParams(prev => { const next = new URLSearchParams(prev); if (id) next.set('agente', id); else next.delete('agente'); return next; }, { replace: true });
  }, [setParams]);
  useEffect(() => {
    function key(e: KeyboardEvent) {
      if ((e.target as HTMLElement)?.closest('input,select,textarea')) return;
      if (e.key === 'Escape') select(null);
      if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
        const list = visible.length ? visible : agents; if (!list.length) return;
        const i = list.findIndex(a => a.id === selected);
        select(list[e.key === 'ArrowRight' ? (i + 1) % list.length : (i <= 0 ? list.length - 1 : i - 1)].id);
      }
    }
    window.addEventListener('keydown', key); return () => window.removeEventListener('keydown', key);
  }, [agents, visible, selected, select]);

  return <div className="ao-app">
    <header className="ao-topbar">
      <Link to="/trading/office" className="ao-brand"><span className="ao-logo" aria-hidden>◆</span>CriptoDash <small>Escritório</small></Link>
      <nav aria-label="Andares e áreas do produto">
        <NavLink to="/trading/office" end>Andar Cripto</NavLink>
        <NavLink to="/trading/office/b3">Andar B3</NavLink>
        <NavLink to="/trading/agents">Relatório dos agentes</NavLink>
        <NavLink to="/trading/research">Pesquisa</NavLink>
        <NavLink to="/portfolio">Carteira pessoal</NavLink>
      </nav>
      <div className="ao-topbar-right">
        <span className="ao-chip ao-chip-paper" title="O andar B3 não envia ordem a nenhuma corretora."><i />Modo paper · dinheiro real bloqueado</span>
      </div>
    </header>

    <section className="ao-kpis" aria-label="Resumo do andar B3">
      <Kpi label="Agentes no andar" value={summary ? `${summary.controls} + ${summary.openSlots} vagas` : '—'} hint="Um controle por contrato e vagas para os setups do trader." />
      <Kpi label="Dados do MT5" value={summary ? `${summary.dataReady} de ${summary.contracts} contratos` : '—'} hint={data && summary ? nextStep(data, summary) : ''} />
      <ContractKpi c={win} />
      <ContractKpi c={wdo} />
      <Kpi label="Resultado paper" value={summary?.paperNetBrl == null ? '—' : signedBrl(summary.paperNetBrl)}
        hint={data ? `Desde ${date(data.paperStart)} · período lacrado ${date(data.holdoutFrom)} a ${date(data.holdoutTo)} não é exibido` : ''} />
    </section>

    <div className="ao-toolbar">
      <div className="ao-filters" role="group" aria-label="Filtrar agentes">
        {FILTERS.map(f => <button key={f.id} aria-pressed={filter === f.id} onClick={() => setFilter(f.id)}>{f.label}<span>{f.id === 'all' ? agents.length : agents.filter(a => a.role === f.id).length}</span></button>)}
      </div>
      <div className="ao-segment" role="group" aria-label="Modo de visualização" style={{ marginLeft: 'auto' }}>
        <button aria-pressed={view === '3d'} onClick={() => setView('3d')} disabled={!webgl || sceneFailed}>Escritório 3D</button>
        <button aria-pressed={view === 'cards'} onClick={() => setView('cards')}>Cartões</button>
      </div>
    </div>

    <main className={`ao-main ${agent ? 'has-inspector' : ''}`}>
      <section className="ao-stage" aria-label="Agentes do andar B3">
        {query.isLoading && <div className="ao-empty" role="status"><div className="ao-spinner" />Abrindo o andar B3…</div>}
        {query.isError && <div className="ao-empty" role="alert"><strong>Não foi possível consultar o andar B3.</strong><p>Nenhuma posição foi alterada.</p><button className="ao-btn" onClick={() => query.refetch()}>Tentar novamente</button></div>}
        {data && agents.length > 0 && <>
          {show3d
            ? <Suspense fallback={<div className="ao-empty" role="status"><div className="ao-spinner" />Montando o andar B3…</div>}>
              <AgentOfficeScene<B3Agent> agents={agents} view={b3View} dimmed={dimmed} selected={selected} onSelect={select} onFail={() => { setSceneFailed(true); setView('cards'); }} />
              <div className="ao-legend" aria-label="Legenda">{LEGEND.map(k => <span key={k} title={B3_STATUS[k].help}><i style={{ background: B3_STATUS[k].color }} />{B3_STATUS[k].label}</span>)}</div>
              <p className="ao-hint">Clique em um robô · arraste para girar · role para aproximar{selected && <> · <button onClick={() => select(null)}>Ver a sala inteira</button></>}</p>
            </Suspense>
            : <div className="ao-cards">{visible.map(a => <AgentCard key={a.id} a={a} selected={a.id === selected} onSelect={() => select(a.id)} />)}</div>}
          {data.message && <div className="ao-banner ao-banner-warn" role="status" style={{ position: 'absolute', left: 14, right: 14, top: 'auto', bottom: show3d ? 84 : 14, zIndex: 3, margin: 0 }}>{data.message}</div>}
        </>}
        {data && show3d && <nav className="ao-dock" aria-label="Ir até um agente">{agents.map(a => { const st = b3Status(a); return <button key={a.id} onClick={() => select(a.id)} aria-pressed={a.id === selected} className={dimmed.has(a.id) ? 'is-dimmed' : ''} title={`${a.agent} · ${a.name} · ${st.label}`}>
          <RobotPortrait color={b3Color(a.id)} size={30} /><span>{a.agent}</span><i style={{ background: st.color }} />
        </button>; })}</nav>}
      </section>
      {agent && data && <Inspector a={agent} r={data} onClose={() => select(null)} />}
    </main>

    {data && <footer className="ao-footer"><span>{data.contracts.map(c => c.data.available ? `${c.symbol}: ${c.data.bars.toLocaleString('pt-BR')} barras até ${c.data.to}` : `${c.symbol}: sem dados`).join(' · ')}</span>
      <span>{data.version} · {num(data.slippageTicks, 0)} tick de slippage por lado · nenhum agente usa IA ou notícia para decidir</span></footer>}
  </div>;
}

function Kpi({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return <div className="ao-kpi"><span>{label}</span><strong>{value}</strong>{hint && <small>{hint}</small>}</div>;
}
function ContractKpi({ c }: { c?: B3Contract }) {
  if (!c) return <Kpi label="Contrato" value="—" />;
  return <Kpi label={`${c.name} (${c.symbol})`} value={c.currentCode} hint={`Vence ${date(c.expiry)} · rolar até ${date(c.rollBy)} · ida e volta ${brl(c.roundTripBrl)}`} />;
}

function AgentCard({ a, selected, onSelect }: { a: B3Agent; selected: boolean; onSelect: () => void }) {
  const st = b3Status(a);
  return <button className={`ao-card ${selected ? 'is-selected' : ''}`} onClick={onSelect} style={{ ['--agent' as string]: b3Color(a.id) }}>
    <div className="ao-card-head"><RobotPortrait color={b3Color(a.id)} size={46} /><span><strong>{a.agent}</strong><small>{a.name}</small></span><em className={`ao-pill ao-tone-${st.tone}`}>{st.label}</em></div>
    <div className="ao-card-doing"><span>Fazendo agora</span><p>{st.verb}</p><small>{b3Task(a)}</small></div>
    <p className="ao-card-next"><span>{a.role === 'Vaga' ? 'Entra quando' : 'Regra'}</span>{a.entry.split('. ')[0]}</p>
    <dl className="ao-card-stats">
      <div><dt>Contrato</dt><dd>{a.symbol}</dd></div>
      <div><dt>Paper</dt><dd className={tone(a.paper?.netBrl)}>{a.paper ? signedBrl(a.paper.netBrl) : '—'}</dd></div>
      <div><dt>Até 2024</dt><dd className={tone(a.development?.netBrl)}>{a.development ? signedBrl(a.development.netBrl, 0) : '—'}</dd></div>
    </dl>
  </button>;
}

function Inspector({ a, r, onClose }: { a: B3Agent; r: B3FloorReport; onClose: () => void }) {
  const st = b3Status(a); const cut = CUT[a.cutStatus] ?? { label: a.cutStatus, tone: 'neutral' };
  const contract = r.contracts.find(c => c.symbol === a.symbol);
  return <aside className="ao-inspector" aria-label={`Detalhes de ${a.agent}`} style={{ ['--agent' as string]: b3Color(a.id) }}>
    <header><RobotPortrait color={b3Color(a.id)} size={58} /><div><h2>{a.agent}</h2><p>{a.name}</p><span>{a.role} · {a.symbol}</span></div>
      <button className="ao-icon-btn" onClick={onClose} aria-label="Fechar detalhes (Esc)">×</button></header>
    <div className={`ao-status-card ao-tone-${st.tone}`}><span>Fazendo agora</span><strong>{st.verb}</strong><p>{st.help}</p></div>
    <div className="ao-tab-body">
      <div className="ao-rule"><span>Entra quando</span><p>{a.entry}</p></div>
      <div className="ao-rule"><span>Sai quando</span><p>{a.exit}</p></div>
      {contract && <Row label="Contrato vigente" value={`${contract.currentCode} · vence ${date(contract.expiry)}`} sub={`Ponto ${brl(contract.pointValueBrl)} · tick ${num(contract.tickPoints, contract.tickPoints % 1 ? 1 : 0)} pt · ida e volta ${brl(contract.roundTripBrl)} (${num(contract.roundTripPoints, 1)} pts)`} />}
      {a.role === 'Controle' && <>
        <Metric title="Paper (evidência nova)" m={a.paper} empty={`Começa em ${date(r.paperStart)}.`} />
        <Metric title="Histórico até 2024" m={a.development} empty="Sem barras antes do período lacrado." />
        <Row label="Regra de corte" value={<span className={`ao-pill ao-tone-${cut.tone}`}>{cut.label}</span>} sub="Após 90 pregões de paper, resultado e Sharpe negativos = desligar." />
        {a.recentTrades.length > 0 && <ol className="ao-trades">{[...a.recentTrades].reverse().map(t => <li key={t.date}>
          <div><strong>{date(t.date)} · {t.code}</strong><span className={tone(t.netBrl)}>{signedBrl(t.netBrl)}</span></div>
          <small>{sideLabel(t.side)} {t.entryTime} a {num(t.entry, t.entry % 1 ? 1 : 0)} → {t.exitTime} a {num(t.exit, t.exit % 1 ? 1 : 0)} · {t.exitReason}</small>
        </li>)}</ol>}
      </>}
      {a.role === 'Vaga' && <div className="ao-callout"><strong>Como esta vaga é preenchida</strong><p>O trader descreve o setup (horário, gatilho, stop, alvo, saída por tempo, contratos). A regra é pré-registrada, testada com dados do MT5 até 2024 e no período lacrado uma única vez. Só então vira agente em paper.</p></div>}
      <p className="ao-fineprint">{b3Footer(a)} · somente paper, sem ordem real.</p>
    </div>
  </aside>;
}

function Row({ label, value, sub }: { label: string; value: React.ReactNode; sub?: string }) {
  return <div className="ao-row"><span>{label}</span><strong>{value}</strong>{sub && <small>{sub}</small>}</div>;
}
function Metric({ title, m, empty }: { title: string; m: B3Metrics | null; empty: string }) {
  if (!m) return <div className="ao-metric"><h3>{title}</h3><p className="ao-fineprint">{empty}</p></div>;
  return <div className="ao-metric"><h3>{title} <small>{date(m.from)} a {date(m.to)}</small></h3>
    <dl>
      <div><dt>Líquido</dt><dd className={tone(m.netBrl)}>{signedBrl(m.netBrl)}</dd></div>
      <div><dt>Após IR estimado</dt><dd className={tone(m.afterTaxBrl)}>{signedBrl(m.afterTaxBrl)}</dd></div>
      <div><dt>Custos pagos</dt><dd>{brl(m.costsBrl)}</dd></div>
      <div><dt>Pregões / operações</dt><dd>{m.sessions} / {m.trades}</dd></div>
      <div><dt>Acerto</dt><dd>{m.winRatePct == null ? '—' : `${num(m.winRatePct, 0)}%`}</dd></div>
      <div><dt>Queda máx.</dt><dd>{brl(m.maxDrawdownBrl)}</dd></div>
    </dl></div>;
}
