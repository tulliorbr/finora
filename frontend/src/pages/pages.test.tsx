import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import Dashboard from './Dashboard';
import TransactionDetail from './TransactionDetail';
import ImportDetail from './ImportDetail';
import { expectNoAxeViolations, renderApp, type Handler } from '../test/render';

// All data below is simulated.
const month = (m: number, income: string, expenses: string, partial = false) => ({ __typename: 'MonthPoint', year: 2026, month: m, income, expenses, result: '0', partial });

const dashboard = (accounts: unknown[]) => ({
  dashboardSummary: {
    __typename: 'DashboardSummary', today: '2026-12-15', monthStart: '2026-12-01', monthEnd: '2026-12-31', currency: 'BRL', projectedMonthEndBalance: '4500.00',
    balance: { __typename: 'ConsolidatedBalance', total: '5000.00', assets: '5000.00', liabilities: '0', accounts },
    month: { __typename: 'ResultTotals', income: '3000.00', expenses: '1250.40', result: '1749.60' },
    openUntilMonthEnd: { __typename: 'OpenItems', payableTotal: '500.00', overduePayableTotal: '100.00', receivableTotal: '0', overdueReceivableTotal: '0', payableCount: 2, overduePayableCount: 1, receivableCount: 0, overdueReceivableCount: 0 },
    topExpenseCategories: [{ __typename: 'CategoryShare', categoryId: 'c1', name: 'Moradia', amount: '900.00', percentage: '71.98' }],
    lastSixMonths: [month(7, '3000', '2000'), month(8, '3000', '2100'), month(9, '3000', '1900'), month(10, '3000', '2500'), month(11, '3000', '2200'), month(12, '3000', '1250.40', true)],
  },
});

describe('Dashboard (T-100)', () => {
  it('shows indicators with period, overdue highlight, chart with table view — and passes axe', async () => {
    const user = userEvent.setup();
    const { container } = renderApp(<Dashboard />, {
      handlers: { Dashboard: () => dashboard([{ __typename: 'AccountBalanceLine', accountId: 'a1', name: 'Conta Corrente', type: 'CHECKING', balance: '5000.00' }]) },
    });
    expect(await screen.findByText('Saldo consolidado')).toBeInTheDocument();
    expect(screen.getByText(/01\/12\/2026 a 31\/12\/2026 · regime de caixa/)).toBeInTheDocument();
    expect(screen.getByText(/1 vencidas/)).toBeInTheDocument();
    expect(screen.getByRole('img', { name: /Receitas e despesas/ })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Ver tabela' }));
    const table = screen.getByRole('table');
    expect(within(table).getByText('dez/26*')).toBeInTheDocument();
    expect(within(table).getByText('R$ 1.250,40')).toBeInTheDocument();
    await expectNoAxeViolations(container);
  });

  it('guides first use when there are no accounts (J1)', async () => {
    renderApp(<Dashboard />, { handlers: { Dashboard: () => dashboard([]) } });
    expect(await screen.findByText('Crie sua primeira conta para começar.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Criar conta' })).toHaveAttribute('href', '/accounts?new=1');
  });
});

const tx = {
  __typename: 'Transaction', id: 't1', type: 'EXPENSE', status: 'SETTLED', description: 'Mercado simulado', notes: null, amount: '200.00', reversedAmount: '0', netAmount: '200.00',
  currency: 'BRL', competenceDate: '2026-12-10', dueDate: null, settlementDate: '2026-12-10', cancelReason: null, origin: 'MANUAL', version: 3, isOverdue: false,
  createdAt: '2026-12-10T12:00:00Z', occurrenceIndex: null, isSeriesException: false,
  account: { __typename: 'FinancialAccount', id: 'a1', name: 'Conta Corrente' }, destinationAccount: null,
  category: { __typename: 'Category', id: 'c2', name: 'Mercado', kind: 'EXPENSE' }, series: null,
  createdBy: { __typename: 'Author', displayName: 'Ana Teste' },
  entries: [{
    __typename: 'JournalEntryView', id: 'e1', type: 'SETTLEMENT', effectiveDate: '2026-12-10', competenceDate: '2026-12-10', reason: null, createdAt: '2026-12-10T12:00:00Z',
    postings: [{ __typename: 'PostingView', target: 'Mercado', amount: '200.00' }, { __typename: 'PostingView', target: 'Conta Corrente', amount: '-200.00' }],
  }],
};

const detailHandlers: Record<string, Handler> = {
  TransactionDetail: () => ({ transaction: tx }),
  AccountOptions: () => ({ accounts: { __typename: 'FinancialAccountsConnection', edges: [] } }),
  CategoryOptions: () => ({ categories: [] }),
};

