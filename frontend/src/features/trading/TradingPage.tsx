import { useState } from 'react';
import { Link, NavLink, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { isAxiosError } from 'axios';
import { tradingApi } from './api';
import CandleChart, { money, utc } from './CandleChart';
import type { Decision, Detail, Parameters } from './types';
import TradingLab from './TradingLab';
import TradingPerformance from './TradingPerformance';
import './trading.css';

export default function TradingPage({ view = 'desk' }: { view?: 'desk' | 'lab' | 'performance' }) {
  const [search, setSearch] = useSearchParams();
  const [selected, setSelected] = useState<string>();
  const [page, setPage] = useState(0);
  const client = useQueryClient();
  const list = useQuery({ queryKey: ['trading', 'wallets'], queryFn: tradingApi.list, refetchInterval: 10_000 });
  const id = search.get('wallet') ?? list.data?.[0]?.walletId;
  const detail = useQuery({ queryKey: ['trading', id], queryFn: () => tradingApi.get(id!), enabled: !!id, refetchInterval: 10_000 });
  const mutation = useMutation({
    mutationFn: async ({ action, payload }: { action: string; payload?: object }) => tradingApi.act(id!, action, payload),
    onSuccess: async d => { client.setQueryData(['trading', d.summary.walletId], d); await client.invalidateQueries({ queryKey: ['trading', 'wallets'] }); },
  });
  // Emergency action stays available while a long replay request is running.
  const pause = useMutation({
    mutationFn: async (paused: boolean) => tradingApi.act(id!, 'pause', { paused }),
    onSuccess: async d => { client.setQueryData(['trading', d.summary.walletId], d); await client.invalidateQueries({ queryKey: ['trading', 'wallets'] }); },
  });
  const create = useMutation({
    mutationFn: async ({ strategy, parameters, run, sameAccount }: { strategy: string; parameters?: Partial<Parameters>; run?: boolean; sameAccount?: boolean }) => {
      const d = await tradingApi.create(strategy, parameters, sameAccount ? detail.data?.summary.accountId : undefined);
      return run ? tradingApi.act(d.summary.walletId, 'replay', { events: 744 }) : d;
    },
    onSuccess: async d => { setSearch({ wallet: d.summary.walletId }); setSelected(undefined); client.setQueryData(['trading', d.summary.walletId], d); await client.invalidateQueries({ queryKey: ['trading', 'wallets'] }); },
  });
  const data = detail.data;
  const busy = mutation.isPending || create.isPending;
  const error = pause.error ?? mutation.error ?? create.error ?? detail.error ?? list.error;
  const signals = [...(data?.decisions ?? [])].filter(d => d.signal !== 'AGUARDAR' || d.orders.length).reverse();
  const pages = Math.max(1, Math.ceil(signals.length / 10));
  const currentPage = Math.min(page, pages - 1);
  const event = data?.decisions.find(x => x.correlationId === selected) ?? [...(data?.decisions ?? [])].reverse().find(x => x.signal !== 'AGUARDAR') ?? data?.decisions.at(-1);
  const suffix = id ? `?wallet=${id}` : '';
  return <div className="quant-shell">
    <aside className="quant-sidebar"><Link className="quant-brand" to="/portfolio">CriptoDash <span>Quant</span></Link>
      <p>Mesa quantitativa</p><nav aria-label="Navegação da mesa">
        <NavLink end to={`/trading${suffix}`}>Mesa de operações</NavLink>
        <NavLink to={`/trading/lab${suffix}`}>Laboratório de estratégias</NavLink>
        <NavLink to={`/trading/performance${suffix}`}>Desempenho</NavLink>
        <Link to="/portfolio">Carteira pessoal</Link>
      </nav><div className="quant-sidebar-note">Binance Spot<p>Decisão e risco determinísticos</p><p>IA: 0 chamadas no replay</p></div>
    </aside>
    <main className="quant-main">
      <header className="quant-top"><div><span className="quant-badge">{data?.summary.environment ?? 'Replay'} · Saldo virtual</span>
        <h1>{view === 'desk' ? 'Mesa de operações' : view === 'lab' ? 'Laboratório de estratégias' : 'Desempenho'}</h1>
        <p>Binance Spot · BTC/USDT · 1 hora · USDT · UTC</p></div>
        <div className="quant-account"><label htmlFor="wallet">Conta / estratégia</label>
          <select id="wallet" value={id ?? ''} onChange={e => { setSearch({ wallet: e.target.value }); setSelected(undefined); setPage(0); }}>
            {!list.data?.length && <option value="">Nenhuma carteira virtual</option>}
            {list.data?.map(w => <option key={w.walletId} value={w.walletId}>{w.accountId.slice(0, 6)} / {w.strategyVersion} / {w.walletId.slice(0, 6)}</option>)}
          </select>{data && <small>Atualização: {utc(Date.parse(data.summary.updatedAt))}</small>}
        </div>
      </header>
      {error && <p role="alert" className="quant-error">{isAxiosError(error) ? error.response?.data?.error ?? 'API indisponível. Verifique a conexão e tente novamente.' : error.message}</p>}
      {(detail.isLoading || list.isLoading) && <p role="status">Carregando a mesa…</p>}
      {data && <section className="quant-riskbar" aria-label="Estado de risco">
        <div><strong>{data.summary.paused ? 'Entradas pausadas' : 'Conta virtual habilitada'}</strong><span>{data.summary.feedState === 'Replay' ? 'Replay do histórico fixo' : data.feedReason}</span></div>
        <div><span>Exposição restante</span><strong>{money(data.remainingExposure)} USDT</strong></div>
        <div><span>Conciliação interna</span><strong>{data.reconciled ? 'Conferida' : 'Divergência'}</strong></div>
        <button className="quant-emergency" disabled={pause.isPending} onClick={() => pause.mutate(!data.summary.paused)}>{data.summary.paused ? 'Retomar após conciliação' : 'Pausar conta inteira'}</button>
      </section>}
      {!data && !detail.isLoading && !list.isLoading && <section className="quant-empty"><h2>Siga uma decisão até o saldo</h2><p>Crie uma carteira com 10.000 USDT virtuais e o histórico oficial de janeiro de 2024. Taxas e slippage são hipóteses configuráveis.</p><button disabled={busy} onClick={() => create.mutate({ strategy: 'trend-sma-v1' })}>Criar demonstração virtual</button></section>}
      {data && view === 'desk' && <>
        <section className="quant-toolbar"><div><strong>{data.summary.strategyVersion}</strong><span>{data.decisions.length}/{data.dataset.count} candles processados</span></div><div className="quant-actions">
          <button disabled={busy} onClick={() => mutation.mutate({ action: 'replay', payload: { events: 1 } })}>Avançar 1 candle</button>
          <button disabled={busy} onClick={() => mutation.mutate({ action: 'replay', payload: { events: 744 } })}>Executar replay</button>
          <button disabled={busy} onClick={() => mutation.mutate({ action: 'repeat' })}>Repetir último evento</button>
        </div></section>
        <div className="quant-grid quant-operations"><section className="quant-panel"><div className="quant-panel-title"><h2>BTC / USDT</h2><span>Candles de 1h · {data.dataset.exchange}</span></div>
          <CandleChart candles={data.dataset.candles} decisions={data.decisions} selected={event} />
          <div className="quant-table-scroll"><table><caption>Decisões e risco — {signals.length} sinais e eventos de execução</caption><thead><tr><th>Fechamento UTC</th><th>Decisão</th><th>Risco</th><th>Ordens</th><th>Trilha</th></tr></thead><tbody>
            {signals.slice(currentPage * 10, currentPage * 10 + 10).map(d => <tr key={d.correlationId} aria-selected={event?.correlationId === d.correlationId}><td>{utc(d.closeTime)}</td><td>{d.signal}</td><td>{d.riskAllowed ? 'Autorizado' : d.signal === 'AGUARDAR' ? 'Sem intenção' : 'Bloqueado'}</td><td>{d.orders.map(o => status(o.status)).join(', ') || '—'}</td><td><button aria-label={`Inspecionar sinal de ${utc(d.closeTime)}`} onClick={() => setSelected(d.correlationId)}>Inspecionar</button></td></tr>)}
          </tbody></table>{!data.decisions.length && <p className="quant-inset">Histórico ainda não processado. Avance os candles para aquecer a estratégia.</p>}</div>
          <nav className="quant-pagination" aria-label="Páginas de decisões"><button disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}>Mais recentes</button><span>Página {currentPage + 1} de {pages}</span><button disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)}>Mais antigas</button></nav>
        </section><Trace event={event} data={data} /></div>
        <section className="quant-grid quant-support"><section className="quant-panel quant-inset"><h2>Saldo e posição</h2><dl className="quant-metrics"><Metric label="Caixa livre" value={`${money(data.freeCash)} USDT`} /><Metric label="Caixa reservado" value={`${money(data.lockedCash)} USDT`} /><Metric label="BTC livre / bloqueado" value={`${money(data.freeQuantity, 5)} / ${money(data.lockedQuantity, 5)}`} /><Metric label="P&L em aberto" value={`${money(data.unrealizedPnl)} USDT`} /></dl><p>{data.protectionState}</p></section>
          <section className="quant-panel quant-inset"><h2>Fontes e disponibilidade</h2><p>{data.feedReason}</p><p>Notícias, sentimento e dados on-chain indisponíveis neste replay. Não participam da regra.</p><button disabled={busy} onClick={() => mutation.mutate({ action: 'feed-test', payload: { disconnected: data.summary.feedState === 'Replay' } })}>{data.summary.feedState === 'Replay' ? 'Simular perda de conexão' : 'Recompor janela do replay'}</button><p><a href={data.dataset.source} target="_blank" rel="noreferrer">Arquivo histórico oficial</a></p><small>SHA-256: {data.dataset.sourceChecksum}</small></section></section>
      </>}
      {data && view === 'lab' && <TradingLab data={data} busy={busy} onCreate={(strategy, parameters, sameAccount) => create.mutate({ strategy, parameters, run: true, sameAccount })} />}
      {data && view === 'performance' && <TradingPerformance data={data} wallets={list.data ?? []} />}
      {busy && <p role="status">Processando e persistindo eventos…</p>}
      <footer className="quant-footer">Produção desabilitada. Replay não envia ordens à Binance. Dados de 01–31/01/2024; resultados de engenharia, sem aprovação para capital real.</footer>
    </main>
  </div>;
}

