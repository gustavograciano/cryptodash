import { lazy, Suspense, useCallback, useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, NavLink, useSearchParams } from 'react-router-dom';
import { apiClient } from '@/lib/apiClient';
import RobotPortrait from '../office3d/RobotPortrait';
import OnboardingTour, { TOUR_KEY } from './OnboardingTour';
import {
  ACTIVITY, CUT_STATUS, activityOf, agentColor, cadenceLabel, coin, firstSentence, matches, nextDecision, positionLabel, summarize,
  type Activity, type Agent, type DeskReport, type Filter, type Metrics,
} from './model';
import './agent-office.css';

const AgentOfficeScene = lazy(() => import('./AgentOfficeScene'));
const n = (v: number | null | undefined, d = 2) => v == null ? '—' : v.toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
const signed = (v: number | null | undefined, d = 1, unit = '%') => v == null ? '—' : `${v > 0 ? '+' : ''}${n(v, d)}${unit}`;
const toneOf = (v: number | null | undefined) => v == null || v === 0 ? '' : v > 0 ? 'ao-up' : 'ao-down';
const date = (iso: string | null | undefined) => iso ? new Date(`${iso}T00:00:00Z`).toLocaleDateString('pt-BR', { timeZone: 'UTC' }) : '—';
const FILTERS: { id: Filter; label: string }[] = [{ id: 'all', label: 'Todos' }, { id: 'holding', label: 'Posicionados' }, { id: 'watching', label: 'Em caixa' }, { id: 'carry', label: 'Carry' }, { id: 'cut', label: 'Para cortar' }];
type View = '3d' | 'cards';
type Tab = 'now' | 'rule' | 'results' | 'trades';

function hasWebGL() {
  try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; }
}

