import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { DataState, Money, StatusBadge } from './ui';
import { expectNoAxeViolations } from '../test/render';

describe('Money (UI-01, NFR-UX-03)', () => {
  it('shows sign, icon and a text label for inflows — never color alone', () => {
    const { container } = render(<Money value="1234.5" signed flow />);
    expect(container).toHaveTextContent('+R$ 1.234,50');
    expect(container.querySelector('.money__icon')).toHaveTextContent('▲');
    expect(screen.getByText('(entrada)', { exact: false })).toHaveClass('sr-only');
  });

  it('shows a minus sign and "saída" for outflows', () => {
    const { container } = render(<Money value="-10" signed flow />);
    expect(container).toHaveTextContent('−R$ 10,00');
    expect(container).toHaveTextContent('saída');
  });
});

describe('StatusBadge (UI-02, NFR-UX-06)', () => {
  it('labels planned items past due as "Vencida"', () => {
    render(<StatusBadge status="PLANNED" overdue />);
    expect(screen.getByText('Vencida')).toBeInTheDocument();
  });

  it.each([['SETTLED', 'Efetivada'], ['PARTIALLY_REVERSED', 'Parcialmente estornada'], ['CANCELLED', 'Cancelada']])('%s → %s', (status, label) => {
    render(<StatusBadge status={status} />);
    expect(screen.getByText(label)).toBeInTheDocument();
  });
});

describe('DataState (NFR-UX-04)', () => {
  it('renders loading, empty and error states accessibly', async () => {
    const { rerender, container } = render(<DataState loading><p>dados</p></DataState>);
    expect(screen.getByRole('status')).toHaveTextContent('Carregando');
    rerender(<DataState loading={false} empty emptyText="Vazio."><p>dados</p></DataState>);
    expect(screen.getByText('Vazio.')).toBeInTheDocument();
    rerender(<DataState loading={false} error={new Error('x')} onRetry={() => {}}><p>dados</p></DataState>);
    expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível falar com o servidor');
    expect(screen.getByRole('button', { name: 'Tentar novamente' })).toBeInTheDocument();
    await expectNoAxeViolations(container);
  });
});
