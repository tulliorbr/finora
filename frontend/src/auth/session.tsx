import { createContext, use, useCallback, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useApolloClient, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import { getJson, postJson, refreshCsrf } from '../lib/rest';
import { setActiveWorkspace, setUnauthenticatedHandler } from '../apollo/client';

export type Me = { id: string; displayName: string; email: string };

type AuthState = {
  me: Me | null;
  loading: boolean;
  login: (email: string, password: string, rememberMe: boolean) => Promise<void>;
  register: (displayName: string, email: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
};

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const client = useApolloClient();
  const [me, setMe] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let cancelled = false;
    getJson<Me>('/api/auth/me')
      .then((u) => !cancelled && setMe(u))
      .catch(() => !cancelled && setMe(null))
      .finally(() => !cancelled && setLoading(false));
    setUnauthenticatedHandler(() => setMe(null));
    return () => {
      cancelled = true;
    };
  }, []);

  const login = useCallback(async (email: string, password: string, rememberMe: boolean) => {
    const user = await postJson<Me>('/api/auth/login', { email, password, rememberMe });
    await refreshCsrf(); // antiforgery tokens are bound to the authenticated identity
    await client.clearStore();
    setMe(user);
  }, [client]);

  const register = useCallback(async (displayName: string, email: string, password: string) => {
    await postJson('/api/auth/register', { displayName, email, password });
    await login(email, password, false);
  }, [login]);

  const logout = useCallback(async () => {
    await postJson('/api/auth/logout', {});
    setActiveWorkspace(null);
    await client.clearStore();
    await refreshCsrf();
    setMe(null);
  }, [client]);

  const value = useMemo(() => ({ me, loading, login, register, logout }), [me, loading, login, register, logout]);
  return <AuthContext value={value}>{children}</AuthContext>;
}

export function useAuth(): AuthState {
  const ctx = use(AuthContext);
  if (!ctx) throw new Error('useAuth outside AuthProvider');
  return ctx;
}

export const ViewerQuery = graphql(`
  query Viewer {
    viewer { id displayName email workspaces { workspaceId workspaceName currency timeZone role } }
  }
`);

export type Workspace = { workspaceId: string; workspaceName: string; currency: string; timeZone: string; role: 'OWNER' | 'ADMIN' | 'EDITOR' | 'VIEWER' };

type WorkspaceState = {
  workspace: Workspace;
  workspaces: Workspace[];
  select: (id: string) => void;
  canWrite: boolean;
  canManage: boolean;
  refetch: () => Promise<unknown>;
};

const WorkspaceContext = createContext<WorkspaceState | null>(null);
const STORAGE_KEY = 'finora.workspace';

export function WorkspaceProvider({ children, fallback }: { children: ReactNode; fallback: ReactNode }) {
  const client = useApolloClient();
  const { data, refetch } = useQuery(ViewerQuery, { fetchPolicy: 'network-only' });
  const [selected, setSelected] = useState<string | null>(() => localStorage.getItem(STORAGE_KEY));
  const workspaces = useMemo(() => (data?.viewer.workspaces ?? []) as Workspace[], [data]);
  const workspace = workspaces.find((w) => w.workspaceId === selected) ?? workspaces[0];

  // The header must be set before any child query runs.
  setActiveWorkspace(workspace?.workspaceId ?? null);

  const select = useCallback((id: string) => {
    localStorage.setItem(STORAGE_KEY, id);
    setActiveWorkspace(id);
    setSelected(id);
    void client.resetStore();
  }, [client]);

  const value = useMemo<WorkspaceState | null>(() => workspace ? {
    workspace,
    workspaces,
    select,
    canWrite: workspace.role !== 'VIEWER',
    canManage: workspace.role === 'OWNER' || workspace.role === 'ADMIN',
    refetch,
  } : null, [workspace, workspaces, select, refetch]);

  if (!value) return <>{fallback}</>;
  return <WorkspaceContext value={value}>{children}</WorkspaceContext>;
}

export function useWorkspace(): WorkspaceState {
  const ctx = use(WorkspaceContext);
  if (!ctx) throw new Error('useWorkspace outside WorkspaceProvider');
  return ctx;
}
