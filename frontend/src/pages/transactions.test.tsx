import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import Transactions from './Transactions';
import { addMonths, formatDate, monthEnd, todayIn } from '../lib/dates';
import { renderApp, workspaceFixture, type Handler } from '../test/render';

// All data below is simulated.
const handlers: Record<string, Handler> = {
  Transactions: () => ({ transactions: { __typename: 'TransactionsConnection', edges: [], pageInfo: { __typename: 'PageInfo', hasNextPage: false, endCursor: null } } }),
  AccountOptions: () => ({ accounts: { __typename: 'FinancialAccountsConnection', edges: [] } }),
};
const lastFilter = (calls: { operationName: string; variables: Record<string, unknown> }[]) =>
  calls.filter((c) => c.operationName === 'Transactions').at(-1)?.variables.filter as Record<string, unknown>;

describe('Transactions list range', () => {
  it('stops at the end of next month by default, so far-ahead recurring occurrences do not open the list', async () => {
    const user = userEvent.setup();
    const { calls } = renderApp(<Transactions />, { path: '/transactions', route: '/transactions', handlers });
    const expected = monthEnd(addMonths(todayIn(workspaceFixture.timeZone), 1));
    await waitFor(() => expect(lastFilter(calls)?.to).toBe(expected));
    expect(lastFilter(calls)?.dateField).toBe('DATE');
    expect(screen.getByLabelText('Até')).toHaveValue(formatDate(expected));

    await user.click(screen.getByRole('button', { name: /Ver também as previstas/ }));
    await waitFor(() => expect(lastFilter(calls)?.to).toBeNull());
    expect(screen.getByLabelText('Até')).toHaveValue('');
  });

  it('shows every occurrence when listing one recurring series', async () => {
    const { calls } = renderApp(<Transactions />, { path: '/transactions', route: '/transactions?series=s1', handlers });
    await waitFor(() => expect(lastFilter(calls)?.seriesId).toBe('s1'));
    expect(lastFilter(calls)?.to).toBeNull();
  });
});

describe('Money color', () => {
  it('colors balances and results, but not magnitudes such as an expense total', async () => {
    const { render } = await import('@testing-library/react');
    const { Money } = await import('../components/ui');
    const { container } = render(<><Money value="1250.40" /><Money value="1250.40" neutral /></>);
    const [balance, magnitude] = container.querySelectorAll('.money');
    expect(balance).toHaveClass('money--in');
    expect(magnitude).toHaveClass('money--neutral');
    expect(magnitude).not.toHaveClass('money--in');
  });
});
