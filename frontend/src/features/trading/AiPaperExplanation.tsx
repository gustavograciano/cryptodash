import TradingCriteriaPanel, { type TradeSetup, type CriterionUse } from './TradingCriteriaPanel';
import TechnicalPanel, { type TechnicalSnapshot } from './TechnicalPanel';
import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { apiClient } from '@/lib/apiClient';

type Analysis = { hypothesis: string; uncertainty: string; nextLesson: string; direction: string };
type News = { sourceId: string; title: string; url: string; publishedAt: number; kind?: string; topics?: string[] };
interface Explanation {
  tradeSetups?: TradeSetup[] | null; criterionReviews?: CriterionUse[] | null; criterionReason?: string | null;
  technical?: TechnicalSnapshot | null; technicalCited?: { agentId: string; evidenceId: string; kind: string }[];
  recordedState: string; reviewState: string; action: string; riskStance: string; finalAnalysis: Analysis | null;
  finalEvidenceIds: string[]; finalMemoryIds: string[]; auditWarnings: string[];
  newsCited: (News & { agentId: string; quote: string })[];
  memoriesCited: { agentId: string; case: { id: string; createdAt: number; state: string; analysis: Analysis; reviewNote: string; marketReturnPct: number | null } }[];
  availableNews: News[]; sources: { id: string; name: string; state: string; availableItems: number }[];
}
const agent = (id: string) => ({ orion: 'Orion', aegis: 'Aegis', macro: 'Ceres', nomos: 'Nomos', bit: 'Satoshi', relay: 'Relay', nova: 'Nova', lyra: 'Lyra' }[id] ?? id);
const state = (value: string) => ({ Completed: 'concluída', NeedsReview: 'exige revisão', Running: 'em andamento', Failed: 'falhou', BudgetExhausted: 'orçamento esgotado' }[value] ?? value);
const date = (at: number) => new Date(at).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo' });
export default function AiPaperExplanation({ walletId, runId, apiBase = '' }: { walletId: string; runId: string; apiBase?: string }) {
  const [open, setOpen] = useState(false);
  const query = useQuery({ queryKey: ['ai-paper-explanation', apiBase, walletId, runId], enabled: open,
    queryFn: async () => (await apiClient.get<Explanation>(`${apiBase}/trading/ai-paper/${walletId}/decisions/${runId}`)).data });
  const data = query.data;
  return <div className="ai-explanation"><button className="ai-evidence-toggle" aria-expanded={open} onClick={() => setOpen(!open)}>{open ? 'Fechar evidências' : 'Ver notícias, memória e motivo'}</button>
    {open && <div>{query.isPending ? <p role="status">Lendo o registro da reunião…</p> : query.isError ? <p role="alert">Não foi possível consultar as evidências desta reunião.</p> : data && <>
      <h3>Decisão e revisão</h3><p>Proposta: <strong>{({ HOLD: 'aguardar', BUY: 'comprar', SELL: 'vender' } as Record<string, string>)[data.action] ?? data.action}</strong>. Aegis: <strong>{data.riskStance === 'Veto' ? 'veto à operação' : 'permite experimento, sujeito aos limites'}</strong>.</p>
      {data.criterionReason && <p><strong>Motivo verificável dos critérios:</strong> {data.criterionReason}</p>}
      {data.finalAnalysis && (data.criterionReason ? <details><summary>Interpretação livre da IA — não verificada</summary><p>{data.finalAnalysis.hypothesis}</p><p><strong>Incerteza declarada:</strong> {data.finalAnalysis.uncertainty}</p></details> : <><p><strong>Hipótese do analista — não verificada:</strong> {data.finalAnalysis.hypothesis}</p><p><strong>Incerteza declarada:</strong> {data.finalAnalysis.uncertainty}</p></>)}
      <p>Referências explícitas de Orion na análise final: {data.finalEvidenceIds.length} notícias e {data.finalMemoryIds.length} memórias. Os itens abaixo foram citados pela equipe; estarem no contexto não comprova que cada agente os utilizou.</p>
      {data.auditWarnings.length > 0 && <section className="ai-explanation-audit" aria-label="Alertas da auditoria"><h3>O que a auditoria encontrou</h3><ul>{data.auditWarnings.map(w => <li key={w}>{w}</li>)}</ul><p>Histórico preservado. Registro original: {state(data.recordedState)}; revisão atual: {state(data.reviewState)}. A validação de formato e citação não certifica a interpretação econômica da IA.</p></section>}
      <TechnicalPanel snapshot={data.technical} />
      <TradingCriteriaPanel setups={data.tradeSetups} reviews={data.criterionReviews} />
      <p>Indicadores citados pela equipe: {data.technicalCited?.length ? data.technicalCited.map(c => `${agent(c.agentId)} · ${c.kind === 'Bands' ? 'bandas' : c.kind}`).join('; ') : 'nenhuma referência explícita'}. O snapshot acima é o recebido naquela reunião.</p>
      <h3>Notícias efetivamente citadas</h3>{data.newsCited.length === 0 ? <p>Nenhuma notícia foi citada explicitamente nesta reunião.</p> : data.newsCited.map((n, i) => <article className="ai-evidence-item" key={`${n.agentId}-${i}`}><strong>{agent(n.agentId)} · {n.sourceId} · {n.kind === 'Editorial' ? 'relato jornalístico' : 'fonte institucional'}</strong><p><a href={n.url} target="_blank" rel="noopener noreferrer">{n.title}</a></p><small>Publicado em {date(n.publishedAt)}</small><blockquote>{n.quote}</blockquote></article>)}
      <h3>Memórias efetivamente citadas</h3>{data.memoriesCited.length === 0 ? <p>Nenhum caso anterior foi citado explicitamente.</p> : data.memoriesCited.map(m => <article className="ai-evidence-item" key={`${m.agentId}-${m.case.id}`}><strong>{agent(m.agentId)} · caso de {date(m.case.createdAt)}</strong><p>{m.case.analysis.hypothesis}</p><p><strong>{m.case.state === 'Reviewed' ? 'Resultado observado revisado' : 'Sem resultado prospectivo revisado'}</strong> · {m.case.reviewNote}</p><small>Caso {m.case.id}. Hipótese histórica; não é prova de acerto, causalidade ou aprendizado com lucro.</small></article>)}
      <details><summary>Outros itens disponíveis no contexto e cobertura das fontes</summary><p>Lista recebida pelos agentes. Não equivale a referências usadas na decisão.</p><ul>{data.availableNews.map((n, i) => <li key={`${n.url}-${i}`}><a href={n.url} target="_blank" rel="noopener noreferrer">{n.title}</a> · {date(n.publishedAt)}</li>)}</ul><ul>{data.sources.map(s => <li key={s.id}>{s.name}: {s.state === 'Ready' ? 'consulta respondeu' : s.state}; {s.availableItems} itens disponíveis na janela.</li>)}</ul></details>
    </>}</div>}
  </div>;
}
