export interface TradeSetup { agentId: string; candidateAction: string; reasonCode: string; buyWhen: string; sellWhen: string; invalidation: string }
export interface CriterionAssessment { action: string; newsEffect: string; memoryEffect: string; reasonCode: string }
export interface CriterionUse { agentId: string; assessment: CriterionAssessment }
export const criterionReason = (code: string) => ({
  NoTechnicalTrigger: 'Sem gatilho técnico neste fechamento', TechnicalUnavailable: 'Indicadores indisponíveis ou janela inválida',
  NoEligibleSetup: 'Nenhum especialista apresentou uma proposta elegível', ConflictingSetups: 'Propostas opostas para a mesma carteira',
  OperationalRisk: 'Dados operacionais ou conciliação exigem revisão', RiskVeto: 'Revisor de risco vetou a operação',
  NoRelevantNews: 'Sem notícia pertinente de Bitcoin disponível', MemoryUnavailable: 'Sem memória própria anterior disponível',
  NewsConflict: 'Notícia citada contraria a proposta', AdverseReviewedMemory: 'Caso citado tem resultado direcional revisado incompatível',
  CriteriaMet: 'Critérios atendidos, sujeito ao motor e ao risco', RiskAllowed: 'Permite experimento paper, sujeito aos limites',
  TechnicalTrigger: 'Há um gatilho técnico a avaliar' }[code] ?? code);
const name = (id: string) => ({ nova: 'Nova', lyra: 'Lyra', orion: 'Orion', aegis: 'Aegis' }[id] ?? id);
const action = (value: string) => ({ BUY: 'comprar', SELL: 'vender', HOLD: 'aguardar' }[value] ?? value);
const effect = (value: string) => ({ Supports: 'compatível com a proposta', Neutral: 'neutra, sem oposição identificada', Conflicts: 'conflito identificado',
  Unavailable: 'indisponível', Considered: 'caso anterior considerado', AdverseReviewed: 'caso revisado incompatível' }[value] ?? value);
export default function TradingCriteriaPanel({ setups, reviews, role }: { setups?: TradeSetup[] | null; reviews?: CriterionUse[] | null; role?: string }) {
  if (!setups?.length) return null;
  return <section aria-label="Critérios de compra venda e espera"><h3>Quando comprar, vender ou aguardar</h3>
    {setups.filter(s => !role || s.agentId === role || ['orion', 'aegis'].includes(role)).map(s => <article className="ai-evidence-item" key={s.agentId}>
      <h4>{name(s.agentId)} · gatilho técnico: {action(s.candidateAction)}</h4><p>{criterionReason(s.reasonCode)}</p>
      <p><strong>Compra:</strong> {s.buyWhen}</p><p><strong>Venda:</strong> {s.sellWhen}</p><p><strong>Invalidação:</strong> {s.invalidation}</p>
    </article>)}
    {!!reviews?.length && <><h4>Avaliações registradas</h4>{reviews.filter(r => !role || r.agentId === role).map((r, i) => <article className="ai-evidence-item" key={`${r.agentId}-${i}`}>
      <strong>{name(r.agentId)} · {criterionReason(r.assessment.reasonCode)}</strong><p>{r.agentId !== 'aegis' && `Parecer: ${action(r.assessment.action)}. `}Notícia: {effect(r.assessment.newsEffect)}. Memória: {effect(r.assessment.memoryEffect)}.</p>
    </article>)}</>}
    <p>Um gatilho é candidato à avaliação. A proposta exige notícia de Bitcoin citada, memória própria, revisão de risco e limites do motor. Notícia neutra e memória pendente não são vetos automáticos. São critérios experimentais; não comprovam rentabilidade.</p>
  </section>;
}
