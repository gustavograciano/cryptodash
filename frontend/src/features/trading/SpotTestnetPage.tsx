import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { isAxiosError } from 'axios';
import { apiClient } from '@/lib/apiClient';
import { money, utc } from './CandleChart';
import './trading.css';

type Trade = { exchangeTradeId: number; time: number; price: number; quantity: number; quoteQuantity: number; commission: number; commissionAsset: string; source: string };
type Order = { id: string; clientOrderId: string; exchangeOrderId?: number; side: string; type: string; status: string; reason: string; quantity: number; price: number; stopPrice: number; executedQuantity: number; cancelRequested: boolean; createdAt: string; trades: Trade[]; riskSnapshotJson: string };
type Status = { enabled: boolean; credentialsPresent: boolean; realMoneyEnabled: boolean; environment: string; state: string; reason: string; paused: boolean; reconciledAt?: string; managedBtc: number; balances: { asset: string; free: number; locked: number }[]; orders: Order[]; protectionState: string };
const active = (o: Order) => ['Prepared', 'Unknown', 'NEW', 'PARTIALLY_FILLED', 'PENDING_CANCEL'].includes(o.status);
const stateLabel: Record<string, string> = { Disabled: 'Desabilitada', MissingCredentials: 'Credenciais de teste ausentes', NotConnected: 'Não conectada', Recovering: 'Conferindo ordens e saldos', Unknown: 'Envio incerto: investigar', Conflict: 'Divergência: investigar', Ready: 'Conferida', Stale: 'Conciliação atrasada' };

