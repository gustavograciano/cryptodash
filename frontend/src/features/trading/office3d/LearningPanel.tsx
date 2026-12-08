import { criterionReason } from '../TradingCriteriaPanel';
import { useQuery } from '@tanstack/react-query';
import { apiClient } from '@/lib/apiClient';
import type { CrewRobot, Analysis } from './crewTypes';

interface Memory { id: string; walletId: string; createdAt: number; symbol: string; environment: string; strategyVersion: string;
  analysis: Analysis; state: string; marketReturnPct: number | null; directionMatched: boolean | null; reviewedAt: number | null; reviewNote: string; }
const state = (s: string) => ({ Pending: 'Aguardando resultado futuro', Reviewed: 'Movimento observado', ReplayNotScored: 'Replay sem pontuação prospectiva', InsufficientData: 'Janela incompleta' }[s] ?? s);
export function AnalysisView({ analysis }: { analysis: Analysis }) {
  return <div className="agent-analysis"><strong>Interpretação da IA · hipótese não verificada</strong><p>{analysis.hypothesis}</p>
    <small>Incerteza</small><p>{analysis.uncertainty}</p><small>Ajuste proposto para próximas análises</small><p>{analysis.nextLesson}</p>
    {!!analysis.evidence.length && <><small>Trechos literais das fontes</small>{analysis.evidence.map((e, i) => <blockquote key={`${e.evidenceId}-${i}`}>{e.quote}<small>{e.url ? <a href={e.url} target="_blank" rel="noopener noreferrer">Abrir fonte ↗</a> : `Fonte ${e.evidenceId}`}{e.publishedAt ? ` · ${new Date(e.publishedAt).toLocaleString('pt-BR')}` : ''}</small></blockquote>)}</>}
    <small>{analysis.assessment && `${criterionReason(analysis.assessment.reasonCode)} · `}{analysis.direction === 'Up' ? 'Hipótese direcional: alta' : analysis.direction === 'Down' ? 'Hipótese direcional: baixa' : 'Sem hipótese direcional'} · {analysis.memoryIds.length} casos da memória considerados · {analysis.technicalIds?.length ?? 0} indicadores citados no contexto original</small>
  </div>;
}
export default function LearningPanel({ agent, session }: { agent: CrewRobot; session: string }) {
  const data = useQuery({ queryKey: ['office-memory', session, agent.id], queryFn: async () => (await apiClient.get<Memory[]>('/trading/office/agents/memory', { params: { agentId: agent.id } })).data, refetchInterval: 15_000 });
  return <section className="learning-panel"><h3>Memória de {agent.name}</h3><p>Análises próprias, fontes e revisões deste especialista entre suas carteiras. As próximas avaliações recebem casos anteriores; os pesos do modelo não são alterados.</p>
    <div className="crew-advisory">A avaliação usa o primeiro fechamento futuro e mais 24 candles horários completos. Movimento de preço não prova causalidade da notícia ou lucro da IA. Casos podem se sobrepor.</div>
    {data.error && <p role="alert">Não foi possível carregar a memória.</p>}
    {!data.data?.length && <p>{data.isPending ? 'Consultando memória…' : 'Nenhuma análise própria concluída ainda. Registros antigos de respostas padronizadas não foram convertidos em conhecimento.'}</p>}
    {data.data?.map(note => <article key={note.id} className="learning-note"><h4>{state(note.state)}</h4><small>{new Date(note.createdAt).toLocaleString('pt-BR')} · {note.environment} · {note.symbol}</small>
      <AnalysisView analysis={note.analysis} /><p className="learning-outcome">{note.reviewNote}</p>
      {note.marketReturnPct !== null && <p>Retorno observado na janela: {note.marketReturnPct.toLocaleString('pt-BR', { maximumFractionDigits: 4 })}%{note.directionMatched !== null && ` · Direção ${note.directionMatched ? 'compatível' : 'incompatível'} com a hipótese`}</p>}
      <small>Caso {note.id}</small></article>)}
  </section>;
}
