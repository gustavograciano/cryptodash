export interface TechnicalSnapshot {
  protocol: string; id: string; state: string; reason: string; observedAt: number;
  datasetId: string; symbol: string; interval: string; parameterVersion: string;
  fastPeriod: number; slowPeriod: number; firstOpenTime: number | null; lastCloseTime: number | null;
  candleCount: number; close: number | null;
  sma: { id: string; fast: number; slow: number; previousFast: number; previousSlow: number; relation: string; cross: string } | null;
  bands: { id: string; middle: number; lower: number; upper: number; fraction: number; position: string; distanceFromMeanPct: number } | null;
}
const number = (value: number) => value.toLocaleString('pt-BR', { maximumFractionDigits: 2 });
const date = (value: number) => new Date(value).toLocaleString('pt-BR', { timeZone: 'America/Sao_Paulo' });
const label = (value: string) => ({ Above: 'rápida acima da lenta', Below: 'rápida abaixo da lenta', Equal: 'médias iguais',
  CrossedAbove: 'cruzamento de alta neste fechamento', CrossedBelow: 'cruzamento de baixa neste fechamento', None: 'sem novo cruzamento',
  BelowLower: 'abaixo da banda inferior', AtLower: 'na banda inferior', Inside: 'dentro das bandas', AtUpper: 'na banda superior', AboveUpper: 'acima da banda superior',
  WarmingUp: 'Aquecimento', Stale: 'Fechamento atrasado', Invalid: 'Janela inválida', Unavailable: 'Indisponível' }[value] ?? value);
export default function TechnicalPanel({ snapshot, role }: { snapshot?: TechnicalSnapshot | null; role?: string }) {
  if (!snapshot) return <p>Esta reunião ou carteira não possui snapshot técnico registrado.</p>;
  const sma = role === 'lyra' ? null : snapshot.sma;
  const bands = role === 'nova' ? null : snapshot.bands;
  return <section className="ai-evidence-item" aria-label="Indicadores de candles fechados"><h3>{role === 'nova' ? 'Médias móveis' : role === 'lyra' ? 'Bandas percentuais' : 'SMA e bandas'} · {snapshot.symbol} · {snapshot.interval}</h3>
    {snapshot.state !== 'Ready' ? <p><strong>{label(snapshot.state)}</strong> · {snapshot.reason}</p> : <>
      <p>Último fechamento: {snapshot.lastCloseTime && date(snapshot.lastCloseTime)} · R$ {number(snapshot.close!)}. Janela de {snapshot.candleCount} candles fechados consecutivos.</p>
      {sma && <p><strong>SMA {snapshot.fastPeriod}: R$ {number(sma.fast)} · SMA {snapshot.slowPeriod}: R$ {number(sma.slow)}</strong><br />{label(sma.relation)} · {label(sma.cross)}.</p>}
      {bands && <p><strong>Envelope de ±{number(bands.fraction * 100)}% sobre SMA {snapshot.slowPeriod}</strong><br />Inferior: R$ {number(bands.lower)} · média: R$ {number(bands.middle)} · superior: R$ {number(bands.upper)}.<br />Fechamento {label(bands.position)} · distância da média: {number(bands.distanceFromMeanPct)}%.</p>}
    </>}
    <small>Fonte: série pública Binance BTCBRL. Observação calculada pelo backend; não é ordem. As bandas são percentuais. A cotação em formação fica fora do cálculo.</small>
  </section>;
}
