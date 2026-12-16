import { test as base, expect, type Locator, type Page } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';

type Gql = <T = Record<string, unknown>>(query: string, variables?: Record<string, unknown>) => Promise<T>;

/**
 * Every test gets a fresh workspace (isolation without resetting the database) selected in the UI,
 * plus a GraphQL helper that talks to the real API with the session cookie.
 */
export const test = base.extend<{ workspaceId: string; gql: Gql }>({
  workspaceId: async ({ page }, use, info) => {
    const res = await page.request.post('/graphql', {
      headers: { 'GraphQL-Preflight': '1' },
      data: { query: 'mutation($n: String!) { createWorkspace(input: { name: $n }) { workspaceView { id } errors { __typename } } }', variables: { n: `E2E ${info.title.slice(0, 40)}` } },
    });
    const body = await res.json();
    const id = body.data?.createWorkspace?.workspaceView?.id as string | undefined;
    if (!id) throw new Error(`createWorkspace failed: ${JSON.stringify(body)}`);
    await page.addInitScript((wid) => localStorage.setItem('finora.workspace', wid), id);
    await use(id);
  },
  gql: async ({ page, workspaceId }, use) => {
    await use(async (query, variables) => {
      const res = await page.request.post('/graphql', {
        headers: { 'GraphQL-Preflight': '1', 'Finora-Workspace-Id': workspaceId },
        data: { query, variables },
      });
      const body = await res.json();
      if (body.errors) throw new Error(JSON.stringify(body.errors));
      return body.data;
    });
  },
});

export { expect };

export async function createAccount(gql: Gql, name: string, initialBalance: string): Promise<string> {
  const d = await gql<{ createAccount: { financialAccount: { id: string } } }>(
    'mutation($k: UUID!, $n: String!, $b: Decimal!) { createAccount(input: { idempotencyKey: $k, name: $n, type: CHECKING, initialBalance: $b }) { financialAccount { id } } }',
    { k: crypto.randomUUID(), n: name, b: initialBalance },
  );
  return d.createAccount.financialAccount.id;
}

export async function balanceOf(gql: Gql, accountId: string): Promise<string> {
  const d = await gql<{ account: { currentBalance: string } }>('query($id: UUID!) { account(id: $id) { currentBalance } }', { id: accountId });
  return d.account.currentBalance;
}

/** NFR-UX-01: WCAG 2.2 AA via axe on the real browser (includes color contrast). */
export async function expectAccessible(page: Page) {
  const result = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
  expect(result.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(', ')}`)).toEqual([]);
}

/** Picks an option in a custom Select (Radix listbox, portaled to <body>) named by its label. */
export async function choose(scope: Page | Locator, label: string, option: string) {
  await scope.getByLabel(label, { exact: true }).click();
  const page = 'goto' in scope ? scope : scope.page();
  await page.getByRole('option', { name: option, exact: true }).click();
}

/** Opens the "Nova movimentação" dialog and fills the common fields. */
export async function fillTransaction(page: Page, opts: { type?: 'Despesa' | 'Receita' | 'Transferência'; amount: string; description?: string; category?: string; planned?: boolean; due?: string }) {
  const dialog = page.getByRole('dialog', { name: 'Nova movimentação' });
  if (opts.type) await dialog.getByLabel(opts.type, { exact: true }).check();
  if (opts.planned) await dialog.getByLabel(/Prevista/).check();
  await dialog.getByLabel('Valor').fill(opts.amount);
  if (opts.description) await dialog.getByLabel(/^Descrição/).fill(opts.description);
  if (opts.category) await choose(dialog, 'Categoria', opts.category);
  if (opts.due) await dialog.getByLabel('Vencimento').fill(opts.due);
  return dialog;
}
