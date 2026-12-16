import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { TransactionForm } from './TransactionForm';
import { chooseOption, expectNoAxeViolations, renderApp, type Handler } from '../test/render';

const ACCOUNT = { __typename: 'FinancialAccount', id: 'a1', name: 'Conta Corrente', type: 'CHECKING', currency: 'BRL', currentBalance: '100.00', version: 1 };
const CATEGORIES = [
  { __typename: 'Category', id: 'c1', name: 'Alimentação', kind: 'EXPENSE', parentId: null, status: 'ACTIVE' },
  { __typename: 'Category', id: 'c2', name: 'Mercado', kind: 'EXPENSE', parentId: 'c1', status: 'ACTIVE' },
  { __typename: 'Category', id: 'c3', name: 'Salário', kind: 'INCOME', parentId: null, status: 'ACTIVE' },
];

const base: Record<string, Handler> = {
  AccountOptions: () => ({ accounts: { __typename: 'FinancialAccountsConnection', edges: [{ __typename: 'FinancialAccountsEdge', node: ACCOUNT }] } }),
  CategoryOptions: () => ({ categories: CATEGORIES }),
};

const created = (status = 'SETTLED') => ({
  createTransaction: { __typename: 'CreateTransactionPayload', errors: null, transaction: { __typename: 'Transaction', id: 't1', status, amount: '12.34', version: 1, type: 'EXPENSE' } },
});

// The only account is preselected once options load.
const accountLoaded = () => waitFor(() => expect(screen.getByLabelText(/^Conta( de origem)?$/)).toHaveTextContent('Conta Corrente'));

async function fill(user: ReturnType<typeof userEvent.setup>, amount = '12,34') {
  await accountLoaded();
  await user.type(screen.getByLabelText('Valor'), amount);
  await user.type(screen.getByLabelText('Descrição'), 'Padaria simulada');
  await chooseOption(user, 'Categoria', 'Mercado');
}

describe('TransactionForm', () => {
  it('is accessible and validates money with more than two decimals (UI-03)', async () => {
    const user = userEvent.setup();
    renderApp(<TransactionForm open onClose={() => {}} />, { handlers: base });
    await fill(user, '10,005');
    await user.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(await screen.findByText('Use no máximo 2 casas decimais.')).toBeInTheDocument();
    await expectNoAxeViolations(document.body); // the dialog is portaled to <body>
  });

  it('sends the decimal as a string and a single mutation on double click (AC-001-08)', async () => {
    const user = userEvent.setup();
    let release!: () => void;
    const gate = new Promise<void>((r) => { release = r; });
    const { calls } = renderApp(<TransactionForm open onClose={() => {}} />, {
      handlers: { ...base, CreateTransaction: async () => { await gate; return created(); } },
    });
    await fill(user);
    const save = screen.getByRole('button', { name: 'Salvar' });
    await user.dblClick(save);
    await user.click(save);
    release();
    await waitFor(() => expect(calls.filter((c) => c.operationName === 'CreateTransaction')).toHaveLength(1));
    const input = calls.find((c) => c.operationName === 'CreateTransaction')!.variables.input as Record<string, unknown>;
    expect(input.amount).toBe('12.34');
    expect(typeof input.amount).toBe('string');
    expect(input.status).toBe('SETTLED');
    expect(input.categoryId).toBe('c2');
  });

  it('reuses the idempotency key when retrying after a network failure (UI-05)', async () => {
    const user = userEvent.setup();
    const { calls } = renderApp(<TransactionForm open onClose={() => {}} />, {
      handlers: { ...base, CreateTransaction: (_v, n) => { if (n === 1) throw new Error('offline'); return created(); } },
    });
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Verifique sua conexão');
    await user.click(screen.getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(calls.filter((c) => c.operationName === 'CreateTransaction')).toHaveLength(2));
    const keys = calls.filter((c) => c.operationName === 'CreateTransaction').map((c) => (c.variables.input as { idempotencyKey: string }).idempotencyKey);
    expect(keys[0]).toBe(keys[1]);
  });

  it('offers "Desfazer" that reverses instead of deleting (J2)', async () => {
    const user = userEvent.setup();
    const { calls } = renderApp(<TransactionForm open onClose={() => {}} />, {
      handlers: {
        ...base,
        CreateTransaction: () => created(),
        UndoReverse: () => ({ reverseTransaction: { __typename: 'ReverseTransactionPayload', errors: null, transaction: { __typename: 'Transaction', id: 't1', status: 'REVERSED', reversedAmount: '12.34', version: 2 } } }),
      },
    });
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Salvar' }));
    await user.click(await screen.findByRole('button', { name: 'Desfazer (estornar)' }));
    expect(await screen.findByText(/Estorno registrado/)).toBeInTheDocument();
    const undo = calls.find((c) => c.operationName === 'UndoReverse')!.variables.input as Record<string, unknown>;
    expect(undo).toMatchObject({ transactionId: 't1', expectedVersion: 1 });
  });

  it('shows server validation errors from the payload', async () => {
    const user = userEvent.setup();
    renderApp(<TransactionForm open onClose={() => {}} />, {
      handlers: { ...base, CreateTransaction: () => ({ createTransaction: { __typename: 'CreateTransactionPayload', transaction: null, errors: [{ __typename: 'BusinessRuleError', code: 'ACCOUNT_ARCHIVED', message: 'A conta está arquivada.' }] } }) },
    });
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A conta está arquivada.');
  });

  it('warns without blocking when the transfer source goes negative (J5)', async () => {
    const user = userEvent.setup();
    renderApp(<TransactionForm open onClose={() => {}} defaultType="TRANSFER" />, { handlers: base });
    await accountLoaded();
    await user.type(screen.getByLabelText('Valor'), '150,00');
    expect(await screen.findByText(/ficará negativo/)).toBeInTheDocument();
  });
});
