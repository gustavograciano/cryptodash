import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { apiClient } from '@/lib/apiClient';
import './workspace.css';

type Status = { phase: string; candidate: string; realMoneyEnabled: boolean; paperActivationAllowed: boolean; holdoutState: string; holdoutCriterion: string; retiredStrategies: string[]; aiRole: string };
type Wallet = { walletId: string; strategyVersion: string; equity: number; realizedPnl: number; fees: number; symbol: string; interval: string };
export default function DeterministicDeskPage() {
  const status = useQuery({ queryKey: ['deterministic-status'], queryFn: async () => (await apiClient.get<Status>('/trading/deterministic')).data });
  const wallets = useQuery({ queryKey: ['historical-wallets'], queryFn: async () => (await apiClient.get<Wallet[]>('/trading/wallets')).data });
  const digest = useQuery({ queryKey: ['descriptive-daily-digest'], queryFn: async () => (await apiClient.get<{ state: string; text?: string; actualUsd?: number; reservedUsd?: number }>('/trading/deterministic/digest')).data });
  const money = (v: number) => v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  return <main style={{ maxWidth: 1120, margin: '2rem auto', padding: '1rem', color: '#e2e8f0' }}>
    <nav><Link to="/portfolio">Portfólio</Link> · <Link to="/trading/agents">Mesa de 10 agentes</Link> · <Link to="/trading/office">Escritório visual</Link> · <Link to="/trading/research">Histórico de pesquisa</Link></nav>
    <p>CRIPTODASH · MESA QUANTITATIVA</p><h1>Uma regra. Evidências antes de operar.</h1>
    <p role="status">Dinheiro real desabilitado · Testnet bloqueada · Candidata em pré-registro</p>
    {status.isError && <p role="alert">Não foi possível consultar o estado. Nenhuma operação foi autorizada.</p>}
    <section><h2>BTC · Momentum de 60 dias</h2><p>Decisão diária no fechamento UTC. Compra quando o fechamento supera o de 60 barras antes; caso contrário permanece em caixa. Execução na abertura seguinte, somente long/flat, sem alavancagem.</p>
      <p>O holdout continua fechado. A candidata não está liberada para paper prospectivo. A IA não gera sinais, não aprova e não veta ordens.</p>
      {status.data && <><p>Critério: {status.data.holdoutCriterion}</p><p>Estado: {status.data.holdoutState}</p></>}
    </section>
    <section><h2>Experimentos de 15 minutos</h2><p>Original, Nova/Lyra v1 e v2 terminam em 15/12/2026 às 17h49 (São Paulo), sem prorrogação. Os executáveis congelados permanecem separados até o encerramento. O relatório final deduz a IA e separa o resultado realizado da valorização do BTC.</p>
      <p>Nenhuma nova variante intradiária pode ser criada nesta versão.</p>
      <table><thead><tr><th>Carteira histórica</th><th>Mercado</th><th>Patrimônio</th><th>Realizado</th><th>Taxas</th></tr></thead><tbody>{wallets.data?.map(w => <tr key={w.walletId}><td>{w.strategyVersion} · {w.walletId.slice(0,8)}</td><td>{w.symbol} / {w.interval}</td><td>{money(w.equity)}</td><td>{money(w.realizedPnl)}</td><td>{money(w.fees)}</td></tr>)}</tbody></table>
      {!wallets.data?.length && <p>Este banco não contém carteiras históricas. Os três experimentos locais têm bancos próprios.</p>}
    </section><section><h2>Resumo diário e custos</h2><p>Execução determinística: US$ 0 de IA. Resumo descritivo diário separado, desativado por padrão, com envelope próprio de US$ 0,01/dia. Teto global autorizado: US$ 10/dia UTC, compartilhado com os testes existentes.</p>
      {digest.data?.text ? <p style={{whiteSpace:'pre-wrap'}}>{digest.data.text}</p> : <p>Nenhum resumo gerado nesta versão. Nenhuma chamada paga é feita ao abrir esta página.</p>}
      {digest.data && <p>Estado do resumo: {digest.data.state} · custo confirmado: US$ {(digest.data.actualUsd ?? 0).toFixed(6)} · reserva incerta: US$ {(digest.data.reservedUsd ?? 0).toFixed(6)}</p>}
      <p>As estratégias reprovadas ficam no histórico. O escritório 3D apenas apresenta registros; seus robôs não controlam a conta.</p></section>
  </main>;
}