export default function AgentOfficePage() {
  const query = useQuery({ queryKey: ['strategy-desk'], queryFn: async () => (await apiClient.get<DeskReport>('/trading/agents')).data, refetchInterval: 5 * 60_000 });
  const [params, setParams] = useSearchParams();
  const selected = params.get('agente');
  const [filter, setFilter] = useState<Filter>('all');
  const [search, setSearch] = useState('');
  const [view, setView] = useState<View>(() => (localStorage.getItem('cd.office.view') as View) ?? (window.innerWidth < 900 ? 'cards' : '3d'));
  const [webgl] = useState(hasWebGL);
  const [sceneFailed, setSceneFailed] = useState(false);
  const [tab, setTab] = useState<Tab>('now');
  const [tour, setTour] = useState(() => !localStorage.getItem(TOUR_KEY));
  const [now, setNow] = useState(() => new Date());
  useEffect(() => { const id = window.setInterval(() => setNow(new Date()), 30_000); return () => window.clearInterval(id); }, []);
  useEffect(() => { localStorage.setItem('cd.office.view', view); }, [view]);

  const data = query.data;
  const agents = useMemo(() => data?.agents ?? [], [data]);
  const visible = useMemo(() => agents.filter(a => matches(a, filter, search)), [agents, filter, search]);
  const dimmed = useMemo(() => new Set(agents.filter(a => !visible.includes(a)).map(a => a.id)), [agents, visible]);
  const summary = data ? summarize(data) : null;
  const agent = agents.find(a => a.id === selected) ?? null;
  const decision = nextDecision(now);
  const show3d = view === '3d' && webgl && !sceneFailed;

  const select = useCallback((id: string | null) => {
    setParams(prev => { const next = new URLSearchParams(prev); if (id) next.set('agente', id); else next.delete('agente'); return next; }, { replace: true });
    if (id) setTab('now');
  }, [setParams]);

  useEffect(() => {
    function key(e: KeyboardEvent) {
      if (tour || (e.target as HTMLElement)?.closest('input,select,textarea')) return;
      if (e.key === 'Escape') select(null);
      if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
        const list = visible.length ? visible : agents; if (!list.length) return;
        const i = list.findIndex(a => a.id === selected);
        const next = e.key === 'ArrowRight' ? (i + 1) % list.length : (i <= 0 ? list.length - 1 : i - 1);
        select(list[next].id);
      }
    }
    window.addEventListener('keydown', key); return () => window.removeEventListener('keydown', key);
  }, [agents, visible, selected, select, tour]);

  const counts = useMemo(() => {
    const c: Record<string, number> = { all: agents.length };
    for (const a of agents) c[activityOf(a)] = (c[activityOf(a)] ?? 0) + 1;
    return c;
  }, [agents]);

  return <div className="ao-app">
    <header className="ao-topbar">
      <Link to="/trading/office" className="ao-brand"><span className="ao-logo" aria-hidden>◆</span>CriptoDash <small>Escritório</small></Link>
      <nav aria-label="Áreas do produto">
        <NavLink to="/trading/office" end>Andar Cripto</NavLink>
        <NavLink to="/trading/office/b3">Andar B3</NavLink>
        <NavLink to="/trading/agents">Relatório dos agentes</NavLink>
        <NavLink to="/trading" end>Mesa quantitativa</NavLink>
        <NavLink to="/trading/research">Pesquisa</NavLink>
        <NavLink to="/portfolio">Carteira pessoal</NavLink>
      </nav>
      <div className="ao-topbar-right">
        <span className="ao-chip ao-chip-paper" title="Nenhum agente envia ordem real ou de Testnet."><i />Modo paper · dinheiro real bloqueado</span>
        <button className="ao-icon-btn" onClick={() => setTour(true)} aria-label="Abrir o tour guiado" data-tour="help">?</button>
      </div>
    </header>

    <section className="ao-kpis" data-tour="kpis" aria-label="Resumo da mesa">
      <Kpi label="Agentes na mesa" value={summary ? String(summary.agents) : '—'} hint="Um robô por estratégia, cada um com carteira virtual própria." />
      <Kpi label="Posicionados agora" value={summary ? `${summary.positioned} de ${summary.agents}` : '—'} hint={summary ? `${summary.inCash} em caixa${summary.toCut ? ` · ${summary.toCut} para cortar` : ''}` : ''} />
      <Kpi label="Patrimônio paper" value={summary ? `${n(summary.paperEquity, 0)} USDT` : '—'}
        hint={summary?.paperStarted ? <span className={toneOf(summary.paperPnl)}>{signed(summary.paperPnl, 2, ' USDT')} desde {date(data?.paperStart)}</span> : `Começa em ${date(data?.paperStart)} · ${n(data?.capitalUsdt ?? 0, 0)} USDT por agente`} />
      <Kpi label={summary?.paperStarted ? 'Melhor no paper' : 'Melhor em 2025–2026'} value={summary ? (summary.paperStarted ? summary.best?.agent : summary.recentLeader?.agent) ?? '—' : '—'}
        hint={summary ? summary.paperStarted ? signed(summary.best?.paper?.returnPct, 2) : `${signed(summary.recentLeader?.recent?.returnPct, 1)} no histórico recente` : ''} />
      <Kpi label="Próxima decisão" value={`em ${decision.label}`} hint={`${decision.at.toLocaleString('pt-BR', { weekday: 'short', hour: '2-digit', minute: '2-digit' })} no seu horário · fechamento UTC`} />
    </section>

    <div className="ao-toolbar" data-tour="filters">
      <div className="ao-filters" role="group" aria-label="Filtrar agentes pelo que estão fazendo">
        {FILTERS.filter(f => f.id === 'all' || counts[f.id] || f.id === filter).map(f =>
          <button key={f.id} aria-pressed={filter === f.id} onClick={() => setFilter(f.id)} className={f.id !== 'all' ? `ao-filter-${f.id}` : ''}>
            {f.id !== 'all' && <i style={{ background: ACTIVITY[f.id as Activity].color }} />}{f.label}<span>{counts[f.id] ?? 0}</span>
          </button>)}
      </div>
      <input type="search" placeholder="Buscar agente ou estratégia" value={search} onChange={e => setSearch(e.target.value)} aria-label="Buscar agente ou estratégia" />
      <div className="ao-segment" role="group" aria-label="Modo de visualização" data-tour="views">
        <button aria-pressed={view === '3d'} onClick={() => setView('3d')} disabled={!webgl || sceneFailed} title={!webgl || sceneFailed ? 'Seu navegador não liberou WebGL' : undefined}>Escritório 3D</button>
        <button aria-pressed={view === 'cards'} onClick={() => setView('cards')}>Cartões</button>
      </div>
    </div>

    <main className={`ao-main ${agent ? 'has-inspector' : ''}`}>
      <section className="ao-stage" aria-label="Agentes" data-tour="stage">
        {query.isLoading && <div className="ao-empty" role="status"><div className="ao-spinner" />Chamando os 10 agentes para o escritório…</div>}
        {query.isError && <div className="ao-empty" role="alert"><strong>Não foi possível consultar a mesa.</strong><p>Nenhuma posição foi alterada. Confira se a API está no ar e tente de novo.</p><button className="ao-btn" onClick={() => query.refetch()}>Tentar novamente</button></div>}
        {data?.state === 'Disabled' && <div className="ao-empty"><strong>Mesa desativada</strong><p>Ative StrategyDesk:Enabled na configuração da API para ver os agentes.</p></div>}
        {data?.error && <div className="ao-banner ao-banner-warn" role="alert">{data.error}</div>}
        {data && agents.length > 0 && <>
          {show3d
            ? <Suspense fallback={<div className="ao-empty" role="status"><div className="ao-spinner" />Montando o escritório 3D…</div>}>
              <AgentOfficeScene agents={agents} dimmed={dimmed} selected={selected} onSelect={select} onFail={() => { setSceneFailed(true); setView('cards'); }} />
              <div className="ao-legend" aria-label="Legenda">{(['holding', 'watching', 'carry', 'cut'] as Activity[]).map(k => <span key={k} title={ACTIVITY[k].help}><i style={{ background: ACTIVITY[k].color }} />{ACTIVITY[k].label}</span>)}</div>
              <p className="ao-hint">Clique em um robô · arraste para girar · role para aproximar · ← → troca de agente{selected && <> · <button onClick={() => select(null)}>Ver a sala inteira</button></>}</p>
            </Suspense>
            : <div className="ao-cards">{visible.map(a => <AgentCard key={a.id} agent={a} selected={a.id === selected} onSelect={() => select(a.id)} />)}
              {!visible.length && <div className="ao-empty"><strong>Nenhum agente neste filtro.</strong><button className="ao-btn" onClick={() => { setFilter('all'); setSearch(''); }}>Limpar filtros</button></div>}</div>}
          {sceneFailed && view === 'cards' && <div className="ao-banner">O 3D não está disponível neste navegador; mostrando os cartões. Os dados são os mesmos.</div>}
        </>}
        {data && show3d && <nav className="ao-dock" data-tour="roster" aria-label="Ir até um agente">{agents.map(a => { const act = activityOf(a); return <button key={a.id} onClick={() => select(a.id)} aria-pressed={a.id === selected} className={dimmed.has(a.id) ? 'is-dimmed' : ''} title={`${a.agent} · ${a.name} · ${ACTIVITY[act].label}`}>
          <RobotPortrait color={agentColor(a.id)} size={30} /><span>{a.agent}</span><i style={{ background: ACTIVITY[act].color }} />
        </button>; })}</nav>}
      </section>

      {agent && data && <Inspector agent={agent} report={data} tab={tab} setTab={setTab} onClose={() => select(null)} />}
    </main>

    {data && <footer className="ao-footer"><span>Dados até {date(data.dataAsOf)} · {data.source}</span><span>{data.version} · custo {n(data.costPerSidePct)}% por lado · nenhum agente usa IA ou notícia para decidir</span></footer>}
    {tour && <OnboardingTour onClose={() => { localStorage.setItem(TOUR_KEY, '1'); setTour(false); }} />}
  </div>;
}

