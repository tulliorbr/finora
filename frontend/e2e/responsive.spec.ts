import { createAccount, expect, expectAccessible, test } from './fixtures';

// NFR-UX-02: usable on a small phone viewport; keyboard-reachable navigation.
test('dashboard and transactions are usable on mobile without horizontal page scroll', async ({ page, gql }) => {
  await createAccount(gql, 'Conta Corrente', '250.00');
  await page.goto('/');
  await expect(page.locator('.tile', { hasText: 'Saldo consolidado' })).toContainText('R$ 250,00');
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow).toBeLessThanOrEqual(1);
  await expectAccessible(page);
  await page.getByRole('button', { name: 'Abrir menu' }).click(); // navigation lives in a drawer on phones
  await expectAccessible(page);
  await page.getByRole('link', { name: 'Movimentações' }).click();
  await expect(page.getByRole('heading', { name: 'Movimentações' })).toBeVisible();
});
