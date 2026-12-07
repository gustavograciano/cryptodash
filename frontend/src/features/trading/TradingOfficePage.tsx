import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { apiClient } from '@/lib/apiClient';
import { useAuthStore } from '@/stores/authStore';
import type { OfficeSnapshot } from './researchTypes';
import { WorkspaceHeader, stateLabel, tone } from './WorkspaceHeader';
import OfficeBuilding from './OfficeBuilding';
import { utc } from './CandleChart';
import './workspace.css';

export default function TradingOfficePage() {
  const [search, setSearch] = useSearchParams(); const [selected, setSelected] = useState(3);
  const walletId = search.get('wallet'); const token = useAuthStore(s => s.token);
  let session = 'anonymous'; try { session = JSON.parse(atob(token!.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).jti; } catch { /* API remains the authorization boundary. */ }
  const query = useQuery({ queryKey: ['office', session, walletId], queryFn: async () => (await apiClient.get<OfficeSnapshot>('/trading/office', { params: walletId ? { walletId } : undefined })).data, refetchInterval: 10_000 });
  const data = query.data; const floor = data?.floors.find(f => f.number === selected);
  return <div className="workspace-page"><WorkspaceHeader /><main className="office-main">
    <section className="office-intro"><div><h1>Seu escritório<br />de pesquisa.</h1><p>Um andar para cada função.<br />Uma trilha para cada decisão.</p></div><div className="office-context"><label htmlFor="office-wallet">Carteira acompanhada</label><select id="office-wallet" value={data?.selectedWalletId ?? ''} onChange={e => setSearch(e.target.value ? { wallet: e.target.value } : {})}>{!data?.wallets.length && <option value="">Nenhuma carteira virtual</option>}{data?.wallets.map(w => <option key={w.walletId} value={w.walletId}>{w.environment} / {w.strategyVersion} / {w.walletId.slice(0, 6)}</option>)}</select><span>{data ? `Consulta em ${utc(Date.parse(data.observedAt))}` : 'Consultando estado do escritório…'}</span><p>Funções por código. IA generativa não conectada.</p></div></section>
    {query.error && <div className="workspace-error" role="alert">Não foi possível consultar o escritório. <button onClick={() => query.refetch()}>Tentar novamente</button></div>}
    {query.isLoading && <p role="status">Abrindo o escritório e consultando sua sessão…</p>}
    {data && <div className="office-layout"><section className="office-scene" aria-label="Prédio virtual"><OfficeBuilding floors={data.floors} selected={selected} onSelect={setSelected} /><div className="office-scene-caption"><span>Escritório virtual · 16 andares</span><span>Ilustração das funções; estados vindos da API</span></div></section>
      <aside className="office-inspector"><label className="office-floor-select" htmlFor="office-floor">Ir para o andar<select id="office-floor" value={selected} onChange={e => setSelected(Number(e.target.value))}>{data.floors.map(f => <option key={f.number} value={f.number}>{String(f.number).padStart(2, '0')} · {f.name}</option>)}</select></label>
        {floor && <section className="office-floor-detail" aria-labelledby="office-floor-name"><div className="office-floor-heading"><span className="office-number">{String(floor.number).padStart(2, '0')}</span><span className={`workspace-state ${tone(floor.state)}`}>{stateLabel(floor.state)}</span></div><h2 id="office-floor-name">{floor.name}</h2><p className="office-function">{floor.function}</p><h3>{floor.summary}</h3><p className="office-description">{floor.detail}</p><div className="office-mode"><span>Responsável pela função</span><strong>{floor.mode}</strong></div><Link className="workspace-action" to={floor.route}>{floor.actionLabel}</Link></section>}
        <section className="office-ledger-note"><span className="workspace-dot" />Dinheiro real bloqueado<strong>{data.generativeAiCalls} chamadas de IA generativa na mesa</strong><p>Selecione um andar para consultar sua evidência ou abrir a função correspondente.</p></section>
      </aside></div>}
    {data && <section className="office-trail"><div><h2>Da informação ao saldo</h2><p>{data.correlationId ? `Decisão registrada · ${data.correlationId}` : 'A trilha aparece depois da primeira decisão da carteira selecionada.'}</p></div>{data.trail.length ? <ol>{data.trail.map(t => <li key={t.stage}><span className={`workspace-state ${tone(t.state)}`}>{stateLabel(t.state)}</span><h3>{t.stage}</h3><p>{t.evidence}</p>{t.time != null && <time>{utc(t.time)}</time>}</li>)}</ol> : <div className="office-empty-trail"><p>Nenhuma decisão nesta sessão. Crie uma carteira virtual para seguir dado, regra, risco, ordem e conciliação.</p><Link to="/trading">Abrir a mesa virtual</Link></div>}</section>}
    <footer className="workspace-footer"><span>Saldo virtual e Testnet continuam separados. Nenhuma estratégia é promovida automaticamente.</span><Link to="/trading/research">Examinar walk-forward, sensibilidade e bootstrap</Link></footer>
  </main></div>;
}
