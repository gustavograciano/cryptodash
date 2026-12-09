import { useState } from 'react';
import { Link, Navigate, NavLink, useSearchParams } from 'react-router-dom';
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
  const createPaper = useMutation({ mutationFn: tradingApi.paper, onSuccess: async d => {
    setSearch({ wallet: d.summary.walletId }); setSelected(undefined); setPage(0);
    client.setQueryData(['trading', d.summary.walletId], d); await client.invalidateQueries({ queryKey: ['trading', 'wallets'] });
  } });
  const data = detail.data;
  const isPaper = data?.summary.environment === 'Paper';
  const busy = mutation.isPending || create.isPending || createPaper.isPending;
  const error = pause.error ?? mutation.error ?? create.error ?? createPaper.error ?? detail.error ?? list.error;
  const signals = [...(data?.decisions ?? [])].filter(d => d.signal !== 'AGUARDAR' || d.orders.length).reverse();
  const pages = Math.max(1, Math.ceil(signals.length / 10));
  const currentPage = Math.min(page, pages - 1);
  const event = data?.decisions.find(x => x.correlationId === selected) ?? [...(data?.decisions ?? [])].reverse().find(x => x.signal !== 'AGUARDAR') ?? data?.decisions.at(-1);
  const suffix = id ? `?wallet=${id}` : '';
  if (data?.summary.strategyVersion === "news-memory-paper-v1") return <Navigate to="/trading/ai-paper" replace />;
  return <div className="quant-shell">
    <aside className="quant-sidebar"><Link className="quant-brand" to="/portfolio">CriptoDash <span>Quant</span></Link>
      <p>Mesa quantitativa</p><nav aria-label="Navegação da mesa">
        <NavLink to="/trading/office">Escritório virtual</NavLink>
        <NavLink end to={`/trading${suffix}`}>Mesa de operações</NavLink>
        <NavLink to={`/trading/lab${suffix}`}>Laboratório de estratégias</NavLink>
        <NavLink to="/trading/research">Validação quantitativa</NavLink>
        <NavLink to={`/trading/performance${suffix}`}>Desempenho</NavLink>
        <NavLink to="/trading/testnet">Binance Spot Testnet</NavLink>
        <Link to="/portfolio">Carteira pessoal</Link>
      </nav><div className="quant-sidebar-note">Binance Spot<p>Decisão e risco determinísticos</p><p>IA: 0 chamadas na mesa</p></div>
    </aside>
    <main className="quant-main">
      <header className="quant-top"><div><span className="quant-badge">{data?.summary.environment ?? 'Replay'} · Saldo virtual</span>
        <h1>{view === 'desk' ? 'Mesa de operações' : view === 'lab' ? 'Laboratório de estratégias' : 'Desempenho'}</h1>
        <p>Binance Spot · BTC/USDT · 1 hora · USDT · UTC</p></div>
        <div className="quant-account"><label htmlFor="wallet">Conta / estratégia</label>
          <select id="wallet" value={id ?? ''} onChange={e => { setSearch({ wallet: e.target.value }); setSelected(undefined); setPage(0); }}>
            {!list.data?.length && <option value="">Nenhuma carteira virtual</option>}
            {list.data?.map(w => <option key={w.walletId} value={w.walletId}>{w.environment} / {w.accountId.slice(0, 6)} / {w.strategyVersion}</option>)}
          </select>{data && <small>Atualização: {utc(Date.parse(data.summary.updatedAt))}</small>}
        </div>
      </header>
      {error && <p role="alert" className="quant-error">{isAxiosError(error) ? error.response?.data?.error ?? 'API indisponível. Verifique a conexão e tente novamente.' : error.message}</p>}
      {(detail.isLoading || list.isLoading) && <p role="status">Carregando a mesa…</p>}
      {data && <section className="quant-riskbar" aria-label="Estado de risco">
        <div><strong>{data.summary.paused ? 'Entradas pausadas' : data.paper && data.paper.state !== 'Ready' ? 'Entradas aguardam o feed' : 'Conta virtual habilitada'}</strong><span>{data.paper?.reason ?? (data.summary.feedState === 'Replay' ? 'Replay do histórico fixo' : data.feedReason)}</span></div>
        <div><span>Exposição restante</span><strong>{money(data.remainingExposure)} USDT</strong></div>
        <div><span>Conciliação interna</span><strong>{data.reconciled ? 'Conferida' : 'Divergência'}</strong></div>
        <button className="quant-emergency" disabled={pause.isPending} onClick={() => pause.mutate(!data.summary.paused)}>{data.summary.paused ? 'Retomar após conciliação' : 'Pausar conta inteira'}</button>
      </section>}
      {!data && !detail.isLoading && !list.isLoading && <section className="quant-empty"><h2>Siga uma decisão até o saldo</h2><p>Reproduza o histórico fixo ou acompanhe o mercado público com duas estratégias em saldo virtual. Cada carteira paper começa com 10.000 USDT (20.000 na conta).</p><div className="quant-actions"><button disabled={busy} onClick={() => create.mutate({ strategy: 'trend-sma-v1' })}>Criar demonstração virtual</button><button disabled={busy} onClick={() => createPaper.mutate()}>Iniciar paper com duas estratégias</button></div></section>}
      {data && <section className="quant-toolbar"><span>{isPaper ? 'Mercado corrente; execução apenas virtual no servidor' : 'Histórico fixo de janeiro de 2024'}</span><button disabled={busy} onClick={() => createPaper.mutate()}>Nova conta paper com duas estratégias</button></section>}
      {data?.paper && <section className="quant-panel quant-inset quant-paper-health" aria-label="Saúde do paper"><h2>Feed público e worker contínuo</h2><dl className="quant-metrics">
        <Metric label="Estado" value={feedLabel(data.paper.state)} /><Metric label="Último preço observado" value={data.paper.lastPrice ? `${money(data.paper.lastPrice)} USDT` : 'Aguardando feed'} />
        <Metric label="Horário do evento" value={data.paper.lastEventTime ? utc(data.paper.lastEventTime) : 'Ainda sem evento'} /><Metric label="Idade do evento" value={data.paper.eventAgeSeconds != null ? `${money(Math.max(0, data.paper.eventAgeSeconds), 1)} s` : 'Indisponível'} />
        <Metric label="Reconexões / duplicados / rejeitados" value={`${data.paper.reconnections} / ${data.paper.duplicateEvents} / ${data.paper.rejectedEvents}`} /><Metric label="Ativação UTC" value={utc(Date.parse(data.paper.activatedAt))} />
        <Metric label="Relógio público" value={data.paper.clockSynchronized ? 'Sincronizado' : 'Aguardando sincronização'} /><Metric label="Correção do relógio local" value={data.paper.clockOffsetMilliseconds != null ? `${money(data.paper.clockOffsetMilliseconds / 1000, 3)} s` : 'Relógio de teste controlado'} />
      </dl><p>{data.paper.reason}</p><p>Ao perder conexão, compras pendentes são canceladas. A recomposição não executa sinais antigos. Proteções são virtuais e dependem de novas observações; não ficam hospedadas na Binance.</p></section>}
      {data && view === 'desk' && <>
        <section className="quant-toolbar"><div><strong>{data.summary.strategyVersion}</strong><span>{isPaper ? 'Janela recente: decisões de 48h e operações ainda abertas' : `${data.decisions.length}/${data.dataset.count} candles processados`}</span></div>{!isPaper && <div className="quant-actions">
          <button disabled={busy} onClick={() => mutation.mutate({ action: 'replay', payload: { events: 1 } })}>Avançar 1 candle</button>
          <button disabled={busy} onClick={() => mutation.mutate({ action: 'replay', payload: { events: 744 } })}>Executar replay</button>
          <button disabled={busy} onClick={() => mutation.mutate({ action: 'repeat' })}>Repetir último evento</button>
        </div>}</section>
        <div className="quant-grid quant-operations"><section className="quant-panel"><div className="quant-panel-title"><h2>BTC / USDT</h2><span>Candles de 1h · {data.dataset.exchange}</span></div>
          <CandleChart candles={data.dataset.candles} decisions={data.decisions} selected={event} />
          <div className="quant-table-scroll"><table><caption>Decisões e risco — {signals.length} sinais e eventos de execução</caption><thead><tr><th>Fechamento UTC</th><th>Decisão</th><th>Risco</th><th>Ordens</th><th>Trilha</th></tr></thead><tbody>
            {signals.slice(currentPage * 10, currentPage * 10 + 10).map(d => <tr key={d.correlationId} aria-selected={event?.correlationId === d.correlationId}><td>{utc(d.closeTime)}</td><td>{d.signal}</td><td>{d.riskAllowed ? 'Autorizado' : d.signal === 'AGUARDAR' ? 'Sem intenção' : 'Bloqueado'}</td><td>{d.orders.map(o => status(o.status)).join(', ') || '—'}</td><td><button aria-label={`Inspecionar sinal de ${utc(d.closeTime)}`} onClick={() => setSelected(d.correlationId)}>Inspecionar</button></td></tr>)}
          </tbody></table>{!data.decisions.length && <p className="quant-inset">{isPaper ? 'Aguardando recomposição do histórico público pelo worker.' : 'Histórico ainda não processado. Avance os candles para aquecer a estratégia.'}</p>}</div>
          <nav className="quant-pagination" aria-label="Páginas de decisões"><button disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}>Mais recentes</button><span>Página {currentPage + 1} de {pages}</span><button disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)}>Mais antigas</button></nav>
        </section><Trace event={event} data={data} /></div>
        <section className="quant-grid quant-support"><section className="quant-panel quant-inset"><h2>Saldo e posição</h2><dl className="quant-metrics"><Metric label="Caixa livre" value={`${money(data.freeCash)} USDT`} /><Metric label="Caixa reservado" value={`${money(data.lockedCash)} USDT`} /><Metric label="BTC livre / bloqueado" value={`${money(data.freeQuantity, 5)} / ${money(data.lockedQuantity, 5)}`} /><Metric label="P&L em aberto" value={`${money(data.unrealizedPnl)} USDT`} /></dl><p>{data.protectionState}</p></section>
          <section className="quant-panel quant-inset"><h2>Fontes e disponibilidade</h2><p>{data.paper?.reason ?? data.feedReason}</p><p>Notícias, sentimento e dados on-chain não participam destas regras.</p>{!isPaper && <button disabled={busy} onClick={() => mutation.mutate({ action: 'feed-test', payload: { disconnected: data.summary.feedState === 'Replay' } })}>{data.summary.feedState === 'Replay' ? 'Simular perda de conexão' : 'Recompor janela do replay'}</button>}<p><a href={isPaper ? 'https://developers.binance.com/docs/binance-spot-api-docs/faqs/market_data_only' : data.dataset.source} target="_blank" rel="noreferrer">{isPaper ? 'Fonte pública oficial: REST e WebSocket' : 'Arquivo histórico oficial'}</a></p><small>{isPaper ? 'Candles fechados persistidos; observações de decisão e execução preservadas com SHA-256.' : `SHA-256: ${data.dataset.sourceChecksum}`}</small></section></section>
      </>}
      {data && view === 'lab' && <TradingLab key={data.summary.walletId} data={data} busy={busy} onCreate={(strategy, parameters, sameAccount) => create.mutate({ strategy, parameters, run: true, sameAccount })} />}
      {data && view === 'performance' && <TradingPerformance data={data} wallets={list.data ?? []} />}
      {busy && <p role="status">Processando e persistindo eventos…</p>}
      <footer className="quant-footer">Dinheiro real desabilitado. A mesa não envia ordens à Binance. {isPaper ? 'Paper contínuo depende do servidor ativo e do feed público; saldo, taxas e proteção são simulados.' : 'Replay de 01–31/01/2024; resultados de engenharia.'}</footer>
    </main>
  </div>;
}

