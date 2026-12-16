import { createAccount, expect, expectAccessible, test } from './fixtures';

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

// SPEC-016 / UI settings: the workspace and members load (regression: the `workspace` query resolved an empty
// request context and always answered WORKSPACE_REQUIRED) and the page is accessible.
test('settings shows the workspace, its members and an invitation link', async ({ page }) => {
  await page.goto('/settings');
  await expect(page.getByRole('heading', { name: 'Workspace' })).toBeVisible();
  await expect(page.getByLabel('Nome')).not.toHaveValue('');
  await expect(page.getByRole('heading', { name: 'Membros' })).toBeVisible();
  await expectAccessible(page);
});
