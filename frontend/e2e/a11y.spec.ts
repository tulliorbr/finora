import { createAccount, expect, test } from './fixtures';

// NFR-UX-01: keyboard navigation.
test('skip link is the first focusable element and moves focus to main', async ({ page, gql }) => {
  await createAccount(gql, 'Conta Corrente', '1.00');
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Visão geral' })).toBeVisible();
  await page.keyboard.press('Tab');
  const skip = page.getByRole('link', { name: 'Pular para o conteúdo' });
  await expect(skip).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.locator('#main')).toBeFocused();
});