export const status = (value: string) => ({ Pending: 'Pendente', Filled: 'Executada', Cancelled: 'Cancelada', Rejected: 'Rejeitada' }[value] ?? value);
export const feedLabel = (value: string) => ({ Ready: 'Atualizado', Recovering: 'Recompondo janela', Disconnected: 'Desconectado', Stale: 'Dado atrasado', Gap: 'Lacuna no histórico', Conflict: 'Conflito: investigar', Disabled: 'Worker desabilitado' }[value] ?? value);
export function Metric({ label, value }: { label: string; value: string }) { return <div><dt>{label}</dt><dd>{value}</dd></div>; }
function Trace({ event: d, data }: { event?: Decision; data: Detail }) {
  return <section className="quant-panel quant-inset quant-trace"><h2>Trilha da operação</h2>{!d ? <p>{data.paper ? 'Aguardando recomposição e decisões do worker.' : 'Aquecimento pendente. Execute o replay para inspecionar uma decisão.'}</p> : <>
    <p className="quant-badge">{d.signal}</p><p>{utc(d.closeTime)}</p><small>Correlação: {d.correlationId}</small>
    <h3>1. Dado e regra</h3><p>{d.reason}</p><small>{data.summary.strategyVersion} · Dataset {data.dataset.id}</small>{d.observationId && <ObservationProof wallet={data.summary.walletId} id={d.observationId} />}
    <h3>2. Decisão de risco</h3><p>{d.riskReason}</p><p>Perda planejada: {money(d.plannedLoss, 6)} USDT</p>
    <p>Teto por operação: {money(data.parameters.initialCash * data.parameters.maxTradeLossFraction)} USDT; por dia: {money(data.parameters.initialCash * data.parameters.maxDailyLossFraction)} USDT.</p>
    <h3>3. Ordens e execuções</h3>{!d.orders.length && <p>Nenhuma ordem criada.</p>}{d.orders.map(o => <div key={o.id} className="quant-order"><strong>{o.side === 'BUY' ? 'Compra' : 'Venda'} · {status(o.status)}</strong><small>Ordem {o.id}</small><p>{money(o.quantity, 5)} BTC · reserva {money(o.reservedCash)} USDT</p><p>{data.paper ? 'Elegível a partir de' : 'Primeira abertura elegível'}: {utc(o.eligibleOpenTime)}</p>{o.reason && <p>{o.reason}</p>}{o.side === 'BUY' && <p>Stop {money(o.stopPrice)}; alvo {money(o.targetPrice)} USDT (simulados).</p>}{o.fills.map(f => <div key={f.id}><p>Execução {utc(f.time)} a {money(f.price)} USDT</p><p>Comissão: {money(f.commission, 8)} {f.commissionAsset}</p><p>Lançamentos: {money(f.cashDelta, 8)} USDT / {money(f.assetDelta, 5)} BTC</p><p>P&L realizado: {money(f.realizedPnl, 8)} USDT</p></div>)}</div>)}
    <h3>4. Saldo no fechamento do sinal</h3><p>{money(d.cash)} USDT + {money(d.quantity, 5)} BTC</p><p>Patrimônio {money(d.equity)} USDT</p><small>{data.paper ? 'Execuções em observações posteriores aparecem na ordem acima; o saldo deste fechamento permanece histórico.' : 'Execuções na abertura seguinte aparecem na ordem acima; o saldo deste fechamento permanece histórico.'}</small>
    {d.orders.flatMap(o => o.fills).filter(f => f.observationId).map(f => <div key={f.id}><p>Preço de referência observado: {money(f.referencePrice ?? 0, 8)} USDT</p><ObservationProof wallet={data.summary.walletId} id={f.observationId!} /></div>)}
  </>}</section>;
}

function ObservationProof({ wallet, id }: { wallet: string; id: string }) {
  const [open, setOpen] = useState(false);
  const result = useQuery({ queryKey: ['trading', wallet, 'observation', id], queryFn: () => tradingApi.observation(wallet, id), enabled: open });
  return <div><button onClick={() => setOpen(!open)}>{open ? 'Ocultar observação pública' : 'Ver observação pública'}</button>{open && <>
    {result.isLoading && <p>Carregando evidência…</p>}{result.error && <p role="alert">Não foi possível carregar a observação.</p>}
    {result.data && <details open><summary>Evento {utc(result.data.eventTime)}</summary><small>SHA-256 {result.data.id}</small><pre>{JSON.stringify(JSON.parse(result.data.rawPayload), null, 2)}</pre></details>}
  </>}</div>;
}
