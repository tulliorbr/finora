import type { ReactElement } from 'react';
import { render, screen } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { ApolloClient, ApolloLink, InMemoryCache } from '@apollo/client';
import { ApolloProvider } from '@apollo/client/react';
import { Observable } from 'rxjs';
import { MemoryRouter, Route, Routes } from 'react-router';
import axe from 'axe-core';
import { ToastProvider } from '../components/toast';
import { WorkspaceProvider } from '../auth/session';
import possibleTypes from '../gql/possibleTypes';

export type Call = { operationName: string; variables: Record<string, unknown> };
export type Handler = (variables: Record<string, unknown>, call: number) => unknown | Promise<unknown>;

export const workspaceFixture = {
  workspaceId: '11111111-1111-4111-8111-111111111111', workspaceName: 'Pessoal (simulado)', currency: 'BRL', timeZone: 'America/Sao_Paulo', role: 'OWNER',
};

/** Apollo link that answers by operation name and records every request (incl. variables). */
export function createTestClient(handlers: Record<string, Handler>) {
  const calls: Call[] = [];
  const counts = new Map<string, number>();
  const link = new ApolloLink((operation) => new Observable((observer) => {
    const name = operation.operationName ?? '';
    calls.push({ operationName: name, variables: operation.variables });
    const n = (counts.get(name) ?? 0) + 1;
    counts.set(name, n);
    const handler = handlers[name] ?? (name === 'Viewer' ? () => ({ viewer: { __typename: 'Viewer', id: 'u1', displayName: 'Ana Teste', email: 'ana@exemplo.test', workspaces: [{ __typename: 'WorkspaceMembership', ...workspaceFixture }] } }) : undefined);
    if (!handler) {
      observer.error(new Error(`No mock for ${name}`));
      return;
    }
    Promise.resolve(handler(operation.variables, n))
      .then((data) => { observer.next({ data: data as Record<string, unknown> }); observer.complete(); })
      .catch((e: unknown) => observer.error(e));
  }));
  const client = new ApolloClient({ link, cache: new InMemoryCache({ possibleTypes: possibleTypes.possibleTypes, typePolicies: { DashboardSummary: { keyFields: false }, FinancialReport: { keyFields: false } } }) });
  return { client, calls };
}

export function renderApp(ui: ReactElement, { handlers = {}, path = '/', route = '/' }: { handlers?: Record<string, Handler>; path?: string; route?: string } = {}) {
  const { client, calls } = createTestClient(handlers);
  const utils = render(
    <ApolloProvider client={client}>
      <ToastProvider>
        <MemoryRouter initialEntries={[route]}>
          <WorkspaceProvider fallback={<p>carregando workspace</p>}>
            <Routes><Route path={path} element={ui} /></Routes>
          </WorkspaceProvider>
        </MemoryRouter>
      </ToastProvider>
    </ApolloProvider>,
  );
  return { ...utils, calls, client };
}

/** NFR-UX-01: fails on any WCAG 2.x A/AA violation found by axe in the rendered DOM. */
export async function expectNoAxeViolations(container: Element) {
  const result = await axe.run(container, {
    runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] },
    rules: { 'color-contrast': { enabled: false } }, // jsdom has no layout/computed colors; contrast is checked in E2E.
  });
  const summary = result.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`);
  if (summary.length) throw new Error(`axe violations:\n${summary.join('\n')}`);
}

/** Picks an option in a custom Select (Radix listbox) identified by its label. */
export async function chooseOption(user: UserEvent, label: string, option: string) {
  await user.click(screen.getByLabelText(label));
  await user.click(await screen.findByRole('option', { name: option }));
}
