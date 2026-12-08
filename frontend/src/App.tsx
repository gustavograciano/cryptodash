import { lazy, Suspense } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import LoginPage from './features/auth/LoginPage';
import AuthGuard from './features/auth/AuthGuard';
import PortfolioPage from './features/portfolio/PortfolioPage';
const ParallelPaperPage = lazy(() => import('./features/trading/ParallelPaperPage'));
const AiPaperPage = lazy(() => import('./features/trading/AiPaperPage'));
const TradingPage = lazy(() => import('./features/trading/TradingPage'));
const SpotTestnetPage = lazy(() => import('./features/trading/SpotTestnetPage'));
const TradingOfficePage = lazy(() => import('./features/trading/office3d/OfficeExperience'));
const TradingResearchPage = lazy(() => import('./features/trading/TradingResearchPage'));

export default function App() {
  return (
    <Suspense fallback={<p role="status">Carregando…</p>}><Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/trading" element={<AuthGuard><TradingPage /></AuthGuard>} />
      <Route path="/trading/lab" element={<AuthGuard><TradingPage view="lab" /></AuthGuard>} />
      <Route path="/trading/performance" element={<AuthGuard><TradingPage view="performance" /></AuthGuard>} />
      <Route path="/trading/signal-financial" element={<AuthGuard><ParallelPaperPage version="v2" /></AuthGuard>} />
      <Route path="/trading/parallel" element={<AuthGuard><ParallelPaperPage /></AuthGuard>} />
      <Route path="/trading/ai-paper" element={<AuthGuard><AiPaperPage /></AuthGuard>} />
      <Route path="/trading/testnet" element={<AuthGuard><SpotTestnetPage /></AuthGuard>} />
      <Route path="/trading/office" element={<AuthGuard><TradingOfficePage /></AuthGuard>} />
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
