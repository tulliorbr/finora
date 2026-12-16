/**
 * BR-016-01 (revised): mirrors backend PasswordPolicy so the sign-up form can show a live checklist.
 * The server remains the authority (it also rejects common and e-mail-based passwords).
 */
export const PASSWORD_MIN = 12;
export const PASSWORD_MAX = 128;

export type PasswordRule = { id: string; label: string; test: (p: string) => boolean };

const isSymbol = (c: string) => !/[\p{L}\p{N}\s]/u.test(c);

export const PASSWORD_RULES: PasswordRule[] = [
  { id: 'length', label: `De ${PASSWORD_MIN} a ${PASSWORD_MAX} caracteres`, test: (p) => p.length >= PASSWORD_MIN && p.length <= PASSWORD_MAX },
  { id: 'upper', label: 'Uma letra maiúscula', test: (p) => /\p{Lu}/u.test(p) },
  { id: 'lower', label: 'Uma letra minúscula', test: (p) => /\p{Ll}/u.test(p) },
  { id: 'digit', label: 'Um número', test: (p) => /\p{Nd}/u.test(p) },
  { id: 'symbol', label: 'Um símbolo (! @ # $ % …)', test: (p) => [...p].some(isSymbol) },
];

export function unmetRules(password: string): PasswordRule[] {
  return PASSWORD_RULES.filter((r) => !r.test(password));
}

/** 0–4: how many composition rules beyond length are met, capped by length. Used only for the meter. */
export function passwordStrength(password: string): 0 | 1 | 2 | 3 | 4 {
  if (!password) return 0;
  const met = PASSWORD_RULES.filter((r) => r.test(password)).length; // 0..5
  const long = password.length >= 16 ? 1 : 0;
  return Math.max(1, Math.min(4, met - 1 + long)) as 0 | 1 | 2 | 3 | 4;
}
