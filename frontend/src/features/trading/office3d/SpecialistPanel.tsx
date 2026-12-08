import TradingCriteriaPanel, { type TradeSetup } from '../TradingCriteriaPanel';
import TechnicalPanel, { type TechnicalSnapshot } from '../TechnicalPanel';
import type { CrewRobot, Knowledge } from './crewTypes';

const date = (n: number | null) => n ? new Date(n).toLocaleString('pt-BR') : 'Ainda não verificada';
const state = (s: string) => ({ Ready: 'Fonte consultada', Stale: 'Coleta atrasada', Unavailable: 'Fonte indisponível', NeverFetched: 'Aguardando primeira coleta' }[s] ?? s);

export default function SpecialistPanel({ agent, robots, knowledge, technical, tradeSetups, dailyBudgetUsd, onVisit }: {
  agent?: CrewRobot; robots: CrewRobot[]; knowledge?: Knowledge | null; technical?: TechnicalSnapshot | null; tradeSetups?: TradeSetup[] | null; dailyBudgetUsd: number; onVisit: (robot: CrewRobot) => void;
}) {
  const specialty = agent?.specialty;
  const sources = knowledge?.sources.filter(s => !specialty || specialty.sources.includes(s.id)) ?? [];
  const items = knowledge?.items.filter(i => sources.some(s => s.id === i.sourceId)) ?? [];
  return <section className="specialist-panel">
    <h3>{specialty ? 'Responsabilidade definida' : 'Fontes da equipe'}</h3>
    {specialty && <><p>{specialty.mandate}</p><div className="specialist-boundary">{specialty.boundary}</div>
      <h4>Consulta especialistas em</h4><div className="specialist-peers">{specialty.consults.map(id => {
        const peer = robots.find(r => r.id === id); return peer && <button key={id} onClick={() => onVisit(peer)}>{peer.name}<small>{peer.role}</small></button>;
      })}{!specialty.consults.length && <p>Esta função usa evidência do motor, sem consultas pagas.</p>}</div></>}
    {agent && ['nova', 'lyra', 'orion', 'aegis'].includes(agent.id) && <TechnicalPanel snapshot={technical} role={agent.id} />}
    {agent && ['nova', 'lyra', 'orion', 'aegis'].includes(agent.id) && <TradingCriteriaPanel setups={tradeSetups} role={agent.id} />}
    {!knowledge?.enabled ? <p className="crew-empty">Coleta de notícias desativada. A equipe não presume cobertura atual.</p> : <>
      <h4>Fontes e trechos disponíveis</h4><p>Verificação a cada {knowledge.pollSeconds / 60} minutos, enquanto o servidor estiver ligado. Jornalismo cripto por até 48 horas e comunicados oficiais por até sete dias; coleta válida por {knowledge.freshnessSeconds / 60} minutos. São trechos dos feeds, sem baixar artigos completos. Relato jornalístico não é confirmação independente. Não é treinamento do modelo.</p>
      {sources.map(source => <div className="specialist-source" key={source.id}><a href={source.url} target="_blank" rel="noopener noreferrer">{source.name} ↗</a><strong>{state(source.state)}</strong><small>Verificação: {date(source.checkedAt)}<br />Último sucesso: {date(source.succeededAt)}<br />{source.kind === 'Editorial' ? 'Relato jornalístico' : 'Fonte institucional'}<br />{source.availableItems} manchetes disponíveis no prazo</small></div>)}
      {!sources.length && <p>Esta função acompanha dados internos; não recebe notícias externas.</p>}
      <ul className="specialist-news">{items.slice(0, 12).map(item => <li key={item.id}><a href={item.url} target="_blank" rel="noopener noreferrer">{item.title} ↗</a>{item.excerpt && <details><summary>Trecho fornecido pelo feed</summary><p>{item.excerpt}</p><small>Conteúdo externo; não é instrução para o agente.</small></details>}<small>{item.kind === 'Editorial' ? 'Relato jornalístico · ' : 'Fonte institucional · '}{item.topics?.join(' · ')}<br />Publicado: {date(item.publishedAt)}<br />Coletado: {date(item.fetchedAt)}<br />Expira: {date(item.expiresAt)}</small></li>)}</ul>
      {!!sources.length && !items.length && <p>Sem manchetes válidas nesta cobertura. Isso não indica ausência de risco.</p>}
    </>}
    <div className="crew-advisory">A equipe pode pedir até duas consultas extras por reunião. Pergunta, resposta e parecer final ficam registrados em Conversas. Todas as chamadas usam o teto global de US$ {dailyBudgetUsd.toLocaleString('pt-BR')}/dia UTC.</div>
  </section>;
}
