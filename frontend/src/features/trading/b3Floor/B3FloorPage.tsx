import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, NavLink } from 'react-router-dom';
import { apiClient } from '@/lib/apiClient';
import RobotPortrait from '../office3d/RobotPortrait';
import { CUT, brl, nextStep, sideLabel, signedBrl, statusOf, summarize, type B3Agent, type B3Contract, type B3FloorReport, type B3Metrics } from './model';
import '../agentOffice/agent-office.css';
import './b3-floor.css';

const COLORS: Record<string, string> = { 'orb-win': '#f2b35b', 'orb-wdo': '#5fc48a', 'setup-1': '#9fb2c2', 'setup-2': '#9fb2c2', 'setup-3': '#9fb2c2' };
const date = (iso: string | null | undefined) => iso ? new Date(`${iso.slice(0, 10)}T00:00:00Z`).toLocaleDateString('pt-BR', { timeZone: 'UTC' }) : '—';
const num = (v: number | null | undefined, d = 2) => v == null ? '—' : v.toLocaleString('pt-BR', { minimumFractionDigits: d, maximumFractionDigits: d });
const tone = (v: number | null | undefined) => v == null || v === 0 ? '' : v > 0 ? 'ao-up' : 'ao-down';

export default function B3FloorPage() {
  const query = useQuery({ queryKey: ['b3-floor'], queryFn: async () => (await apiClient.get<B3FloorReport>('/trading/floors/b3')).data, refetchInterval: 60_000 });
  const [selected, setSelected] = useState<string | null>(null);
  const data = query.data;
  const summary = useMemo(() => data ? summarize(data) : null, [data]);
  const agent = data?.agents.find(a => a.id === selected) ?? null;

  return <div className="ao-app">
    <header className="ao-topbar">
      <Link to="/trading/office" className="ao-brand"><span className="ao-logo" aria-hidden>◆</span>CriptoDash <small>Escritório</small></Link>
      <nav aria-label="Andares e áreas">
        <NavLink to="/trading/office" end>Andar Cripto</NavLink>
        <NavLink to="/trading/office/b3">Andar B3</NavLink>
        <NavLink to="/trading/agents">Relatório dos agentes</NavLink>
        <NavLink to="/trading/research">Pesquisa</NavLink>
      </nav>
      <div className="ao-topbar-right">
        <span className="ao-chip ao-chip-paper" title="O andar B3 não envia ordem a nenhuma corretora."><i />Modo paper · dinheiro real bloqueado</span>
      </div>
    </header>

    <section className="b3-hero">
      <div><span>Andar B3 · mini índice e mini dólar</span><h1>Laboratório em paper</h1>
        <p>Um agente de controle por contrato e três vagas para os setups do trader. Nenhum setup entra sem regra fixa e teste com período lacrado.</p></div>
      {data && summary && <div className={`b3-next ao-tone-${statusOf(data.state).tone}`}><span>{statusOf(data.state).label}</span><strong>Próximo passo</strong><p>{nextStep(data, summary)}</p></div>}
    </section>

    <section className="ao-kpis" aria-label="Resumo do andar">
      <Kpi label="Dados do MT5" value={summary ? `${summary.dataReady} de ${summary.contracts} contratos` : '—'} hint="Barras de 1 minuto gravadas pelo coletor." />
      <Kpi label="Controles rodando" value={summary ? `${summary.running} de ${summary.controls}` : '—'} hint="Rompimento da faixa de abertura, 1 contrato." />
      <Kpi label="Vagas para setups" value={summary ? String(summary.openSlots) : '—'} hint="Aguardando regra escrita do trader." />
      <Kpi label="Resultado paper" value={summary?.paperNetBrl == null ? '—' : signedBrl(summary.paperNetBrl)} hint={data ? `Desde ${date(data.paperStart)}, líquido de custos, antes do IR` : ''} />
      <Kpi label="Período lacrado" value={data ? `${date(data.holdoutFrom)} a ${date(data.holdoutTo)}` : '—'} hint="Não é exibido: reservado para 1 teste pré-registrado." />
    </section>

    <main className={`ao-main ${agent ? 'has-inspector' : ''}`}>
      <section className="ao-stage b3-stage" aria-label="Andar B3">
        {query.isLoading && <div className="ao-empty" role="status"><div className="ao-spinner" />Abrindo o andar B3…</div>}
        {query.isError && <div className="ao-empty" role="alert"><strong>Não foi possível consultar o andar B3.</strong><p>Nenhuma posição foi alterada.</p><button className="ao-btn" onClick={() => query.refetch()}>Tentar novamente</button></div>}
        {data?.message && <div className="ao-banner ao-banner-warn" role="alert">{data.message}</div>}
        {data && <>
          <h2 className="b3-title">Contratos</h2>
          <div className="b3-contracts">{data.contracts.map(c => <ContractCard key={c.symbol} c={c} slippage={data.slippageTicks} />)}</div>
          <h2 className="b3-title">Agentes</h2>
          <div className="ao-cards">{data.agents.map(a => <AgentCard key={a.id} a={a} selected={a.id === selected} onSelect={() => setSelected(a.id === selected ? null : a.id)} />)}</div>
          <ul className="b3-notes">{data.notes.map(n => <li key={n}>{n}</li>)}</ul>
        </>}
      </section>
      {agent && data && <Inspector a={agent} r={data} onClose={() => setSelected(null)} />}
    </main>
    {data && <footer className="ao-footer"><span>{data.version} · capital de referência {brl(data.capitalBrl, 0)} · dólar {num(data.usdBrl)}</span><span>Nenhum agente usa IA ou notícia para decidir</span></footer>}
  </div>;
}

