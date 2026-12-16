import { useState } from 'react';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { DatePicker, Select, maskDate } from './controls';
import { passwordStrength, unmetRules } from '../lib/password';

describe('maskDate', () => {
  it.each([
    ['1', '1'], ['161', '16/1'], ['16122026', '16/12/2026'], ['16/12/2026', '16/12/2026'], ['2026-12-16', '16/12/2026'], ['16a12b2026999', '16/12/2026'],
  ])('%s → %s', (raw, masked) => expect(maskDate(raw)).toBe(masked));
});

function DateHarness({ initial = '' }: { initial?: string }) {
  const [v, setV] = useState(initial);
  return <><label htmlFor="d">Data</label><DatePicker id="d" value={v} onChange={setV} /><output>{v || 'vazio'}</output></>;
}

describe('DatePicker', () => {
  it('turns typed digits into an ISO value and shows dd/mm/aaaa', async () => {
    const user = userEvent.setup();
    render(<DateHarness />);
    await user.type(screen.getByLabelText('Data'), '05032027');
    expect(screen.getByLabelText('Data')).toHaveValue('05/03/2027');
    expect(screen.getByText('2027-03-05')).toBeInTheDocument();
  });

  it('picks a day in the calendar and can be cleared', async () => {
    const user = userEvent.setup();
    render(<DateHarness initial="2026-12-16" />);
    await user.click(screen.getByRole('button', { name: 'Abrir calendário' }));
    await user.click(await screen.findByRole('button', { name: /20 de dezembro de 2026/i }));
    expect(screen.getByText('2026-12-20')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Limpar data' }));
    expect(screen.getByText('vazio')).toBeInTheDocument();
  });

  it('reverts an invalid date on blur', async () => {
    const user = userEvent.setup();
    render(<DateHarness initial="2026-12-16" />);
    const input = screen.getByLabelText('Data');
    await user.tripleClick(input);
    await user.keyboard('31022027'); // 31/02 does not exist
    await user.tab();
    expect(input).toHaveValue('16/12/2026');
  });
});

describe('Select', () => {
  it('is named by its label and maps the "all" option to an empty value', async () => {
    const user = userEvent.setup();
    const Harness = () => {
      const [v, setV] = useState('x');
      return <><label htmlFor="s">Conta</label><Select id="s" value={v} onChange={setV} options={[{ value: '', label: 'Todas' }, { value: 'x', label: 'Corrente' }]} /><output>{v || 'vazio'}</output></>;
    };
    render(<Harness />);
    expect(screen.getByLabelText('Conta')).toHaveTextContent('Corrente');
    await user.click(screen.getByLabelText('Conta'));
    await user.click(await screen.findByRole('option', { name: 'Todas' }));
    expect(screen.getByText('vazio')).toBeInTheDocument();
  });
});

describe('password rules (BR-016-01)', () => {
  it('lists what is missing and scores strength', () => {
    expect(unmetRules('somente minusculas').map((r) => r.id)).toEqual(['upper', 'digit', 'symbol']);
    expect(unmetRules('Com espaco 2026 abc').map((r) => r.id)).toEqual(['symbol']);
    expect(unmetRules('Orcamento-Mensal-2026!')).toEqual([]);
    expect(passwordStrength('')).toBe(0);
    expect(passwordStrength('Orcamento-Mensal-2026!')).toBe(4);
  });
});
