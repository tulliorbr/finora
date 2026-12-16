import { useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import * as DM from '@radix-ui/react-dropdown-menu';
import {
  ArrowLeftRight, BarChart3, ChevronsUpDown, FolderTree, LayoutDashboard, LogOut, Menu, Repeat, Settings, Upload, Wallet, X,
} from 'lucide-react';
import { useAuth, useWorkspace } from '../auth/session';
import { t } from '../i18n/pt-BR';
import { Logo } from './Logo';
import { Select } from './Select';

const NAV = [
  { to: '/', label: t.nav.dashboard, icon: LayoutDashboard },
  { to: '/transactions', label: t.nav.transactions, icon: ArrowLeftRight },
  { to: '/accounts', label: t.nav.accounts, icon: Wallet },
  { to: '/recurring', label: t.nav.recurring, icon: Repeat },
  { to: '/categories', label: t.nav.categories, icon: FolderTree },
  { to: '/reports', label: t.nav.reports, icon: BarChart3 },
  { to: '/imports', label: t.nav.imports, icon: Upload },
  { to: '/settings', label: t.nav.settings, icon: Settings },
];

const initials = (name?: string) => (name ?? '?').split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('');

export function Layout() {
  const { me, logout } = useAuth();
  const { workspace, workspaces, select } = useWorkspace();
  const [menuOpen, setMenuOpen] = useState(false);
  const { pathname } = useLocation();
  const [menuPath, setMenuPath] = useState(pathname);
  if (menuPath !== pathname) { // navigating closes the mobile menu
    setMenuPath(pathname);
    setMenuOpen(false);
  }

  return (
    <div className={`shell ${menuOpen ? 'shell--menu-open' : ''}`}>
      <a className="skip-link" href="#main">{t.app.skip}</a>
      <header className="mobilebar">
        <Logo size={26} />
        <button type="button" className="icon-button" aria-expanded={menuOpen} aria-controls="sidebar" onClick={() => setMenuOpen((o) => !o)}>
          {menuOpen ? <X size={22} aria-hidden="true" /> : <Menu size={22} aria-hidden="true" />}
          <span className="sr-only">{menuOpen ? 'Fechar menu' : 'Abrir menu'}</span>
        </button>
      </header>
      <aside className="sidebar" id="sidebar">
        <div className="sidebar__brand"><Logo /></div>
        <div className="sidebar__workspace">
          <label className="sidebar__caption" htmlFor="ws-switch">Workspace</label>
          <Select id="ws-switch" value={workspace.workspaceId} onChange={select} className="select__trigger--sidebar"
            options={workspaces.map((w) => ({ value: w.workspaceId, label: w.workspaceName }))} />
        </div>
        <nav className="sidenav" aria-label="Principal">
          <ul>
            {NAV.map(({ to, label, icon: Icon }) => (
              <li key={to}>
                <NavLink to={to} end={to === '/'}>
                  <Icon size={18} aria-hidden="true" />
                  <span>{label}</span>
                </NavLink>
              </li>
            ))}
          </ul>
        </nav>
        <DM.Root>
          <DM.Trigger className="usercard">
            <span className="avatar" aria-hidden="true">{initials(me?.displayName)}</span>
            <span className="usercard__text">
              <span className="usercard__name">{me?.displayName}</span>
              <span className="usercard__role">{t.role[workspace.role]}</span>
            </span>
            <ChevronsUpDown size={16} aria-hidden="true" />
          </DM.Trigger>
          <DM.Portal>
            <DM.Content className="menu" side="top" align="start" sideOffset={8}>
              <DM.Label className="menu__label">{me?.email}</DM.Label>
              <DM.Separator className="menu__separator" />
              <DM.Item className="menu__item" onSelect={() => void logout()}>
                <LogOut size={16} aria-hidden="true" /> Sair
              </DM.Item>
            </DM.Content>
          </DM.Portal>
        </DM.Root>
      </aside>
      {menuOpen && <div className="scrim" aria-hidden="true" onClick={() => setMenuOpen(false)} />}
      <main id="main" className="content" tabIndex={-1}>
        <Outlet />
      </main>
    </div>
  );
}
