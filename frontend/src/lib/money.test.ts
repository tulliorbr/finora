import { describe, expect, it } from 'vitest';
import { add, formatMoney, parseMoneyInput, toInputValue } from './money';
import { addDays, formatDate, monthEnd, parseDateInput, todayIn } from './dates';

describe('parseMoneyInput (UI-03)', () => {
  it.each([
    ['1.234,56', '1234.56'],
    ['1234,56', '1234.56'],
    ['1234.56', '1234.56'],
    ['R$ 10', '10.00'],
    ['0,1', '0.10'],
    ['1.234', '1234.00'],
    ['1.234.567,8', '1234567.80'],
    ['1,234.5', '1234.50'],
  ])('%s → %s', (raw, expected) => {
    expect(parseMoneyInput(raw)).toEqual({ ok: true, value: expected });
  });

  it.each(['', 'abc', '1,234,5', '12,345', '0', '-5', '1000000000000'])('rejects %j', (raw) => {
    expect(parseMoneyInput(raw).ok).toBe(false);
  });

  it('rejects more than two decimals instead of rounding (BR-011-04)', () => {
    expect(parseMoneyInput('10,005')).toEqual({ ok: false, error: 'Use no máximo 2 casas decimais.' });
  });

  it('never loses precision on large values', () => {
    expect(parseMoneyInput('999.999.999.999,99')).toEqual({ ok: true, value: '999999999999.99' });
    expect(add('0.10', '0.20')).toBe('0.30');
  });
});

describe('formatMoney (UI-01)', () => {
  it('formats pt-BR with explicit sign', () => {
    expect(formatMoney('1234.5')).toBe('R$\u00a01.234,50');
    expect(formatMoney('-50')).toBe('−R$\u00a050,00');
    expect(formatMoney('50', 'BRL', { signed: true })).toBe('+R$\u00a050,00');
    expect(formatMoney('0')).toBe('R$\u00a00,00');
    expect(formatMoney('1234567.891', 'BRL')).toBe('R$\u00a01.234.567,89');
  });

  it('round-trips through the input form', () => {
    expect(toInputValue('1234.5')).toBe('1234,50');
  });
});

describe('dates (UI-04)', () => {
  it('formats and parses dd/MM/yyyy', () => {
    expect(formatDate('2026-12-15')).toBe('15/12/2026');
    expect(parseDateInput('31/02/2026')).toBeNull();
    expect(parseDateInput('29/02/2028')).toBe('2028-02-29');
    expect(monthEnd('2026-02-10')).toBe('2026-02-28');
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
  });

  it('computes today in the workspace time zone', () => {
    // 2026-12-16 01:30 UTC is still the 15th in São Paulo (UTC−3)
    expect(todayIn('America/Sao_Paulo', new Date('2026-12-16T01:30:00Z'))).toBe('2026-12-15');
  });
});
