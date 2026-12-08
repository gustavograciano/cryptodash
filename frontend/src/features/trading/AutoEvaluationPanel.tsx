import { useQuery } from '@tanstack/react-query';
import { apiClient } from '@/lib/apiClient';
import TechnicalPanel, { type TechnicalSnapshot } from './TechnicalPanel';
import TradingCriteriaPanel, { type TradeSetup } from './TradingCriteriaPanel';

interface Evaluation { state: string; reason: string; interval: string; closeTime: number | null; nextCheckAt: number | null; attemptState: string | null; runId: string | null }
interface Snapshot { technical: TechnicalSnapshot | null; hourlyComparison: TechnicalSnapshot | null; autoEvaluation: Evaluation | null; tradeSetups: TradeSetup[] | null }
const label = (value: string) => ({ Eligible: 'Novo gatilho para avaliar', NoTrigger: 'Sem gatilho técnico', AlreadyEvaluated: 'Fechamento já avaliado',
  InProgress: 'Reunião em andamento', Cooldown: 'Intervalo mínimo', OperationalHold: 'Aguardando condição operacional', WaitingData: 'Aguardando candles atuais',
  Ended: 'Período encerrado', BudgetExhausted: 'Orçamento insuficiente', BudgetReview: 'Orçamento em revisão', Disabled: 'Desativado' }[value] ?? value);
export default function AutoEvaluationPanel({ walletId }: { walletId: string }) {
  const query = useQuery({ queryKey: ['paper-cadence', walletId], queryFn: async () =>
    (await apiClient.get<Snapshot>(`/trading/office/agents?walletId=${walletId}`)).data, refetchInterval: 15000 });
  const data = query.data;
  return <section className="ai-paper-card"><h2>Avaliação por gatilho</h2>
    {query.isPending ? <p role="status">Consultando indicadores e agenda…</p> : query.isError ? <p role="alert">Não foi possível conferir a agenda dos agentes.</p> : data && <>
      <p><strong>{data.autoEvaluation ? label(data.autoEvaluation.state) : 'Agenda indisponível'}</strong> · {data.autoEvaluation?.reason}</p>
      {data.autoEvaluation?.attemptState && data.autoEvaluation.attemptState !== 'Completed' && <p role="status"><strong>Tentativa sem decisão validada.</strong> Uma reunião recusada ou interrompida não equivale a uma escolha dos agentes de aguardar. Confira as evidências na decisão registrada abaixo.</p>}
      <p>Uma tentativa por fechamento com gatilho. A verificação automática ocorre a cada 30 segundos, sujeita à conexão e à conclusão da reunião anterior. Sem gatilho, o monitoramento não chama a IA.</p>
      <TechnicalPanel snapshot={data.technical} />
      <TradingCriteriaPanel setups={data.tradeSetups} />
      {data.hourlyComparison && <details><summary>Comparar com os indicadores de uma hora</summary><p>Referência técnica, sem segunda carteira ou resultado financeiro separado. As novas propostas usam 15 minutos; as reuniões antigas mantêm o período registrado. O resultado acumulado reúne as duas fases, sem reiniciar a janela de 24 horas.</p><TechnicalPanel snapshot={data.hourlyComparison} /></details>}
      <p>O período menor não exige negociar em todo candle. A memória mantém sua avaliação prospectiva de 24 horas; isso não é uma previsão de lucro intradiário.</p>
    </>}
  </section>;
}