function Kpi({ label, value, hint }: { label: string; value: string; hint?: React.ReactNode }) {
  return <div className="ao-kpi"><span>{label}</span><strong>{value}</strong>{hint && <small>{hint}</small>}</div>;
}

function AgentCard({ agent: a, selected, onSelect }: { agent: Agent; selected: boolean; onSelect: () => void }) {
  const act = activityOf(a);
  return <button className={`ao-card ${selected ? 'is-selected' : ''}`} onClick={onSelect} style={{ ['--agent' as string]: agentColor(a.id) }}>
    <div className="ao-card-head"><RobotPortrait color={agentColor(a.id)} size={46} /><span><strong>{a.agent}</strong><small>{a.name}</small></span>
      <em className={`ao-pill ao-tone-${ACTIVITY[act].tone}`}>{ACTIVITY[act].label}</em></div>
    <div className="ao-card-doing"><span>Fazendo agora</span><p>{ACTIVITY[act].verb}</p><small>Último motivo: {a.signal.reason}</small></div>
    <p className="ao-card-next"><span>{act === 'watching' ? 'Entra quando' : 'Sai quando'}</span>{firstSentence(act === 'watching' ? a.entry : a.exit)}</p>
    <dl className="ao-card-stats">
      <div><dt>Posição</dt><dd>{positionLabel(a.signal)}</dd></div>
      <div><dt>Paper</dt><dd className={toneOf(a.paper?.returnPct)}>{a.paper ? signed(a.paper.returnPct, 2) : 'não começou'}</dd></div>
      <div><dt>2025–26</dt><dd className={toneOf(a.recent?.returnPct)}>{signed(a.recent?.returnPct, 0)}</dd></div>
    </dl>
  </button>;
}