function Kpi({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return <div className="ao-kpi"><span>{label}</span><strong>{value}</strong>{hint && <small>{hint}</small>}</div>;
}

function ContractCard({ c, slippage }: { c: B3Contract; slippage: number }) {
  return <article className="b3-contract">
    <header><strong>{c.symbol}</strong><span>{c.name}</span><em className={`ao-pill ao-tone-${c.data.available ? 'positive' : 'waiting'}`}>{c.data.available ? 'Com dados' : 'Sem dados'}</em></header>
    <dl>
      <div><dt>Contrato vigente</dt><dd>{c.currentCode}</dd></div>
      <div><dt>Vencimento</dt><dd>{date(c.expiry)}</dd></div>
      <div><dt>Rolar até</dt><dd>{date(c.rollBy)}</dd></div>
      <div><dt>Ponto / tick</dt><dd>{brl(c.pointValueBrl)} / {num(c.tickPoints, c.tickPoints % 1 ? 1 : 0)} pt</dd></div>
      <div><dt>Ida e volta</dt><dd>{brl(c.roundTripBrl)} ({num(c.roundTripPoints, 1)} pts)</dd></div>
      <div><dt>Barras de 1 min</dt><dd>{c.data.bars.toLocaleString('pt-BR')}</dd></div>
    </dl>
    <small>{c.data.available ? `${c.data.from} a ${c.data.to} · ${c.data.source}` : c.data.source} · custo com {num(slippage, 0)} tick(s) de slippage por lado · {c.expiryRule}</small>
  </article>;
}

function AgentCard({ a, selected, onSelect }: { a: B3Agent; selected: boolean; onSelect: () => void }) {
  const s = statusOf(a.status); const color = COLORS[a.id] ?? '#9fb2c2';
  return <button className={`ao-card ${selected ? 'is-selected' : ''} ${a.role === 'Vaga' ? 'b3-slot' : ''}`} onClick={onSelect} style={{ ['--agent' as string]: color }}>
    <div className="ao-card-head"><RobotPortrait color={color} size={46} /><span><strong>{a.agent}</strong><small>{a.name}</small></span><em className={`ao-pill ao-tone-${s.tone}`}>{s.label}</em></div>
    <div className="ao-card-doing"><span>{a.role === 'Vaga' ? 'Esperando' : 'Regra'}</span><p>{a.entry.split('. ')[0]}</p></div>
    <dl className="ao-card-stats">
      <div><dt>Contrato</dt><dd>{a.symbol}</dd></div>
      <div><dt>Paper</dt><dd className={tone(a.paper?.netBrl)}>{a.paper ? signedBrl(a.paper.netBrl) : '—'}</dd></div>
      <div><dt>Até 2024</dt><dd className={tone(a.development?.netBrl)}>{a.development ? signedBrl(a.development.netBrl, 0) : '—'}</dd></div>
    </dl>
  </button>;
}

function Inspector({ a, r, onClose }: { a: B3Agent; r: B3FloorReport; onClose: () => void }) {
  const s = statusOf(a.status); const cut = CUT[a.cutStatus] ?? { label: a.cutStatus, tone: 'neutral' };
  return <aside className="ao-inspector" aria-label={`Detalhes de ${a.agent}`} style={{ ['--agent' as string]: COLORS[a.id] ?? '#9fb2c2' }}>
    <header><RobotPortrait color={COLORS[a.id] ?? '#9fb2c2'} size={58} /><div><h2>{a.agent}</h2><p>{a.name}</p><span>{a.role} · {a.symbol}</span></div>
      <button className="ao-icon-btn" onClick={onClose} aria-label="Fechar detalhes">×</button></header>
    <div className={`ao-status-card ao-tone-${s.tone}`}><span>Status</span><strong>{s.label}</strong><p>{s.help}</p></div>
    <div className="ao-tab-body">
      <div className="ao-rule"><span>Entra quando</span><p>{a.entry}</p></div>
      <div className="ao-rule"><span>Sai quando</span><p>{a.exit}</p></div>
      {a.role === 'Controle' && <>
        <Metric title="Paper (evidência nova)" m={a.paper} empty={`Começa em ${date(r.paperStart)}.`} />
        <Metric title="Histórico até 2024" m={a.development} empty="Sem barras antes do período lacrado." />
        <div className="ao-row"><span>Regra de corte</span><strong><span className={`ao-pill ao-tone-${cut.tone}`}>{cut.label}</span></strong><small>Após 90 pregões de paper, resultado e Sharpe negativos = desligar.</small></div>
        {a.recentTrades.length > 0 && <ol className="ao-trades">{[...a.recentTrades].reverse().map(t => <li key={t.date}>
          <div><strong>{date(t.date)} · {t.code}</strong><span className={tone(t.netBrl)}>{signedBrl(t.netBrl)}</span></div>
          <small>{sideLabel(t.side)} {t.entryTime} a {num(t.entry, t.entry % 1 ? 1 : 0)} → {t.exitTime} a {num(t.exit, t.exit % 1 ? 1 : 0)} · {t.exitReason}</small>
        </li>)}</ol>}
      </>}
      {a.role === 'Vaga' && <div className="ao-callout"><strong>Como esta vaga é preenchida</strong><p>O trader descreve o setup (horário, gatilho, stop, alvo, saída por tempo, contratos). A regra é pré-registrada, testada com dados do MT5 até 2024 e no período lacrado uma única vez. Só então vira agente em paper.</p></div>}
    </div>
  </aside>;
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
      <div><dt>Sharpe</dt><dd>{num(m.sharpe)}</dd></div>
      <div><dt>Queda máx.</dt><dd>{brl(m.maxDrawdownBrl)}</dd></div>
    </dl></div>;
}
