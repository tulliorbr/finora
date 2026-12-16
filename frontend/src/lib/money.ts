import Big from 'big.js';

// ADR-0004: money is a decimal string end-to-end. Big is used only for parsing/comparison; never JS number.
Big.DP = 4;
Big.RM = Big.roundHalfEven;

export type DecimalString = string;

export type ParseResult = { ok: true; value: DecimalString } | { ok: false; error: string };

/**
 * UI-03: accepts "1.234,56", "1234,56", "1234.56", "R$ 10" and returns a canonical "1234.56".
 * Rejects more than 2 decimal places (mirrors BR-011-04) — never rounds silently.
 */
export function parseMoneyInput(raw: string, { allowNegative = false, allowZero = false } = {}): ParseResult {
  let s = raw.replace(/R\$/g, '').replace(/\s|\u00a0/g, '');
  if (s === '') return { ok: false, error: 'Informe um valor.' };
  let negative = false;
  if (s.startsWith('-') || s.startsWith('−')) {
    negative = true;
    s = s.slice(1);
  }
  const lastComma = s.lastIndexOf(',');
  const lastDot = s.lastIndexOf('.');
  let normalized: string;
  if (lastComma >= 0 && lastDot >= 0) {
    // the right-most separator is the decimal one
    normalized = lastComma > lastDot ? s.replace(/\./g, '').replace(',', '.') : s.replace(/,/g, '');
  } else if (lastComma >= 0) {
    normalized = s.replace(/\./g, '').replace(',', '.');
  } else if ((s.match(/\./g) ?? []).length > 1 || /^\d{1,3}(\.\d{3})+$/.test(s)) {
    normalized = s.replace(/\./g, ''); // 1.234.567 or 1.234 → thousands separators
  } else {
    normalized = s;
  }
  if (!/^\d+(\.\d+)?$/.test(normalized)) return { ok: false, error: 'Valor inválido. Use o formato 1.234,56.' };
  const [, decimals = ''] = normalized.split('.');
  if (decimals.length > 2) return { ok: false, error: 'Use no máximo 2 casas decimais.' };
  const value = new Big(normalized);
  if (!allowZero && value.eq(0)) return { ok: false, error: 'O valor deve ser maior que zero.' };
  if (value.gt('999999999999.99')) return { ok: false, error: 'Valor acima do limite permitido.' };
  if (negative && !allowNegative) return { ok: false, error: 'Informe um valor positivo.' };
  return { ok: true, value: (negative ? value.neg() : value).toFixed(2) };
}

const CURRENCY_DECIMALS: Record<string, number> = { BRL: 2, USD: 2, EUR: 2, JPY: 0, BHD: 3 };

/** Formats a decimal string as "R$ 1.234,56" without converting to number (UI-01, NFR-UX-07). */
export function formatMoney(value: DecimalString, currency = 'BRL', { signed = false } = {}): string {
  const decimals = CURRENCY_DECIMALS[currency] ?? 2;
  const big = new Big(value);
  const abs = big.abs().toFixed(decimals);
  const [intPart = '0', frac] = abs.split('.');
  const grouped = intPart.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
  const symbol = currency === 'BRL' ? 'R$' : currency;
  const body = `${symbol}\u00a0${grouped}${frac ? `,${frac}` : ''}`;
  if (big.lt(0)) return `−${body}`;
  if (signed && big.gt(0)) return `+${body}`;
  return body;
}

export function sign(value: DecimalString): -1 | 0 | 1 {
  const b = new Big(value);
  return b.gt(0) ? 1 : b.lt(0) ? -1 : 0;
}

export function add(a: DecimalString, b: DecimalString): DecimalString {
  return new Big(a).plus(b).toFixed(2);
}

export function negate(a: DecimalString): DecimalString {
  return new Big(a).neg().toFixed(2);
}

export function compare(a: DecimalString, b: DecimalString): number {
  return new Big(a).cmp(b);
}

/** Converts a canonical decimal into the editable pt-BR form ("1234.5" → "1234,50"). */
export function toInputValue(value: DecimalString | null | undefined): string {
  if (!value) return '';
  return new Big(value).abs().toFixed(2).replace('.', ',');
}

/** Share for chart geometry only (never displayed as money). */
export function ratio(part: DecimalString, total: DecimalString): number {
  const t = new Big(total);
  if (t.eq(0)) return 0;
  return Number(new Big(part).div(t).toFixed(6));
}

/** Displayed sign by transaction type: income +, expense −, transfer unsigned. */
export function signedAmount(type: string, amount: DecimalString): DecimalString {
  return type === 'EXPENSE' ? new Big(amount).neg().toFixed(2) : amount;
}
