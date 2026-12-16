import { NavLink, Outlet } from 'react-router';
import { useAuth, useWorkspace } from '../auth/session';
import { t } from '../i18n/pt-BR';

const NAV: [string, string][] = [
  ['/', t.nav.dashboard],
  ['/transactions', t.nav.transactions],
  ['/accounts', t.nav.accounts],
  ['/recurring', t.nav.recurring],
  ['/categories', t.nav.categories],
  ['/reports', t.nav.reports],
  ['/imports', t.nav.imports],
  ['/settings', t.nav.settings],
];

export function Layout() {
  const { me, logout } = useAuth();
  const { workspace, workspaces, select } = useWorkspace();
  return (
    <div className="shell">
      <a className="skip-link" href="#main">{t.app.skip}</a>
      <header className="topbar">
        <span className="brand" aria-label="Finora">◆ Finora</span>
        <div className="topbar__right">
          <label className="ws-select">
            <span className="sr-only">Workspace ativo</span>
            <select value={workspace.workspaceId} onChange={(e) => select(e.target.value)}>
              {workspaces.map((w) => <option key={w.workspaceId} value={w.workspaceId}>{w.workspaceName}</option>)}
            </select>
          </label>
          <span className="muted small hide-sm">{me?.displayName} · {t.role[workspace.role]}</span>
          <button type="button" className="secondary" onClick={() => void logout()}>Sair</button>
        </div>
      </header>
      <nav className="sidenav" aria-label="Principal">
        <ul>
          {NAV.map(([to, label]) => (
            <li key={to}><NavLink to={to} end={to === '/'}>{label}</NavLink></li>
          ))}
        </ul>
      </nav>
      <main id="main" className="content" tabIndex={-1}>
        <Outlet />
      </main>
    </div>
  );
}
