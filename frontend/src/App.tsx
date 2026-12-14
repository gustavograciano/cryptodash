import { lazy, Suspense } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import LoginPage from './features/auth/LoginPage';
import AuthGuard from './features/auth/AuthGuard';
import PortfolioPage from './features/portfolio/PortfolioPage';
const DeterministicDeskPage = lazy(() => import('./features/trading/DeterministicDeskPage'));
const TradingOfficePage = lazy(() => import('./features/trading/office3d/OfficeExperience'));
const AgentOfficePage = lazy(() => import('./features/trading/agentOffice/AgentOfficePage'));
const TradingResearchPage = lazy(() => import('./features/trading/TradingResearchPage'));
const StrategyDeskPage = lazy(() => import('./features/trading/StrategyDeskPage'));
const B3FloorPage = lazy(() => import('./features/trading/b3Floor/B3FloorPage'));

export default function App() {
  return (
    <Suspense fallback={<p role="status">Carregando…</p>}><Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/trading" element={<AuthGuard><DeterministicDeskPage /></AuthGuard>} />
      <Route path="/trading/lab" element={<Navigate to="/trading" replace />} />
      <Route path="/trading/performance" element={<Navigate to="/trading" replace />} />
      <Route path="/trading/signal-financial" element={<Navigate to="/trading" replace />} />
      <Route path="/trading/parallel" element={<Navigate to="/trading" replace />} />
      <Route path="/trading/ai-paper" element={<Navigate to="/trading" replace />} />
      <Route path="/trading/testnet" element={<Navigate to="/trading" replace />} />
      <Route path="/trading/office" element={<AuthGuard><AgentOfficePage /></AuthGuard>} />
      <Route path="/trading/office/b3" element={<AuthGuard><B3FloorPage /></AuthGuard>} />
      <Route path="/trading/office/predio" element={<AuthGuard><TradingOfficePage /></AuthGuard>} />
      <Route path="/trading/agents" element={<AuthGuard><StrategyDeskPage /></AuthGuard>} />
      <Route path="/trading/research" element={<AuthGuard><TradingResearchPage /></AuthGuard>} />
      <Route
        path="/portfolio"
        element={
          <AuthGuard>
            <PortfolioPage />
          </AuthGuard>
        }
      />
      <Route path="*" element={<Navigate to="/portfolio" replace />} />
    </Routes></Suspense>
  );
}
