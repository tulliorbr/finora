import { lazy, Suspense } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { useAuth, WorkspaceProvider } from './auth/session';
import { Layout } from './components/Layout';

const Dashboard = lazy(() => import('./pages/Dashboard'));
const Accounts = lazy(() => import('./pages/Accounts'));
const AccountDetail = lazy(() => import('./pages/AccountDetail'));
const Transactions = lazy(() => import('./pages/Transactions'));
const TransactionDetail = lazy(() => import('./pages/TransactionDetail'));
const Recurring = lazy(() => import('./pages/Recurring'));
const Categories = lazy(() => import('./pages/Categories'));
const Reports = lazy(() => import('./pages/Reports'));
const Imports = lazy(() => import('./pages/Imports'));
const ImportDetail = lazy(() => import('./pages/ImportDetail'));
const Settings = lazy(() => import('./pages/Settings'));
const AcceptInvite = lazy(() => import('./pages/AcceptInvite'));
const Landing = lazy(() => import('./pages/Landing'));
const LoginPage = lazy(() => import('./pages/AuthPages').then((m) => ({ default: m.LoginPage })));
const RegisterPage = lazy(() => import('./pages/AuthPages').then((m) => ({ default: m.RegisterPage })));

const Loading = () => <div className="state state--page" role="status"><span className="spinner" aria-hidden="true" /> Carregando…</div>;

export function App() {
  const { me, loading } = useAuth();
  if (loading) return <Loading />;
  return (
    <BrowserRouter>
      <Suspense fallback={<Loading />}>
        {me ? (
          <WorkspaceProvider fallback={<Loading />}>
            <Routes>
              <Route path="/invite/:token" element={<AcceptInvite />} />
              <Route element={<Layout />}>
                <Route index element={<Dashboard />} />
                <Route path="accounts" element={<Accounts />} />
                <Route path="accounts/:id" element={<AccountDetail />} />
                <Route path="transactions" element={<Transactions />} />
                <Route path="transactions/:id" element={<TransactionDetail />} />
                <Route path="recurring" element={<Recurring />} />
                <Route path="categories" element={<Categories />} />
                <Route path="reports" element={<Reports />} />
                <Route path="imports" element={<Imports />} />
                <Route path="imports/:id" element={<ImportDetail />} />
                <Route path="settings" element={<Settings />} />
                <Route path="login" element={<Navigate to="/" replace />} />
                <Route path="register" element={<Navigate to="/" replace />} />
                <Route path="*" element={<p>Página não encontrada.</p>} />
              </Route>
            </Routes>
          </WorkspaceProvider>
        ) : (
          <Routes>
            <Route path="/" element={<Landing />} />
            <Route path="/register" element={<RegisterPage />} />
            <Route path="/login" element={<LoginPage />} />
            <Route path="*" element={<Navigate to={`/login?next=${encodeURIComponent(location.pathname)}`} replace />} />
          </Routes>
        )}
      </Suspense>
    </BrowserRouter>
  );
}
