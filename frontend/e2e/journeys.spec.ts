import { readFileSync } from 'node:fs';
import { balanceOf, choose, createAccount, expect, expectAccessible, fillTransaction, test } from './fixtures';

// All names, values and files used here are simulated.
const todayBr = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Sao_Paulo' }).format(new Date());
const plusDays = (iso: string, d: number) => { const t = new Date(`${iso}T12:00:00Z`); t.setUTCDate(t.getUTCDate() + d); return t.toISOString().slice(0, 10); };

test.describe('SPEC-001 jornadas', () => {
  test('AC-001-01 primeiro uso: cadastro, conta e dashboard com saldo inicial', async ({ browser, baseURL }) => {
    // Fresh, anonymous context: this journey starts at sign-up.
    const ctx = await browser.newContext({ storageState: { cookies: [], origins: [] }, baseURL });
    const page = await ctx.newPage();
    await page.goto('/');
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Seu dinheiro organizado'); // public home
    await expectAccessible(page);
    await page.getByRole('link', { name: 'Criar conta', exact: true }).click();
    await page.getByLabel('Nome').fill('Pessoa Simulada');
    await page.getByLabel('E-mail').fill(`j1-${Date.now()}@exemplo.test`);
    await page.getByLabel('Senha', { exact: true }).fill('frase longa simulada');
    await page.getByLabel('Confirmar senha').fill('frase longa simulada');
    await page.getByRole('button', { name: 'Criar conta' }).click();
    // BR-016-01: composition rules are checked before anything is sent.
    await expect(page.getByText(/A senha ainda precisa de: uma letra maiúscula, um número, um símbolo/)).toBeVisible();
    await expectAccessible(page);
    await page.getByLabel('Senha', { exact: true }).fill('Frase-Longa-Simulada-2026');
    await page.getByLabel('Confirmar senha').fill('Frase-Longa-Simulada-2026');
    await page.getByRole('button', { name: 'Criar conta' }).click();

    await expect(page.getByText('Bem-vindo!')).toBeVisible();
    const dialog = page.getByRole('dialog', { name: 'Nova conta' });
    await dialog.getByLabel('Nome').fill('Conta Corrente');
    await dialog.getByLabel('Saldo inicial').fill('1.500,00');
    await dialog.getByRole('button', { name: 'Criar conta' }).click();
    await expect(page.getByRole('row', { name: /Conta Corrente/ })).toContainText('R$ 1.500,00');

    await page.getByRole('link', { name: 'Visão geral' }).click();
    const saldo = page.locator('.tile', { hasText: 'Saldo consolidado' });
    await expect(saldo).toContainText('R$ 1.500,00');
    await expect(page.locator('.tile', { hasText: 'Receitas do mês' })).toContainText('R$ 0,00');
    await expectAccessible(page);
    await ctx.close();
  });

  test('AC-001-02 despesa paga hoje e "Desfazer" gera estorno visível no detalhe', async ({ page, gql }) => {
    const acc = await createAccount(gql, 'Conta Corrente', '500.00');
    await page.goto('/transactions');
    await page.getByRole('button', { name: '+ Nova movimentação' }).click();
    const dialog = await fillTransaction(page, { amount: '42,90', description: 'Padaria simulada', category: 'Mercado' });
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await page.getByRole('button', { name: 'Desfazer (estornar)' }).click();
    await expect(page.getByText(/Estorno registrado/)).toBeVisible();
    expect(await balanceOf(gql, acc)).toBe('500.00');

    await page.getByRole('link', { name: 'Padaria simulada' }).click();
    await expect(page.locator('.page-header .badge')).toHaveText(/Estornada$/);
    const timeline = page.getByRole('region', { name: 'Histórico de lançamentos' });
    await expect(timeline.getByText('Liquidação', { exact: true })).toBeVisible();
    await expect(timeline.getByText('Estorno', { exact: true })).toBeVisible();
    await expectAccessible(page);
  });

  test('AC-001-03 conta a pagar liquidada com valor diferente', async ({ page, gql }) => {
    const acc = await createAccount(gql, 'Conta Corrente', '1000.00');
    await page.goto('/transactions');
    await page.getByRole('button', { name: '+ Nova movimentação' }).click();
    const dialog = await fillTransaction(page, { amount: '200,00', description: 'Internet simulada', category: 'Internet', planned: true, due: plusDays(todayBr(), 3) });
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await expect(page.getByRole('row', { name: /Internet simulada/ })).toContainText('Prevista');
    expect(await balanceOf(gql, acc)).toBe('1000.00');

    await page.getByRole('link', { name: 'Internet simulada' }).click();
    await page.getByRole('button', { name: 'Liquidar' }).click();
    const settle = page.getByRole('dialog', { name: 'Liquidar movimentação' });
    await settle.getByLabel('Valor pago').fill('205,37');
    await settle.getByRole('button', { name: 'Confirmar liquidação' }).click();
    await expect(page.locator('.page-header .badge')).toHaveText(/Efetivada$/);
    await expect.poll(() => balanceOf(gql, acc)).toBe('794.63');
  });

  test('AC-001-04 transferência entre contas', async ({ page, gql }) => {
    const from = await createAccount(gql, 'Corrente', '1000.00');
    const to = await createAccount(gql, 'Poupança', '0');
    await page.goto('/transactions');
    await page.getByRole('button', { name: '+ Nova movimentação' }).click();
    const dialog = await fillTransaction(page, { type: 'Transferência', amount: '300,00' });
    await choose(dialog, 'Conta de origem', 'Corrente');
    await choose(dialog, 'Conta de destino', 'Poupança');
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await expect(page.getByText('Transferência registrada.')).toBeVisible();

    await page.getByRole('link', { name: 'Contas', exact: true }).click();
    await expect(page.getByRole('row', { name: /Corrente/ })).toContainText('R$ 700,00');
    await expect(page.getByRole('row', { name: /Poupança/ })).toContainText('R$ 300,00');
    expect(await balanceOf(gql, from)).toBe('700.00');
    expect(await balanceOf(gql, to)).toBe('300.00');
  });

  test('AC-001-05 estorno parcial e ajuste', async ({ page, gql }) => {
    const acc = await createAccount(gql, 'Conta Corrente', '1000.00');
    for (const [desc, amount] of [['Compra devolvida', '300,00'], ['Compra digitada errada', '200,00']]) {
      await page.goto('/transactions');
      await page.getByRole('button', { name: '+ Nova movimentação' }).click();
      const d = await fillTransaction(page, { amount, description: desc, category: 'Compras' });
      await d.getByRole('button', { name: 'Salvar' }).click();
      await expect(page.getByRole('row', { name: new RegExp(desc) })).toBeVisible();
    }
    await expect.poll(() => balanceOf(gql, acc)).toBe('500.00');

    // Partial reversal: R$ 100 came back.
    await page.getByRole('link', { name: 'Compra devolvida' }).click();
    await page.getByRole('button', { name: 'Corrigir' }).click();
    let dialog = page.getByRole('dialog', { name: 'Corrigir movimentação' });
    await dialog.getByRole('button', { name: /O dinheiro voltou/ }).click();
    await dialog.getByLabel('Valor a estornar').fill('100,00');
    await dialog.getByLabel('Motivo').fill('Devolução de um item');
    await dialog.getByRole('button', { name: 'Registrar estorno' }).click();
    await expect(page.locator('.page-header .badge')).toHaveText(/Parcialmente estornada$/);
    await expect.poll(() => balanceOf(gql, acc)).toBe('600.00');
    // BR-010-20: a partially reversed transaction cannot be adjusted.
    await page.getByRole('button', { name: 'Corrigir' }).click();
    await expect(page.getByRole('button', { name: /Registrei errado/ })).toHaveCount(0);
    await page.keyboard.press('Escape');

    // Adjustment: the other purchase was actually R$ 180.
    await page.goto('/transactions');
    await page.getByRole('link', { name: 'Compra digitada errada' }).click();
    await page.getByRole('button', { name: 'Corrigir' }).click();
    dialog = page.getByRole('dialog', { name: 'Corrigir movimentação' });
    await dialog.getByRole('button', { name: /Registrei errado/ }).click();
    await dialog.getByLabel('Valor correto').fill('180,00');
    await dialog.getByLabel('Motivo').fill('Valor digitado errado');
    await dialog.getByRole('button', { name: 'Registrar ajuste' }).click();
    await expect.poll(() => balanceOf(gql, acc)).toBe('620.00');
    const timeline = page.getByRole('region', { name: 'Histórico de lançamentos' });
    await expect(timeline.getByText('Anulação para ajuste', { exact: true })).toBeVisible();
    await expect(timeline.getByText('Ajuste', { exact: true })).toBeVisible();
  });

  test('AC-001-06 relatório e download do CSV (Excel BR)', async ({ page, gql }) => {
    await createAccount(gql, 'Conta Corrente', '1000.00');
    await page.goto('/transactions');
    await page.getByRole('button', { name: '+ Nova movimentação' }).click();
    const dialog = await fillTransaction(page, { type: 'Receita', amount: '2.500,00', description: 'Salário simulado', category: 'Salário' });
    await dialog.getByRole('button', { name: 'Salvar' }).click();
    await expect(page.getByText('Receita registrada.')).toBeVisible();

    await page.getByRole('link', { name: 'Relatórios' }).click();
    await expect(page.locator('.tile', { hasText: 'Receitas' }).first()).toContainText('R$ 2.500,00');
    await expect(page.getByText(/regime de caixa/).first()).toBeVisible();
    await expectAccessible(page);

    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Exportar CSV' }).click();
    const file = await download;
    expect(file.suggestedFilename()).toMatch(/\.csv$/);
    const bytes = readFileSync((await file.path())!);
    expect([...bytes.subarray(0, 3)]).toEqual([0xef, 0xbb, 0xbf]); // BOM for Excel
    const text = bytes.toString('utf8');
    expect(text).toContain(';');
    expect(text).toContain('2500,00');
  });

  test('AC-001-07 importação com fixture simulada', async ({ page, gql }) => {
    const acc = await createAccount(gql, 'Conta Corrente', '0');
    await page.goto('/imports');
    await page.getByLabel('Arquivo CSV (até 5 MB)').setInputFiles('../fixtures/imports/debito-credito.csv');
    await page.getByRole('button', { name: 'Enviar' }).click();
    await expect(page.getByRole('heading', { name: 'Mapeamento de colunas' })).toBeVisible({ timeout: 20_000 });
    await expect(page.getByText(/separador “;”/)).toBeVisible();

    await page.getByLabel('Colunas separadas de crédito e débito').check();
    await choose(page, 'Coluna de crédito (entradas)', 'Crédito');
    await choose(page, 'Coluna de débito (saídas)', 'Débito');
    await choose(page, 'Coluna da descrição', 'Descrição');
    await page.getByRole('button', { name: 'Validar linhas' }).click();

    await expect(page.getByRole('tab', { name: /^Novas \(\d+\)/ })).toBeVisible({ timeout: 20_000 });
    await expectAccessible(page);
    const confirm = page.getByRole('button', { name: /Confirmar \d+ movimentações/ });
    const count = Number((await confirm.textContent())!.match(/\d+/)![0]);
    expect(count).toBeGreaterThan(0);
    await confirm.click();
    await expect(page.getByText(/Importação concluída/)).toBeVisible({ timeout: 30_000 });

    const d = await gql<{ transactions: { edges: unknown[] } }>('query($a: [UUID!]) { transactions(first: 100, filter: { accountIds: $a }) { edges { node { id } } } }', { a: [acc] });
    expect(d.transactions.edges).toHaveLength(count);
  });

  test('AC-001-08 duplo clique em "Salvar" cria uma única movimentação', async ({ page, gql }) => {
    const acc = await createAccount(gql, 'Conta Corrente', '100.00');
    await page.goto('/transactions');
    await page.getByRole('button', { name: '+ Nova movimentação' }).click();
    const dialog = await fillTransaction(page, { amount: '10,00', description: 'Clique duplo simulado', category: 'Lazer' });
    await dialog.getByRole('button', { name: 'Salvar' }).dblclick();
    await expect(page.getByRole('row', { name: /Clique duplo simulado/ })).toHaveCount(1);
    const d = await gql<{ transactions: { edges: unknown[] } }>('query { transactions(first: 10, filter: { search: "Clique duplo" }) { edges { node { id } } } }');
    expect(d.transactions.edges).toHaveLength(1);
    expect(await balanceOf(gql, acc)).toBe('90.00');
  });
});
