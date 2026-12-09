import { useState } from 'react';
import { Link } from 'react-router-dom';
import { CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { money, utc } from './CandleChart';
import type { Detail, Parameters } from './types';

export function EquityChart({ data }: { data: Detail }) {
  if (!data.decisions.length) return <p>{data.paper ? 'Aguardando a recomposição e os primeiros fechamentos do paper.' : 'Execute o replay para gerar a curva de patrimônio.'}</p>;
  return <div className="quant-equity" role="img" aria-label="Patrimônio e benchmark em USDT, detalhados nos eventos e indicadores"><ResponsiveContainer width="100%" height={280}>
    <LineChart data={data.decisions}><CartesianGrid stroke="#293a4d" strokeDasharray="3 3" /><XAxis dataKey="closeTime" tickFormatter={n => new Date(n).toLocaleDateString('pt-BR', { timeZone: 'UTC' })} minTickGap={80} stroke="#a3b5c9" /><YAxis domain={['auto', 'auto']} stroke="#a3b5c9" tickFormatter={n => money(n, 0)} width={75} /><Tooltip labelFormatter={n => utc(Number(n))} formatter={(n: number) => `${money(n)} USDT`} contentStyle={{ background: '#142538', borderColor: '#344b60' }} /><Legend /><Line name="Patrimônio líquido" dataKey="equity" stroke="#64ccbf" dot={false} isAnimationActive={false} /><Line name="Comprar e manter" dataKey="benchmark" stroke="#d9b76c" dot={false} isAnimationActive={false} /></LineChart>
  </ResponsiveContainer></div>;
}

export default function TradingLab({ data, busy, onCreate }: { data: Detail; busy: boolean; onCreate: (strategy: string, p: Partial<Parameters>, sameAccount: boolean) => void }) {
  const [strategy, setStrategy] = useState(data.summary.strategyVersion);
  const [p, setP] = useState<Parameters>(data.parameters);
  const [same, setSame] = useState(false);
  const fields: [keyof Parameters, string, number, number, number][] = [
    ['initialCash', 'Saldo inicial (USDT)', 1, 1000000, 1], ['fastPeriod', 'Média rápida (candles)', 2, 100, 1],
    ['slowPeriod', 'Média lenta / aquecimento', 3, 200, 1], ['feeRate', 'Comissão (fração)', 0, .01, .0001],
    ['slippageRate', 'Slippage (fração)', 0, .01, .0001], ['stopFraction', 'Distância do stop (fração)', .001, .2, .001],
    ['targetFraction', 'Distância do alvo (fração)', .001, .5, .001], ['maxTradeLossFraction', 'Perda máxima por operação (fração)', .001, .1, .001],
    ['maxDailyLossFraction', 'Perda máxima por dia (fração)', .001, .2, .001], ['maxExposureFraction', 'Exposição máxima (fração)', .01, 1, .01],
    ['maxDrawdownFraction', 'Drawdown máximo (fração)', .001, .5, .001], ['maxOrdersPerDay', 'Ordens máximas por dia', 1, 100, 1],
  ];
  return <div className="quant-grid"><section className="quant-panel quant-inset"><h2>Experimento reproduzível</h2><p>BTC/USDT · 1h · janeiro de 2024. Cada execução cria uma carteira imutável. Regra e parâmetros ficam registrados antes de medir o resultado.</p>
    <form onSubmit={e => { e.preventDefault(); onCreate(strategy, p, same); }}>
      <label>Versão da regra<select value={strategy} onChange={e => setStrategy(e.target.value)}><option value="trend-sma-v1">Tendência SMA v1</option><option value="mean-reversion-v1">Reversão à média v1 (experimental)</option></select></label>
      <div className="quant-fields">{fields.map(([key, label, min, max, step]) => <label key={key}>{label}<input required type="number" min={min} max={max} step={step} value={p[key]} onChange={e => setP({ ...p, [key]: Number(e.target.value) })} /></label>)}</div>
      {!data.paper && <label className="quant-check"><input type="checkbox" checked={same} onChange={e => setSame(e.target.checked)} /> Criar na conta selecionada (compartilha pausa e limites agregados)</label>}
      <button disabled={busy} type="submit">Criar e executar backtest</button>
    </form><p>Uma fração de 0,001 equivale a 0,1%. Par, intervalo e janela estão fixos neste primeiro snapshot. Filtros de lote são hipóteses de replay.</p>
  </section><section className="quant-panel quant-inset"><h2>Resultado e limites da amostra</h2><EquityChart data={data} />
    <p>Retorno líquido marcado a mercado: {money(data.summary.equity - data.summary.initialCash)} USDT. Taxas: {money(data.summary.fees, 8)} USDT.</p>
    <p>Amostra: {data.decisions.length} candles de {data.dataset.count}. Janela fora da amostra: não definida. Estratégia experimental, sem aprovação para live.</p>
    <p><Link to="/trading/research">Abrir a pesquisa separada de 2022–2025: walk-forward, sensibilidade e bootstrap</Link>. Este replay exploratório não substitui o protocolo de validação.</p>
    <p>{data.paper ? 'Paper executa somente em observação fresca posterior ao sinal. Candles recompostos não geram operações antigas. A proteção é virtual e depende do feed.' : 'Execução na próxima abertura; slippage adverso, sem liquidez parcial ou spread observado. Stop tem prioridade sobre alvo no mesmo candle e gaps usam a abertura pior.'}</p>
    <p>{data.paper ? 'Benchmark inicia na primeira observação fresca após recomposição, com saldo e custos iguais. Não há liquidação final presumida.' : 'Benchmark investe na primeira abertura após o aquecimento, com o mesmo saldo, taxas, lote e slippage. Ambos são marcados ao fechamento, sem liquidação final presumida.'}</p>
    <details><summary>Identidade dos dados e parâmetros</summary><p>Snapshot SHA-256: {data.dataset.id}</p><p>Versão da regra: {data.summary.strategyVersion}</p><p>Versão dos parâmetros: {data.parameterVersion}</p><pre>{JSON.stringify(data.parameters, null, 2)}</pre></details>
  </section></div>;
}