function Inspector({ agent: a, report, tab, setTab, onClose }: { agent: Agent; report: DeskReport; tab: Tab; setTab: (t: Tab) => void; onClose: () => void }) {
  const act = activityOf(a); const cut = CUT_STATUS[a.cutStatus] ?? { label: a.cutStatus, tone: 'neutral', help: '' };
  return <aside className="ao-inspector" aria-label={`Detalhes de ${a.agent}`} style={{ ['--agent' as string]: agentColor(a.id) }}>
    <header>
      <RobotPortrait color={agentColor(a.id)} size={58} />
      <div><h2>{a.agent}</h2><p>{a.name}</p><span>{a.family} · {a.market}</span></div>
      <button className="ao-icon-btn" onClick={onClose} aria-label="Fechar detalhes (Esc)">×</button>
    </header>
    <div className={`ao-status-card ao-tone-${ACTIVITY[act].tone}`}>
      <span>Fazendo agora</span><strong>{ACTIVITY[act].verb}</strong><p>{ACTIVITY[act].help}</p>
    </div>
    <nav className="ao-tabs" role="tablist">
      {([['now', 'Agora'], ['rule', 'Regra'], ['results', 'Resultados'], ['trades', 'Operações']] as [Tab, string][]).map(([id, label]) =>
        <button key={id} role="tab" aria-selected={tab === id} onClick={() => setTab(id)}>{label}{id === 'trades' && a.paperTrades.length > 0 && <span>{a.paperTrades.length}</span>}</button>)}
    </nav>
    <div className="ao-tab-body">
      {tab === 'now' && <>
        <Row label="Posição para o próximo dia" value={positionLabel(a.signal)} />
        <Row label="Último motivo da decisão" value={a.signal.reason} sub={`Fechamento de ${date(a.signalDate)}`} />
        <Row label="Resultado no paper" value={a.paper ? <span className={toneOf(a.paper.netPnl)}>{signed(a.paper.netPnl, 2, ' USDT')} ({signed(a.paper.returnPct, 2)})</span> : 'Ainda sem resultado'}
          sub={a.paper ? `${a.paper.trades} operações · queda máx. ${n(a.paper.maxDrawdownPct, 1)}%` : `O paper começa em ${date(report.paperStart)} com ${n(report.capitalUsdt, 0)} USDT.`} />
        <Row label="Próxima reavaliação" value={cadenceLabel(a)} />
        <Row label="Status na regra de corte" value={<span className={`ao-pill ao-tone-${cut.tone}`}>{cut.label}</span>} sub={cut.help} />
        {act === 'watching' && <div className="ao-callout"><strong>O que faria o robô entrar</strong><p>{a.entry}</p></div>}
        {act !== 'watching' && <div className="ao-callout"><strong>O que faria o robô sair</strong><p>{a.exit}</p></div>}
      </>}
      {tab === 'rule' && <>
        <div className="ao-rule"><span>Entra quando</span><p>{a.entry}</p></div>
        <div className="ao-rule"><span>Sai quando</span><p>{a.exit}</p></div>
        <Row label="Mercado" value={a.market} />
        <Row label="Frequência" value={cadenceLabel(a)} sub="Decide no fechamento e executa no dia seguinte." />
        <Row label="Custos considerados" value={`${n(report.costPerSidePct)}% por lado`} sub="Taxa + slippage, já descontados do resultado." />
        <p className="ao-fineprint">Parâmetros de livro, fixados antes do paper. A regra não usa IA nem notícias e não muda sem novo registro.</p>
      </>}
      {tab === 'results' && <>
        <MetricBlock title="Paper (evidência nova)" m={a.paper} empty={`Começa em ${date(report.paperStart)}.`} />
        <MetricBlock title="Histórico 2025–2026" m={a.recent} compare={report.benchmark?.recent} />
        <MetricBlock title="Histórico 2018–2024" m={a.development} compare={report.benchmark?.development} />
        <p className="ao-fineprint">O histórico é descritivo: as regras foram escolhidas por quem já conhecia o passado. Só o paper conta como evidência nova. Comparação: segurar BTC no mesmo período.</p>
      </>}
      {tab === 'trades' && (a.paperTrades.length === 0
        ? <div className="ao-empty-small"><strong>Nenhuma operação no paper ainda.</strong><p>{act === 'watching' ? `Em caixa. ${firstSentence(a.entry)} para entrar.` : 'A primeira operação aparece depois do primeiro fechamento do paper.'}</p></div>
        : <ol className="ao-trades">{[...a.paperTrades].reverse().map(t => <li key={`${t.asset}${t.entryDate}`}>
          <div><strong>{coin(t.asset)}</strong><span className={toneOf(t.netReturnPct)}>{t.exitDate ? signed(t.netReturnPct, 2) : 'aberta'}</span></div>
          <small>{date(t.entryDate)} → {t.exitDate ? date(t.exitDate) : 'hoje'} · {t.days} dia(s) · {n(t.entryPrice)}{t.exitPrice ? ` → ${n(t.exitPrice)}` : ''}</small>
          <p>{t.entryReason}{t.exitReason ? ` → ${t.exitReason}` : ''}</p>
        </li>)}</ol>)}
    </div>
    <Link className="ao-link" to="/trading/agents">Ver relatório completo dos agentes →</Link>
  </aside>;
}

