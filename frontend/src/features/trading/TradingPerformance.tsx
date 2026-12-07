import { Link } from 'react-router-dom';
import { money, utc } from './CandleChart';
import { EquityChart } from './TradingLab';
import type { Detail, Summary } from './types';

export default function TradingPerformance({ data, wallets }: { data: Detail; wallets: Summary[] }) {
  const orders = data.decisions.flatMap(d => d.orders);
  const since = data.paper ? Date.parse(data.summary.updatedAt) - 48 * 3600_000 : 0;
  const exits = orders.filter(o => o.side === 'SELL').flatMap(o => o.fills).filter(f => f.time >= since);
  const comparable = wallets.filter(w => w.environment === data.summary.environment && (!data.paper || w.accountId === data.summary.accountId));
  const wins = exits.filter(f => f.realizedPnl > 0).length;
  const periods = new Map<string, { pnl: number; fees: number }>();
  for (const f of orders.flatMap(o => o.fills).filter(f => f.time >= since)) {
    const day = new Date(f.time).toISOString().slice(0, 10);
    const current = periods.get(day) ?? { pnl: 0, fees: 0 };
    periods.set(day, { pnl: current.pnl + f.realizedPnl, fees: current.fees + f.commission });
  }
  return <>
    <section className="quant-panel quant-inset"><h2>Patrimônio e resultado líquido</h2><dl className="quant-performance">
      {[
        ['Patrimônio', `${money(data.summary.equity)} USDT`], ['Capital virtual inicial', `${money(data.summary.initialCash)} USDT`],
        ['P&L realizado', `${money(data.summary.realizedPnl)} USDT`], ['P&L em aberto', `${money(data.unrealizedPnl)} USDT`],
        [data.paper ? 'Drawdown observado na janela' : 'Drawdown máximo', `${money(Math.max(0, ...data.decisions.map(d => d.drawdownPct)))}%`],
        ['Operações encerradas', String(exits.length)], ['Acerto observado', exits.length ? `${money(wins / exits.length * 100)}%` : 'Amostra insuficiente'],
        ['Expectativa observada / saída', exits.length ? `${money(exits.reduce((n, f) => n + f.realizedPnl, 0) / exits.length)} USDT` : 'Amostra insuficiente'],
      ].map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}
    </dl><EquityChart data={data} /><p>{data.paper && 'Patrimônio, P&L e taxas totais são acumulados. Frequência, expectativa e livro diário usam as últimas 48h; a trilha pode incluir a entrada antiga de uma posição atual. '}Acerto é uma frequência na amostra. Não é probabilidade calibrada. Custos já integram o P&L; aportes não são lucro.</p></section>
    <div className="quant-grid"><section className="quant-panel quant-inset"><h2>Livro diário de resultado</h2><div className="quant-table-scroll"><table><thead><tr><th>Dia UTC</th><th>P&L realizado (USDT)</th><th>Comissões (USDT)</th></tr></thead><tbody>{[...periods].map(([day, p]) => <tr key={day}><td>{day}</td><td>{money(p.pnl, 6)}</td><td>{money(p.fees, 8)}</td></tr>)}</tbody></table></div><p>Resultado semanal, mensal e anual exige cobertura correspondente. {data.paper ? 'O livro diário exibe a janela recente de 48h e não estima renda futura.' : 'Este experimento cobre apenas janeiro de 2024 e não estima renda futura.'}</p><details><summary>Abrir lançamentos</summary>{orders.flatMap(o => o.fills).map(f => <p key={f.id}>{utc(f.time)}: {money(f.cashDelta, 8)} USDT; {money(f.assetDelta, 5)} BTC; taxa {money(f.commission, 8)} {f.commissionAsset}. Execução {f.id}.</p>)}</details></section>
    <section className="quant-panel quant-inset"><h2>Comparação de carteiras virtuais</h2><div className="quant-table-scroll"><table><thead><tr><th>Estratégia / carteira</th><th>Retorno líquido</th><th>Saldo</th></tr></thead><tbody>{comparable.map(w => <tr key={w.walletId}><td><Link to={`/trading?wallet=${w.walletId}`}>{w.strategyVersion} / {w.walletId.slice(0, 6)}</Link></td><td>{money((w.equity / w.initialCash - 1) * 100)}%</td><td>{money(w.equity)} USDT</td></tr>)}</tbody></table></div><p>{data.paper ? 'As duas estratégias desta conta têm a mesma ativação, fonte e saldo inicial; compartilham pausa e limites agregados.' : 'Compare somente snapshots, parâmetros e períodos processados equivalentes. Contas e capital são identificados separadamente.'}</p><h3>Custos observados</h3><p>Negociação simulada: {money(data.summary.fees, 8)} USDT. IA desta mesa: {money(data.aiCost)} USDT (zero chamadas).</p><p>Infraestrutura e custo do digest pessoal: não medidos por esta mesa. Projeção mensal indisponível sem medição e premissas. R$ 20–300/mês é hipótese de orçamento.</p></section></div>
  </>;
}
