import { lazy, Suspense, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '@/lib/apiClient';
import { useAuthStore } from '@/stores/authStore';
import { WorkspaceHeader, stateLabel } from '../WorkspaceHeader';
import type { OfficeSnapshot } from '../researchTypes';
import type { CrewSnapshot, CrewTurn, OfficeFocus } from './crewTypes';
import RobotPortrait from './RobotPortrait';
import WalletDeskPanel from './WalletDeskPanel';
import SpecialistPanel from './SpecialistPanel';
import LearningPanel, { AnalysisView } from './LearningPanel';
import { agentPage, floorCrew, floorPages, visibleCrew } from './deskLayout';
import '../workspace.css';
import './office.css';

const OfficeWorld = lazy(() => import('./OfficeWorld'));
const usd = (n: number) => n.toLocaleString('pt-BR', { minimumFractionDigits: 4, maximumFractionDigits: 4 });
const time = (value: number) => new Date(value).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', second: '2-digit', timeZone: 'UTC' });
const crewLabel = (state: string) => ({ Ready: 'Equipe disponível', MissingCredentials: 'Aguardando chave', Disabled: 'IA desativada', BudgetExhausted: 'Orçamento reservado', BudgetNotConfigured: 'Defina um teto', BudgetReview: 'Orçamento em revisão', Thinking: 'Analisando', Meeting: 'Em alinhamento', WaitingAnalyst: 'Aguardando analista', Observing: 'Monitorando', Running: 'Em reunião', Queued: 'Na fila', Completed: 'Concluída', Failed: 'Falha registrada', Interrupted: 'Interrompida', InvalidResponse: 'Resposta recusada', NeedsReview: 'Exige revisão', Monitoring: 'Monitorando regra', FeedBlocked: 'Aguardando feed', WaitingData: 'Aguardando dados', WaitingSignal: 'Aguardando sinal', RiskBlocked: 'Entrada recusada', Paused: 'Conta pausada' }[state] ?? stateLabel(state));

export default function OfficeExperience() {
  const [search, setSearch] = useSearchParams(); const walletId = search.get('wallet');
  const [focus, setFocus] = useState<OfficeFocus>({ floor: null, agentId: null });
  const [tab, setTab] = useState<'activity' | 'messages' | 'results' | 'limits' | 'knowledge' | 'learning'>('activity');
  const [chosenRun, setChosenRun] = useState<string | null>(null); const [replay, setReplay] = useState<number | null>(null);
  const [pages, setPages] = useState<Record<number, number>>({});
  const [drawer, setDrawer] = useState(false); const client = useQueryClient(); const token = useAuthStore(s => s.token);
  let session = 'anonymous'; try { session = JSON.parse(atob(token!.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).jti; } catch { /* Authorization remains at the API. */ }
  const office = useQuery({ queryKey: ['office', session, walletId], queryFn: async () => (await apiClient.get<OfficeSnapshot>('/trading/office', { params: walletId ? { walletId } : {} })).data, refetchInterval: 10_000 });
  const crew = useQuery({ queryKey: ['office-crew', session, walletId], queryFn: async () => (await apiClient.get<CrewSnapshot>('/trading/office/agents', { params: walletId ? { walletId } : {} })).data, refetchInterval: 2500 });
  const selectedWallet = walletId ?? office.data?.selectedWalletId;
  const meeting = useMutation({ mutationFn: async () => (await apiClient.post('/trading/office/agents/meetings', { walletId: selectedWallet })).data,
    onSuccess: result => { setChosenRun(result.id); setReplay(null); setTab('messages'); client.invalidateQueries({ queryKey: ['office-crew', session] }); } });
  const data = crew.data;
  const sceneCrew = useMemo(() => data ? { ...data, robots: visibleCrew(data.robots, pages) } : undefined, [data, pages]);
  const run = data?.runs.find(r => r.id === chosenRun) ?? data?.runs[0];
  const recorded = run?.state === 'NeedsReview' ? [] : run?.turns.filter(t => t.source === 'Anthropic' || t.source === 'AnthropicConsultation') ?? [];
  const replayTurn = replay === null ? null : recorded[replay];
  const active = replayTurn?.agentId ?? (run?.state === 'Running' ? run.activeAgentId : null);
  const agent = data?.robots.find(a => a.id === focus.agentId);
  const floor = office.data?.floors.find(f => f.number === focus.floor);
  const floorRobots = focus.floor === null ? data?.robots ?? [] : sceneCrew?.robots.filter(a => a.floor === focus.floor) ?? [];
  const pageCount = data && focus.floor !== null ? floorPages(data.robots, focus.floor) : 1;
  const page = focus.floor === null ? 0 : Math.min(pages[focus.floor] ?? 0, pageCount - 1);
  const latest = run?.state === 'NeedsReview' ? null : replayTurn ?? [...(run?.turns ?? [])].reverse().find(t => t.source === 'Anthropic' || t.source === 'AnthropicConsultation');
  const conversation = run?.turns.filter(t => !agent || !!agent.desk || t.agentId === agent.id || t.recipientId === agent.id || t.recipientId === 'equipe') ?? [];
  const busy = data?.runs.some(r => r.state === 'Queued' || r.state === 'Running');
  useEffect(() => {
    if (replay === null) return;
    const id = window.setTimeout(() => setReplay(replay + 1 < recorded.length ? replay + 1 : null), 5000);
    return () => window.clearTimeout(id);
  }, [replay, recorded.length]);
  useEffect(() => { setChosenRun(null); setReplay(null); }, [walletId]);
  function select(value: OfficeFocus) {
    const target = data?.robots.find(a => a.id === value.agentId);
    if (target) {
      setPages(previous => ({ ...previous, [target.floor]: agentPage(data!.robots, target) }));
      if (target.desk && target.walletId !== selectedWallet) setSearch({ wallet: target.walletId! });
    }
    setFocus(value); setDrawer(true); if (value.agentId || tab === 'limits' || tab === 'learning') setTab('activity');
  }
  function changeWallet(id: string) {
    const target = data?.robots.find(a => a.desk && a.walletId === id);
    setSearch(id ? { wallet: id } : {});
    if (agent?.desk && target) select({ floor: target.floor, agentId: target.id });
  }
  function changePage(next: number) {
    if (focus.floor === null) return;
    setPages(previous => ({ ...previous, [focus.floor!]: next }));
    setFocus({ floor: focus.floor, agentId: null }); setTab('activity'); setReplay(null);
  }
  function renderMessage(turn: CrewTurn) {
    const from = data?.robots.find(a => a.id === turn.agentId); const to = data?.robots.find(a => a.id === turn.recipientId);
    return <li key={turn.sequence} className={`crew-message ${turn.source.startsWith('Anthropic') ? 'from-ai' : 'from-system'}`}><div><span style={{ color: from?.color }}>{from?.name ?? turn.agentId}</span><span>para {to?.name ?? turn.recipientId}</span><time>{time(turn.createdAt)} UTC</time></div>{(turn.source === 'AnthropicRejected' || run?.state === 'NeedsReview' && turn.source.startsWith('Anthropic')) ? <details><summary>Fala da IA — revisar antes de interpretar</summary><p>{turn.text}</p>{turn.analysis && <AnalysisView analysis={turn.analysis} />}</details> : <p>{turn.text}</p>}{turn.consultationId && <small>{turn.source === 'AnthropicConsultation' ? 'Pergunta ao especialista' : 'Resposta / continuação da consulta'} · {turn.consultationId.slice(-6)}</small>}{!!turn.evidenceIds?.length && <ul className="specialist-references">{turn.evidenceIds.map(id => { const evidence = run?.knowledge?.items.find(item => item.id === id); return <li key={id}>{evidence ? <a href={evidence.url} target="_blank" rel="noopener noreferrer">{evidence.title} · {new Date(evidence.publishedAt).toLocaleString('pt-BR')}</a> : `Referência ${id}`}</li>; })}</ul>}{turn.analysis && turn.source === 'Anthropic' && run?.state !== 'NeedsReview' && <AnalysisView analysis={turn.analysis} />}{turn.paperProposal && <p className="crew-advisory">Proposta paper: {({ HOLD: 'aguardar', BUY: 'comprar', SELL: 'vender' } as Record<string, string>)[turn.paperProposal.action] ?? turn.paperProposal.action}. Revisão: {turn.paperProposal.riskStance === 'AllowPaperExperiment' ? 'experimento permitido, sujeito ao motor' : 'sem liberação de risco'}. Referências: {turn.paperProposal.evidenceIds.length} notícias e {turn.paperProposal.memoryIds.length} memórias. Confira a aplicação na página Paper IA.</p>}<small>{turn.source.startsWith('Anthropic') ? `Registro consultivo · Anthropic · ${turn.inputTokens + turn.outputTokens} tokens · US$ ${usd(turn.costUsd)}` : 'Evento registrado pelo sistema'}</small></li>;
  }
  return <div className="office-experience"><WorkspaceHeader />
    <main className={`world-layout ${drawer ? 'drawer-open' : ''}`}>
      <section className="world-stage" aria-label="Explorar escritório 3D">
        {office.data && data && sceneCrew ? <Suspense fallback={<div className="world-loading" role="status">Preparando o prédio 3D…</div>}><OfficeWorld floors={office.data.floors} crew={sceneCrew} focus={focus} actingAgent={active} onSelect={select} /></Suspense> : <div className="world-loading" role="status">{office.error || crew.error ? 'Não foi possível abrir o escritório.' : 'Abrindo o escritório e consultando a equipe…'}{(office.error || crew.error) && <button onClick={() => { office.refetch(); crew.refetch(); }}>Tentar novamente</button>}</div>}
        <div className="world-location"><div><button onClick={() => select({ floor: null, agentId: null })} aria-current={focus.floor === null ? 'location' : undefined}>Prédio</button>{floor && <><span>/</span><button onClick={() => select({ floor: floor.number, agentId: null })}>{String(floor.number).padStart(2, '0')} · {floor.name}</button></>}{agent && <><span>/</span><strong>{agent.name}</strong></>}</div><h1>{agent ? `Na mesa de ${agent.name}` : floor ? floor.name : 'Escritório CriptoDash'}</h1><p>{agent ? agent.role : floor ? 'Selecione um robô ou uma mesa para inspecionar.' : 'Entre em um andar. Conheça a equipe por dentro.'}</p></div>
        <div className="world-environment"><span className={data?.state === 'Ready' ? 'online' : ''} />{data ? busy ? 'Equipe em reunião' : crewLabel(data.state) : 'Consultando'}<span className="world-virtual-mark">Saldo virtual</span></div>
        {latest && focus.floor !== null && <button className="world-speech" onClick={() => { const sender = data?.robots.find(a => a.id === latest.agentId); if (sender) select({ floor: sender.floor, agentId: sender.id }); setTab('messages'); }}><RobotPortrait color={data?.robots.find(a => a.id === latest.agentId)?.color ?? '#c4b282'} size={38} /><span><small>{replayTurn ? 'Reprodução registrada' : 'Última fala da equipe'} · {data?.robots.find(a => a.id === latest.agentId)?.name}</small><span>{latest.text}</span></span></button>}
        <div className="world-hints">{focus.floor === null ? 'Clique em um andar para entrar' : 'Clique em um robô ou em sua mesa'}<span>Arraste para girar · role para aproximar</span></div>
        <button className="world-mobile-drawer" onClick={() => setDrawer(!drawer)} aria-expanded={drawer}>{drawer ? 'Ver o ambiente' : 'Equipe e atividades'}</button>
      </section>
      <aside className="crew-sidebar" aria-label="Equipe e evidências">
        <div className="crew-location-selects"><label htmlFor="world-floor">Andar<select id="world-floor" value={focus.floor ?? ''} onChange={e => select({ floor: e.target.value ? Number(e.target.value) : null, agentId: null })}><option value="">Visão do prédio</option>{office.data?.floors.map(f => <option key={f.number} value={f.number}>{String(f.number).padStart(2, '0')} · {f.name}</option>)}</select></label><label htmlFor="world-wallet">Carteira acompanhada<select id="world-wallet" value={selectedWallet ?? ''} onChange={e => changeWallet(e.target.value)}>{!office.data?.wallets.length && <option value="">Sem carteira</option>}{office.data?.wallets.map(w => <option key={w.walletId} value={w.walletId}>{w.environment} / {w.strategyVersion} · {w.walletId.slice(0, 8)}</option>)}</select></label></div>
        {data && <section className="crew-budget"><div><span>Orçamento dos agentes</span><strong>US$ {data.dailyBudgetUsd.toFixed(2)} / dia UTC</strong></div><meter min="0" max={Math.max(1, data.dailyBudgetUsd)} value={Math.min(data.dailyBudgetUsd, data.spentUsd + data.reservedUsd)} aria-label="Orçamento consumido e reservado" /><p>US$ {usd(data.spentUsd)} usados <span>US$ {usd(data.reservedUsd)} reservados</span></p><small>{data.calls} solicitações hoje · Claude Haiku 4.5</small></section>}
        {agent ? <section className="crew-agent-heading"><RobotPortrait color={agent.color} size={64} /><div><h2>{agent.name}</h2><p>{agent.role}</p><span>{agent.desk ? 'Robô da carteira · motor' : agent.kind === 'Anthropic' ? 'Consultoria compartilhada · IA' : 'Agente do motor'}</span></div><button onClick={() => select({ floor: agent.floor, agentId: null })} aria-label="Voltar ao andar">×</button></section> : <section className="crew-floor-intro"><h2>{floor ? `${String(floor.number).padStart(2, '0')} · ${floor.name}` : 'Uma equipe, funções distintas'}</h2><p>{floor?.function ?? 'Cada robô tem uma responsabilidade. As mesas de estratégia são geradas pelas carteiras. Abra um robô para conferir seu estado e resultado.'}</p></section>}
        {data && focus.floor !== null && <div className="crew-desk-pages"><span>{floorCrew(data.robots, focus.floor).length} robôs · {data.robots.filter(a => a.floor === focus.floor && a.desk).length} carteiras</span>{pageCount > 1 && <nav aria-label="Páginas de mesas"><button disabled={page === 0} onClick={() => changePage(page - 1)}>Anterior</button><span>{page + 1} / {pageCount}</span><button disabled={page + 1 === pageCount} onClick={() => changePage(page + 1)}>Próxima</button></nav>}</div>}
        {!agent && (focus.floor === 11 || focus.floor === 12) && <Link className="crew-follow" to="/trading/lab">Adicionar carteira de replay</Link>}
        {!agent && <div className="crew-roster">{floorRobots.map(a => <button key={a.id} onClick={() => select({ floor: a.floor, agentId: a.id })}><RobotPortrait color={a.color} /><span><strong>{a.name}</strong><small>{a.role}</small></span><span className={`crew-status ${a.state === 'Thinking' ? 'thinking' : ''}`}>{crewLabel(a.state)}</span></button>)}{!floorRobots.length && <p className="crew-empty">{focus.floor === 16 ? 'Terraço de convivência. A operação fica nas mesas dos andares abaixo.' : 'Nenhum robô atribuído a este andar.'}</p>}</div>}
        {floor && !agent && <div className="crew-floor-evidence"><span>{stateLabel(floor.state)}</span><p>{floor.summary}</p><Link to={floor.route}>{floor.actionLabel}</Link></div>}
        <nav className="crew-tabs" aria-label="Informações da mesa">{agent?.kind === 'Anthropic' && <button aria-pressed={tab === 'learning'} onClick={() => setTab('learning')}>Conhecimento</button>}<button aria-pressed={tab === 'knowledge'} onClick={() => setTab('knowledge')}>Especialidade</button><button aria-pressed={tab === 'activity'} onClick={() => setTab('activity')}>Atividade</button><button aria-pressed={tab === 'messages'} onClick={() => setTab('messages')}>Conversas</button><button aria-pressed={tab === 'results'} onClick={() => setTab('results')}>Resultado</button>{agent?.desk && <button aria-pressed={tab === 'limits'} onClick={() => setTab('limits')}>Limites</button>}</nav>
        <div className="crew-tab-content">{tab === 'learning' && agent?.kind === 'Anthropic' && <LearningPanel agent={agent} session={session} />}{tab === 'knowledge' && data && <SpecialistPanel agent={agent} robots={data.robots} knowledge={data.knowledge} technical={data.technical} tradeSetups={data.tradeSetups} dailyBudgetUsd={data.dailyBudgetUsd} onVisit={robot => { select({ floor: robot.floor, agentId: robot.id }); setTab('knowledge'); }} />}
          {tab === 'activity' && <><h3>{agent ? crewLabel(agent.state) : busy ? 'Reunião em andamento' : 'Aguardando o próximo alinhamento'}</h3><p className="crew-task">{agent?.task ?? data?.reason}</p>{agent?.specialty && <><p>{agent.specialty.mandate}</p><button className="crew-follow" onClick={() => setTab('knowledge')}>Ver especialidade, fontes e colegas</button></>}{agent?.desk && <div className="wallet-desk-activity"><strong>{agent.desk.environment} · {agent.desk.strategyVersion}</strong><p>Sinal: {agent.desk.signal} · Feed: {stateLabel(agent.desk.feedState)}</p><p>{agent.desk.riskReason}</p><small>Carteira {agent.desk.walletId}<br />{agent.desk.lastDecisionTime ? `Última decisão: ${new Date(agent.desk.lastDecisionTime).toLocaleString('pt-BR')}` : 'Sem decisão registrada.'}</small></div>}{active && <button className="crew-follow" onClick={() => { const actor = data?.robots.find(a => a.id === active); if (actor) select({ floor: actor.floor, agentId: actor.id }); }}>Ir à mesa de {data?.robots.find(a => a.id === active)?.name}</button>}<div className="crew-advisory">O analista coordena pareceres. Ordens e saldos continuam submetidos ao motor e aos controles de risco.</div></>}
          {tab === 'messages' && <>{agent?.desk && <p className="wallet-desk-note">Reuniões dos analistas compartilhados sobre esta carteira. O robô da carteira executa a regra pelo motor, sem chamar IA a cada movimento.</p>}<div className="crew-run-tools"><label htmlFor="crew-run">Reunião<select id="crew-run" value={run?.id ?? ''} onChange={e => { setChosenRun(e.target.value); setReplay(null); }}><option value="" disabled>Sem reunião registrada</option>{data?.runs.map(r => <option key={r.id} value={r.id}>{time(r.createdAt)} UTC · {crewLabel(r.state)}</option>)}</select></label>{recorded.length > 0 && <button onClick={() => setReplay(replay === null ? 0 : null)}>{replay === null ? 'Reproduzir movimentação' : 'Parar reprodução'}</button>}</div>{run?.state === 'NeedsReview' && <p className="crew-review-note">Esta reunião contém falas não validadas. Elas foram preservadas para auditoria e não representam estados ou ações do sistema.</p>}{conversation.length ? <ol className="crew-conversation">{conversation.map(renderMessage)}</ol> : <p className="crew-empty">Nenhuma conversa registrada {agent ? `com ${agent.name}` : 'nesta carteira'}. Convoque o analista para iniciar uma reunião com dados da carteira.</p>}{run && <small className="crew-correlation">Correlação {run.correlationId ?? 'ausente'}<br />{run.executionGate === 'ResearchRejected' ? 'Pesquisa reprovada: esta reunião não promove a regra.' : run.executionGate === 'ExperimentalPaperOnly' ? 'Mandato paper experimental; proposta sujeita ao motor. Dinheiro real desabilitado.' : 'Sem autorização de envio pela IA.'}</small>}</>}
          {tab === 'limits' && agent?.desk && <WalletDeskPanel desk={agent.desk} limits /> }
          {tab === 'results' && <>{agent?.desk ? <WalletDeskPanel desk={agent.desk} /> : agent ? <><div className="crew-desk-result"><span>{agent.metricLabel}</span><strong>{agent.metricValue}</strong><p>{agent.metricSource}</p></div><dl className="crew-agent-cost"><div><dt>Solicitações hoje</dt><dd>{agent.calls}</dd></div><div><dt>Custo registrado</dt><dd>US$ {usd(agent.costUsd)}</dd></div></dl>{agent.walletId && <Link className="crew-follow" to={`/trading?wallet=${agent.walletId}`}>Abrir carteira e execuções</Link>}</> : <><h3>Resultados com evidência</h3><p>Escolha um robô para consultar sua métrica, carteira vinculada e consumo de IA.</p><Link className="crew-follow" to="/trading/research">Abrir testes quantitativos</Link><Link className="crew-follow" to="/trading/lab">Criar carteira de replay</Link></>}</>}
        </div>
        <div className="crew-command"><button disabled={!selectedWallet || data?.state !== 'Ready' || busy || meeting.isPending} onClick={() => meeting.mutate()}>{meeting.isPending ? 'Convocando…' : busy ? 'Equipe em reunião' : 'Convocar analista'}</button><small>Consome API dentro do teto diário. Mesmo snapshot reutiliza a reunião registrada.</small>{meeting.error && <p role="alert">{(meeting.error as { response?: { data?: { error?: string } } }).response?.data?.error ?? 'Não foi possível convocar a equipe.'}</p>}</div>
      </aside>
    </main>
  </div>;
}
