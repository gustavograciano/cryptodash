import { Link } from 'react-router-dom';
import type { WalletDesk } from './crewTypes';

const n = (value: number) => value.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 6 });
const pct = (value: number) => `${(value * 100).toLocaleString('pt-BR', { maximumFractionDigits: 3 })}%`;
export default function WalletDeskPanel({ desk, limits = false }: { desk: WalletDesk; limits?: boolean }) {
  const p = desk.parameters; const currency = desk.symbol.endsWith('BRL') ? 'BRL' : 'USDT';
  return <section className="wallet-desk-panel" aria-label={limits ? 'Limites desta carteira' : 'Resultado desta carteira'}>
    <div className="wallet-desk-identity"><strong>{desk.environment} · {desk.symbol} / {desk.interval}</strong><span>{desk.strategyVersion}</span><small>Carteira {desk.walletId}</small></div>
    {limits ? <>
      <h3>Parâmetros da carteira</h3><dl className="wallet-desk-values">
        <div><dt>Médias rápida / lenta</dt><dd>{p.fastPeriod} / {p.slowPeriod}</dd></div>
        {desk.strategyVersion === 'mean-reversion-v1' && <div><dt>Banda de reversão</dt><dd>{pct(p.meanReversionBand)}</dd></div>}
        <div><dt>Stop / alvo</dt><dd>{pct(p.stopFraction)} / {pct(p.targetFraction)}</dd></div>
        <div><dt>Perda por operação</dt><dd>{pct(p.maxTradeLossFraction)}</dd></div>
        <div><dt>Drawdown máximo</dt><dd>{pct(p.maxDrawdownFraction)}</dd></div>
        <div><dt>Exposição da carteira</dt><dd>{pct(p.maxExposureFraction)}</dd></div>
        <div><dt>Perda diária configurada</dt><dd>{pct(p.maxDailyLossFraction)}</dd></div>
        <div><dt>Ordens/dia configuradas</dt><dd>{p.maxOrdersPerDay}</dd></div>
        <div><dt>Comissão / slippage</dt><dd>{pct(p.feeRate)} / {pct(p.slippageRate)}</dd></div>
        <div><dt>Passo de quantidade / preço</dt><dd>{p.quantityStep} / {p.priceTick}</dd></div>
        <div><dt>Valor mínimo de ordem</dt><dd>{n(p.minNotional)} {currency}</dd></div>
        <div><dt>Exposição ainda disponível</dt><dd>{n(desk.remainingExposure)} {currency}</dd></div>
      </dl><p className="wallet-desk-note">Parâmetros fixados na criação. Stop e alvo são simulados pelo motor virtual.</p>
      <h3>Limites compartilhados da conta</h3><dl className="wallet-desk-values">
        <div><dt>Exposição usada / limite</dt><dd>{n(desk.accountExposure)} / {n(desk.accountExposureLimit)} {currency}</dd></div>
        <div><dt>Perda e risco diário</dt><dd>{n(desk.accountDailyLossLimit)} {currency}</dd></div>
        <div><dt>Teto efetivo de ordens/dia</dt><dd>{desk.accountMaxOrdersPerDay}</dd></div>
        <div><dt>Pausa da conta</dt><dd>{desk.accountPaused ? 'Ativa' : 'Inativa'}</dd></div>
      </dl><p className="wallet-desk-note">A pausa alcança todas as carteiras desta conta. O motor aplica o limite agregado mais restritivo.</p>
      <small className="wallet-desk-version">Conta {desk.accountId}<br />Versão dos parâmetros {desk.parameterVersion}</small>
    </> : <>
      <div className="crew-desk-result"><span>Resultado líquido total</span><strong>{n(desk.totalPnl)} {currency}</strong><p>Realizado e não realizado desta carteira, conforme o motor. Custos já incluídos.</p></div>
      <dl className="wallet-desk-values">
        <div><dt>Capital inicial</dt><dd>{n(desk.initialCash)} {currency}</dd></div><div><dt>Patrimônio</dt><dd>{n(desk.equity)} {currency}</dd></div>
        <div><dt>Resultado realizado</dt><dd>{n(desk.realizedPnl)} {currency}</dd></div><div><dt>Não realizado</dt><dd>{n(desk.unrealizedPnl)} {currency}</dd></div>
        <div><dt>Comissões acumuladas</dt><dd>{n(desk.fees)} {currency}</dd></div><div><dt>Caixa livre / reservado</dt><dd>{n(desk.freeCash)} / {n(desk.lockedCash)} {currency}</dd></div>
        <div><dt>BTC livre / reservado</dt><dd>{desk.freeQuantity.toLocaleString('pt-BR', { maximumFractionDigits: 8 })} / {desk.lockedQuantity.toLocaleString('pt-BR', { maximumFractionDigits: 8 })}</dd></div>
      </dl><small className="wallet-desk-version">Atualização do motor: {new Date(desk.updatedAt).toLocaleString('pt-BR')}</small>
    </>}
    <Link className="crew-follow" to={desk.strategyVersion === 'news-memory-paper-v1' ? '/trading/ai-paper' : `/trading?wallet=${desk.walletId}`} >Abrir carteira e execuções</Link>
  </section>;
}