export const status = (value: string) => ({ Pending: 'Pendente', Filled: 'Executada', Cancelled: 'Cancelada', Rejected: 'Rejeitada' }[value] ?? value);
export function Metric({ label, value }: { label: string; value: string }) { return <div><dt>{label}</dt><dd>{value}</dd></div>; }
function Trace({ event: d, data }: { event?: Decision; data: Detail }) {
  return <section className="quant-panel quant-inset quant-trace"><h2>Trilha da operação</h2>{!d ? <p>Aquecimento pendente. Execute o replay para inspecionar uma decisão.</p> : <>
    <p className="quant-badge">{d.signal}</p><p>{utc(d.closeTime)}</p><small>Correlação: {d.correlationId}</small>
    <h3>1. Dado e regra</h3><p>{d.reason}</p><small>{data.summary.strategyVersion} · Snapshot {data.dataset.id.slice(0, 12)}</small>
    <h3>2. Decisão de risco</h3><p>{d.riskReason}</p><p>Perda planejada: {money(d.plannedLoss, 6)} USDT</p>
    <p>Teto por operação: {money(data.parameters.initialCash * data.parameters.maxTradeLossFraction)} USDT; por dia: {money(data.parameters.initialCash * data.parameters.maxDailyLossFraction)} USDT.</p>
    <h3>3. Ordens e execuções</h3>{!d.orders.length && <p>Nenhuma ordem criada.</p>}{d.orders.map(o => <div key={o.id} className="quant-order"><strong>{o.side === 'BUY' ? 'Compra' : 'Venda'} · {status(o.status)}</strong><small>Ordem {o.id}</small><p>{money(o.quantity, 5)} BTC · reserva {money(o.reservedCash)} USDT</p><p>Primeira abertura elegível: {utc(o.eligibleOpenTime)}</p>{o.reason && <p>{o.reason}</p>}{o.side === 'BUY' && <p>Stop {money(o.stopPrice)}; alvo {money(o.targetPrice)} USDT (simulados).</p>}{o.fills.map(f => <div key={f.id}><p>Execução {utc(f.time)} a {money(f.price)} USDT</p><p>Comissão: {money(f.commission, 8)} {f.commissionAsset}</p><p>Lançamentos: {money(f.cashDelta, 8)} USDT / {money(f.assetDelta, 5)} BTC</p><p>P&L realizado: {money(f.realizedPnl, 8)} USDT</p></div>)}</div>)}
    <h3>4. Saldo no fechamento do sinal</h3><p>{money(d.cash)} USDT + {money(d.quantity, 5)} BTC</p><p>Patrimônio {money(d.equity)} USDT</p><small>Execuções na abertura seguinte aparecem na ordem acima; o saldo deste fechamento permanece histórico.</small>
  </>}</section>;
}