function Row({ label, value, sub }: { label: string; value: React.ReactNode; sub?: string }) {
  return <div className="ao-row"><span>{label}</span><strong>{value}</strong>{sub && <small>{sub}</small>}</div>;
}

function MetricBlock({ title, m, compare, empty }: { title: string; m: Metrics | null; compare?: Metrics | null; empty?: string }) {
  if (!m) return <div className="ao-metric"><h3>{title}</h3><p className="ao-fineprint">{empty ?? 'Sem dados.'}</p></div>;
  const width = (v: number) => `${Math.min(100, Math.abs(v) / Math.max(Math.abs(m.returnPct), Math.abs(compare?.returnPct ?? 0), 1) * 100)}%`;
  return <div className="ao-metric"><h3>{title} <small>{date(m.from)} a {date(m.to)}</small></h3>
    <div className="ao-bars">
      <div><span>Agente</span><b className={m.returnPct >= 0 ? 'up' : 'down'} style={{ width: width(m.returnPct) }} /><em className={toneOf(m.returnPct)}>{signed(m.returnPct, 1)}</em></div>
      {compare && <div><span>Segurar BTC</span><b className="ref" style={{ width: width(compare.returnPct) }} /><em className={toneOf(compare.returnPct)}>{signed(compare.returnPct, 1)}</em></div>}
    </div>
    <dl><div><dt>Sharpe</dt><dd>{n(m.sharpe)}</dd></div><div><dt>Queda máx.</dt><dd>{n(m.maxDrawdownPct, 1)}%</dd></div><div><dt>Operações</dt><dd>{m.trades}</dd></div><div><dt>Acerto</dt><dd>{m.winRatePct == null ? '—' : `${n(m.winRatePct, 0)}%`}</dd></div><div><dt>Tempo posicionado</dt><dd>{n(m.exposurePct, 0)}%</dd></div><div><dt>Custos</dt><dd>{n(m.costsPaid, 0)} USDT</dd></div></dl>
  </div>;
}