export default function SpotTestnetPage() {
  const cache = useQueryClient();
  const query = useQuery({ queryKey: ['spot-testnet'], queryFn: async () => (await apiClient.get<Status>('/trading/testnet')).data, refetchInterval: 10_000 });
  const [side, setSide] = useState('BUY'); const [type, setType] = useState('LIMIT');
  const [quantity, setQuantity] = useState(''); const [price, setPrice] = useState(''); const [stopPrice, setStopPrice] = useState('');
  const [key, setKey] = useState(() => crypto.randomUUID());
  const mutation = useMutation({ mutationFn: async ({ path, body }: { path: string; body?: object }) =>
    (await apiClient.post<Status>(`/trading/testnet/${path}`, body, { timeout: 120_000 })).data,
    onSuccess: data => { cache.setQueryData(['spot-testnet'], data); setKey(crypto.randomUUID()); } });
  const d = query.data; const error = mutation.error ?? query.error;
  const available = !!d?.enabled && !!d.credentialsPresent;
  const canOrder = available && d?.state === 'Ready' && !(side === 'BUY' && d.paused) && !mutation.isPending;
  return <div className="quant-shell"><aside className="quant-sidebar"><Link className="quant-brand" to="/trading">CriptoDash <span>Quant</span></Link><p>Mesa quantitativa</p>
    <nav aria-label="Navegação da mesa"><Link to="/trading/office">Escritório virtual</Link><Link to="/trading">Mesa de operações</Link><Link to="/trading/lab">Laboratório de estratégias</Link><Link to="/trading/research">Validação quantitativa</Link><Link to="/trading/performance">Desempenho</Link><Link to="/trading/testnet" aria-current="page">Binance Spot Testnet</Link><Link to="/portfolio">Carteira pessoal</Link></nav></aside>
    <main className="quant-main"><header className="quant-top"><div><span className="quant-badge">Testnet · Ativos de teste</span><h1>Binance Spot Testnet</h1><p>BTC/USDT · Ordens explícitas de aceite · UTC</p></div></header>
      {query.isLoading && <p role="status">Consultando configuração da Testnet…</p>}
      {error && <p role="alert" className="quant-error">{isAxiosError(error) ? error.response?.data?.error ?? 'API indisponível. Consulte o estado antes de repetir.' : error.message}</p>}
      {d && <><section className="quant-riskbar" aria-label="Estado da Testnet"><div><strong>{stateLabel[d.state] ?? d.state}</strong><span>{d.reason}</span></div><div><span>Entradas</span><strong>{d.paused ? 'Pausadas' : 'Habilitadas na Testnet'}</strong></div>
        <button className="quant-emergency" disabled={!available || mutation.isPending || d.paused && d.state !== 'Ready'} onClick={() => mutation.mutate({ path: 'pause', body: { paused: !d.paused } })}>{d.paused ? 'Retomar Testnet após conciliação' : 'Pausar entradas Testnet'}</button></section>
        <section className="quant-panel quant-inset quant-paper-health"><h2>Conexão isolada</h2><p>Somente testnet.binance.vision. O saldo paper e a carteira pessoal permanecem separados. As estratégias não enviam ordens para esta sessão automaticamente.</p>
          {!available && <p>O servidor precisa de credenciais exclusivas da <a href="https://testnet.binance.vision/" target="_blank" rel="noreferrer">Spot Testnet</a> e do adaptador habilitado. Configure-as somente no servidor; esta tela não recebe chaves.</p>}
          <div className="quant-actions"><button disabled={!available || mutation.isPending} onClick={() => mutation.mutate({ path: 'connect' })}>Conectar e conferir Testnet</button><button disabled={!available || !d.reconciledAt || mutation.isPending} onClick={() => mutation.mutate({ path: 'reconcile' })}>Conferir ordens e saldos</button></div>
          <dl className="quant-metrics"><div><dt>Última conciliação UTC</dt><dd>{d.reconciledAt ? utc(Date.parse(d.reconciledAt)) : 'Pendente'}</dd></div><div><dt>BTC adquirido nesta sessão, líquido de taxas em BTC</dt><dd>{money(d.managedBtc, 8)}</dd></div></dl>
          <p>{d.protectionState}</p>
          <p>Uma resposta incerta exige consulta pelo identificador persistido. A pausa solicita cancelamento das entradas em trânsito; uma ordem incerta ainda pode executar até o cancelamento ser confirmado.</p></section>
        <div className="quant-grid"><section className="quant-panel quant-inset"><h2>Ordem de teste</h2><p>Limites por ordem, exposição, orçamento e quantidade diária são aplicados no servidor. Vendas usam apenas BTC adquirido nesta sessão. Uma proteção só é confirmada após aceite da bolsa.</p>
          <form onSubmit={e => { e.preventDefault(); mutation.mutate({ path: 'orders', body: { idempotencyKey: key, side, type, quantity: Number(quantity), price: type === 'LIMIT' ? Number(price) : 0, stopPrice: ['STOP_LOSS', 'TAKE_PROFIT'].includes(type) ? Number(stopPrice) : 0 } }); }}>
            <div className="quant-fields"><label>Lado<select value={side} onChange={e => setSide(e.target.value)}><option value="BUY">Comprar na Testnet</option><option value="SELL">Vender na Testnet</option></select></label>
              <label>Tipo<select value={type} onChange={e => setType(e.target.value)}><option>LIMIT</option><option>MARKET</option><option>STOP_LOSS</option><option>TAKE_PROFIT</option></select></label>
              <label>Quantidade BTC<input required type="number" min="0.00000001" step="any" value={quantity} onChange={e => setQuantity(e.target.value)} /></label>
              {type === 'LIMIT' && <label>Preço limite USDT<input required type="number" min="0.01" step="any" value={price} onChange={e => setPrice(e.target.value)} /></label>}
              {['STOP_LOSS', 'TAKE_PROFIT'].includes(type) && <label>Gatilho USDT<input required type="number" min="0.01" step="any" value={stopPrice} onChange={e => setStopPrice(e.target.value)} /></label>}</div>
            <button disabled={!canOrder} type="submit">Enviar ordem somente à Testnet</button></form><p>Stops e alvos individuais reservam quantidade separadamente. Não há OCO neste incremento. Ordens MARKET não garantem preço; stop a mercado também pode executar além do gatilho.</p></section>
          <section className="quant-panel quant-inset"><h2>Saldos da conta de teste</h2><div className="quant-table-scroll"><table><thead><tr><th>Ativo</th><th>Livre</th><th>Bloqueado</th></tr></thead><tbody>{d.balances.filter(b => b.free || b.locked).map(b => <tr key={b.asset}><td>{b.asset}</td><td>{money(b.free, 8)}</td><td>{money(b.locked, 8)}</td></tr>)}</tbody></table></div>{!d.balances.length && <p>Nenhum saldo consultado.</p>}</section></div>
        <section className="quant-panel quant-inset quant-paper-health"><h2>Intenções, ordens e execuções</h2>{!d.orders.length && <p>Nenhuma intenção enviada nesta sessão.</p>}{d.orders.map(o => <details key={o.id}><summary>{o.side} {o.type} · {o.status} · {money(o.executedQuantity, 8)} / {money(o.quantity, 8)} BTC</summary>
          <p>Client ID: {o.clientOrderId} · Ordem Binance: {o.exchangeOrderId ?? 'Ainda desconhecida'}</p><p>{o.reason}</p><p>Preço limite: {money(o.price)} USDT · Gatilho: {money(o.stopPrice)} USDT</p>
          <details><summary>Filtros e limites na autorização</summary><pre>{JSON.stringify(JSON.parse(o.riskSnapshotJson), null, 2)}</pre></details>
          {active(o) && <button disabled={mutation.isPending} onClick={() => mutation.mutate({ path: `orders/${o.id}/cancel` })}>{o.cancelRequested ? 'Consultar cancelamento solicitado' : 'Solicitar cancelamento Testnet'}</button>}
          {o.trades.map(t => <p key={t.exchangeTradeId}>Trade {t.exchangeTradeId} · {utc(t.time)} · {money(t.quantity, 8)} BTC a {money(t.price)} USDT · Valor {money(t.quoteQuantity, 8)} USDT · Taxa {money(t.commission, 8)} {t.commissionAsset} · Fonte {t.source}</p>)}</details>)}</section></>}
      {mutation.isPending && <p role="status">Aguardando a Testnet e persistindo o resultado…</p>}
      <footer className="quant-footer">Dinheiro real desabilitado. Todos os envios desta tela usam exclusivamente a Spot Testnet, com ativos de teste. Sem depósitos ou saques pelo CriptoDash.</footer>
    </main></div>;
}