describe('TransactionDetail (T-102, J6)', () => {
  it('shows the immutable entry timeline with debit/credit postings', async () => {
    const { container } = renderApp(<TransactionDetail />, { handlers: detailHandlers, path: '/transactions/:id', route: '/transactions/t1' });
    expect(await screen.findByRole('heading', { name: 'Mercado simulado' })).toBeInTheDocument();
    const timeline = screen.getByRole('region', { name: 'Histórico de lançamentos' });
    expect(within(timeline).getByText('Liquidação')).toBeInTheDocument();
    expect(within(timeline).getByText('débito')).toBeInTheDocument();
    expect(within(timeline).getByText('crédito')).toBeInTheDocument();
    await expectNoAxeViolations(container);
  });

  it('"Corrigir" → "O dinheiro voltou" registers a partial reversal with reason', async () => {
    const user = userEvent.setup();
    const { calls } = renderApp(<TransactionDetail />, {
      handlers: { ...detailHandlers, ReverseTransaction: () => ({ reverseTransaction: { __typename: 'ReverseTransactionPayload', errors: null, transaction: { __typename: 'Transaction', id: 't1', status: 'PARTIALLY_REVERSED', version: 4 } } }) },
      path: '/transactions/:id', route: '/transactions/t1',
    });
    await user.click(await screen.findByRole('button', { name: 'Corrigir' }));
    await user.click(screen.getByRole('button', { name: /O dinheiro voltou/ }));
    const amount = screen.getByLabelText('Valor a estornar');
    await user.clear(amount);
    await user.type(amount, '50,00');
    await user.type(screen.getByLabelText('Motivo'), 'Devolução parcial');
    await user.click(screen.getByRole('button', { name: 'Registrar estorno' }));
    await waitFor(() => expect(calls.some((c) => c.operationName === 'ReverseTransaction')).toBe(true));
    const input = calls.find((c) => c.operationName === 'ReverseTransaction')!.variables.input;
    expect(input).toMatchObject({ transactionId: 't1', expectedVersion: 3, amount: '50.00', reason: 'Devolução parcial' });
  });

  it('shows the concurrency message when someone else changed it (UI-06)', async () => {
    const user = userEvent.setup();
    renderApp(<TransactionDetail />, {
      handlers: { ...detailHandlers, ReclassifyTransaction: () => ({ reclassifyTransaction: { __typename: 'ReclassifyTransactionPayload', transaction: null, errors: [{ __typename: 'ConcurrencyConflictError', code: 'CONCURRENCY_CONFLICT', message: 'Versão desatualizada.', currentVersion: 4 }] } }) },
      path: '/transactions/:id', route: '/transactions/t1',
    });
    await user.click(await screen.findByRole('button', { name: 'Corrigir' }));
    await user.click(screen.getByRole('button', { name: /categoria está errada/ }));
    await user.click(screen.getByRole('button', { name: 'Reclassificar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('alterada por outra pessoa');
  });
});

const row = (id: string, cls: string, amount: string | null, include = true, error: string | null = null) => ({
  __typename: 'ImportRow', id, lineNumber: Number(id.slice(1)), date: '2026-12-01', amount, description: `Linha ${id}`, classification: cls, include, error, categoryId: null, matchedTransactionId: null,
});

const importBatch = (classes: string[]) => ({
  import: {
    __typename: 'ImportBatch', id: 'i1', status: 'PREVIEW_READY', fileName: 'extrato-simulado.csv', rowCount: 3, importedCount: 0, error: null, version: 5,
    expiresAt: '2026-12-16T12:00:00Z', completedAt: null,
    account: { __typename: 'FinancialAccount', id: 'a1', name: 'Conta Corrente', currency: 'BRL' },
    detected: { __typename: 'ImportDetectionView', encoding: 'utf-8', separator: ';', hasHeader: true, header: ['Data', 'Descrição', 'Valor'], columnCount: 3, sample: [] },
    mapping: null,
    summary: { __typename: 'ImportSummary', total: 3, new: 2, duplicates: 0, possibleDuplicates: 0, invalid: 1, included: 2, includedInflows: '1000.00', includedOutflows: '-250.10', imported: 0 },
    rows: {
      __typename: 'ImportRowPage', totalCount: classes.includes('INVALID') ? 1 : 2,
      pageInfo: { __typename: 'PageInfoResult', hasNextPage: false, endCursor: null },
      nodes: classes.includes('INVALID') ? [row('r3', 'INVALID', null, false, 'Data inválida')] : [row('r1', 'NEW', '1000.00'), row('r2', 'NEW', '-250.10')],
    },
  },
});

describe('ImportDetail (T-105, J8)', () => {
  it('previews rows by classification tab and confirms with an idempotency key', async () => {
    const user = userEvent.setup();
    const { calls, container } = renderApp(<ImportDetail />, {
      handlers: {
        ImportDetail: (v) => importBatch(v.classes as string[]),
        CategoryOptions: () => ({ categories: [] }),
        ConfirmImport: () => ({ confirmImport: { __typename: 'ConfirmImportPayload', errors: null, importBatch: { __typename: 'ImportBatch', id: 'i1', status: 'IMPORTING', version: 6 } } }),
      },
      path: '/imports/:id', route: '/imports/i1',
    });
    expect(await screen.findByText('Linha r1')).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Novas (2)' })).toHaveAttribute('aria-selected', 'true');
    await user.click(screen.getByRole('tab', { name: 'Inválidas (1)' }));
    expect(await screen.findByText(/Data inválida/)).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'Incluir linha 3' })).toBeDisabled();
    await expectNoAxeViolations(container);
    await user.click(screen.getByRole('button', { name: 'Confirmar 2 movimentações' }));
    await waitFor(() => expect(calls.some((c) => c.operationName === 'ConfirmImport')).toBe(true));
    const input = calls.find((c) => c.operationName === 'ConfirmImport')!.variables.input as Record<string, unknown>;
    expect(input).toMatchObject({ importId: 'i1', expectedVersion: 5 });
    expect(input.idempotencyKey).toEqual(expect.any(String));
  });
});
