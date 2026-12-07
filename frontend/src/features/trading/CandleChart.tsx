import type { Candle, Decision } from './types';

export const money = (value: number, digits = 2) => value.toLocaleString('pt-BR', { minimumFractionDigits: digits, maximumFractionDigits: digits });
export const utc = (time: number) => new Date(time).toLocaleString('pt-BR', { timeZone: 'UTC', hour12: false }) + ' UTC';

export default function CandleChart({ candles, decisions, selected }: { candles: Candle[]; decisions: Decision[]; selected?: Decision }) {
  const selectedIndex = selected ? candles.findIndex(c => c.openTime === selected.openTime) : candles.length - 1;
  if (selected && selectedIndex < 0) return <p className="quant-inset">O candle de {utc(selected.openTime)} está fora da janela recente. A trilha preserva a regra e as observações públicas da operação.</p>;
  const end = Math.min(candles.length, Math.max(80, selectedIndex + 15));
  const window = candles.slice(Math.max(0, end - 80), end);
  if (!window.length) return <p>Histórico insuficiente para o gráfico.</p>;
  const lo = Math.min(...window.map(c => c.low)) * .998;
  const hi = Math.max(...window.map(c => c.high)) * 1.002;
  const y = (price: number) => 255 - (price - lo) / (hi - lo) * 230;
  const step = 840 / window.length;
  return <figure className="quant-chart">
    <svg viewBox="0 0 960 300" role="img" aria-label="Candles oficiais BTC/USDT de uma hora; sinais detalhados na tabela abaixo">
      {[0, 1, 2, 3, 4].map(i => { const price = lo + (hi - lo) * i / 4; return <g key={i}><line x1="20" x2="875" y1={y(price)} y2={y(price)} stroke="#293a4d" /><text x="885" y={y(price) + 4} fill="#a3b5c9" fontSize="12">{money(price)}</text></g>; })}
      {window.map((c, i) => {
        const x = 25 + i * step;
        const d = decisions.find(d => d.openTime === c.openTime);
        const color = c.close >= c.open ? '#5cc8bb' : '#ed8c98';
        return <g key={c.openTime}><title>{utc(c.openTime)}: abertura {c.open}; fechamento {c.close}{d ? `; ${d.signal}` : ''}</title>
          {selected?.openTime === c.openTime && <rect x={x - step / 2} y="10" width={step} height="255" fill="#e3be6940" />}
          <line x1={x} x2={x} y1={y(c.high)} y2={y(c.low)} stroke={color} />
          <rect x={x - step * .29} width={step * .58} y={y(Math.max(c.open, c.close))} height={Math.max(1, Math.abs(y(c.open) - y(c.close)))} fill={color} />
          {d?.signal === 'COMPRAR' && <circle cx={x} cy={y(c.low) + 10} r="3" fill={d.riskAllowed ? '#f4d48a' : '#ed8c98'} />}
        </g>;
      })}
      <text x="20" y="290" fill="#a3b5c9" fontSize="12">{utc(window[0].openTime)}</text>
      <text x="620" y="290" fill="#a3b5c9" fontSize="12">{utc(window[window.length - 1].openTime)}</text>
    </svg>
    <figcaption>Volume em BTC. Pontos amarelos: intenção de compra autorizada; rosa: bloqueada. Selecione um evento para ver a trilha.</figcaption>
  </figure>;
}
