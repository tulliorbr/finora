// Captures the portfolio screenshots in docs/screenshots from a running environment seeded with tools/demo/seed-demo.mjs.
//
//   npm run screenshots -- [--url=http://localhost:8088] [--email=ana.silva@finora.dev] [--password=...] [--out=../docs/screenshots]
//
// All data shown is simulated. Desktop shots are 1440×900 at 2× (retina); mobile shots are 390×844 at 3×.
import { mkdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { chromium } from '@playwright/test';

const { values: opt } = parseArgs({
  options: {
    url: { type: 'string', default: process.env.FINORA_URL ?? 'http://localhost:8088' },
    email: { type: 'string', default: 'ana.silva@finora.dev' },
    password: { type: 'string', default: 'Vitrine@Orcamento2026' },
    out: { type: 'string', default: resolve(import.meta.dirname, '../../docs/screenshots') },
  },
});
const BASE = opt.url;
mkdirSync(opt.out, { recursive: true });

const browser = await chromium.launch();
const failures = [];

async function session({ colorScheme = 'light', mobile = false } = {}) {
  const ctx = await browser.newContext({
    viewport: mobile ? { width: 390, height: 844 } : { width: 1440, height: 900 },
    deviceScaleFactor: mobile ? 3 : 2,
    isMobile: mobile,
    hasTouch: mobile,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    colorScheme,
  });
  const page = await ctx.newPage();
  return { ctx, page };
}
async function settle(page) {
  await page.waitForLoadState('networkidle');
  await page.locator('.spinner, [aria-busy="true"]').first().waitFor({ state: 'hidden', timeout: 10_000 }).catch(() => {});
  await page.waitForTimeout(600); // chart and popover transitions
}
async function shot(page, name, { full = false } = {}) {
  await settle(page);
  const viewport = page.viewportSize();
  if (full) {
    // Grow the viewport instead of using fullPage, so the sticky sidebar spans the whole capture.
    const height = await page.evaluate(() => document.documentElement.scrollHeight);
    await page.setViewportSize({ width: viewport.width, height: Math.max(height, viewport.height) });
    await settle(page);
  }
  await page.screenshot({ path: `${opt.out}/${name}.png`, animations: 'disabled' });
  if (full) await page.setViewportSize(viewport);
  console.log(`✓ ${name}.png`);
}
async function step(name, fn) {
  try {
    await fn();
  } catch (e) {
    failures.push(name);
    console.error(`✗ ${name}: ${e.message.split('\n')[0]}`);
  }
}
async function login(page) {
  await page.goto(`${BASE}/login`);
  await page.getByLabel('E-mail').fill(opt.email);
  await page.getByLabel('Senha', { exact: true }).fill(opt.password);
  await page.getByRole('button', { name: 'Entrar', exact: true }).click();
  await page.waitForURL((u) => !u.pathname.startsWith('/login'));
  await settle(page);
  await workspace(page, /^Finanças de/);
}
/** Selects a workspace in the sidebar (the session opens on the last one used). */
async function workspace(page, name) {
  const trigger = page.getByLabel('Workspace', { exact: true });
  if (!(await trigger.isVisible())) {
    const menu = page.getByRole('button', { name: 'Abrir menu' });
    await menu.click();
    await workspace(page, name);
    const close = page.getByRole('button', { name: 'Fechar menu' });
    if (await close.isVisible()) await close.click();
    return;
  }
  if (name.test((await trigger.textContent()) ?? '')) return;
  await trigger.click();
  await page.getByRole('option', { name }).click();
  await settle(page);
}

/* ---------------------------------------------------------------- Public */
{
  const { ctx, page } = await session();
  await step('01-pagina-inicial', async () => {
    await page.goto(BASE);
    await shot(page, '01-pagina-inicial', { full: true });
  });
  await step('02-login', async () => {
    await page.goto(`${BASE}/login`);
    await shot(page, '02-login');
  });
  await step('03-cadastro', async () => {
    await page.goto(`${BASE}/register`);
    await page.getByLabel('Nome').fill('Ana Silva');
    await page.getByLabel('E-mail').fill('nova.conta@finora.dev');
    await page.getByLabel('Senha', { exact: true }).fill('Orcamento-Familiar-2026');
    await page.getByLabel('Confirmar senha').fill('Orcamento-Familiar-2026');
    await page.getByLabel('Confirmar senha').blur();
    await shot(page, '03-cadastro');
  });
  await ctx.close();
}

/* --------------------------------------------------------------- Desktop */
{
  const { ctx, page } = await session();
  await login(page);
  await step('04-visao-geral', () => shot(page, '04-visao-geral', { full: true }));

  await step('05-movimentacoes', async () => {
    await page.goto(`${BASE}/transactions`);
    await shot(page, '05-movimentacoes');
  });
  await step('06-filtro-lista', async () => {
    await page.getByLabel('Situação').click();
    await shot(page, '06-filtro-lista');
    await page.keyboard.press('Escape');
  });
  await step('07-filtro-calendario', async () => {
    await page.getByRole('button', { name: 'Abrir calendário' }).first().click();
    await shot(page, '07-filtro-calendario');
    await page.keyboard.press('Escape');
  });
  await step('08-nova-movimentacao', async () => {
    await page.getByRole('button', { name: '+ Nova movimentação' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Descrição').fill('Jantar de aniversário');
    await dialog.getByLabel('Valor').fill('186,40');
    await dialog.getByLabel('Categoria').click();
    await page.getByRole('option', { name: 'Restaurantes', exact: true }).hover();
    await shot(page, '08-nova-movimentacao');
    await page.keyboard.press('Escape');
    await page.keyboard.press('Escape');
  });
  await step('09-detalhe-movimentacao', async () => {
    await page.goto(`${BASE}/transactions?to=all`);
    await page.getByLabel('Buscar').fill('fone de ouvido');
    await settle(page);
    await page.getByRole('link', { name: /fone de ouvido/ }).first().click();
    await shot(page, '09-detalhe-movimentacao');
  });
  await step('10-contas', async () => {
    await page.goto(`${BASE}/accounts`);
    await shot(page, '10-contas');
  });
  await step('11-extrato-da-conta', async () => {
    await page.getByRole('link', { name: 'Conta corrente', exact: true }).first().click();
    await shot(page, '11-extrato-da-conta');
  });
  await step('12-recorrencias', async () => {
    await page.goto(`${BASE}/recurring`);
    await shot(page, '12-recorrencias');
  });
  await step('13-categorias', async () => {
    await page.goto(`${BASE}/categories`);
    await shot(page, '13-categorias');
  });
  for (const [i, tab, name] of [[14, 'Resultado', 'resultado'], [15, 'Por categoria', 'por-categoria'], [16, 'Fluxo de caixa', 'fluxo-de-caixa'], [17, 'Comparar', 'comparar']]) {
    await step(`${i}-relatorio-${name}`, async () => {
      if (i === 14) await page.goto(`${BASE}/reports`);
      await page.getByRole('tab', { name: tab }).click();
      await shot(page, `${i}-relatorio-${name}`);
    });
  }
  await step('18-importacoes', async () => {
    await page.goto(`${BASE}/imports`);
    await shot(page, '18-importacoes');
  });
  await step('19-revisao-da-importacao', async () => {
    await page.locator('table').getByRole('link').first().click();
    await page.getByRole('tab', { name: /^Novas/ }).waitFor({ timeout: 20_000 });
    await shot(page, '19-revisao-da-importacao');
  });
  await step('20-configuracoes-e-membros', async () => {
    await page.goto(`${BASE}/settings`);
    await shot(page, '20-configuracoes-e-membros');
  });
  await step('21-troca-de-workspace', async () => {
    await page.goto(BASE);
    await settle(page);
    await page.getByLabel('Workspace').click();
    await shot(page, '21-troca-de-workspace');
  });
  await step('22-workspace-pj', async () => {
    await page.getByRole('option', { name: /Estúdio Ana/ }).click();
    await shot(page, '22-workspace-pj', { full: true });
    await workspace(page, /^Finanças de/);
  });
  await ctx.close();
}

/* ------------------------------------------------------------- Dark mode */
{
  const { ctx, page } = await session({ colorScheme: 'dark' });
  await login(page);
  await step('23-modo-escuro-visao-geral', () => shot(page, '23-modo-escuro-visao-geral'));
  await step('24-modo-escuro-relatorios', async () => {
    await page.goto(`${BASE}/reports`);
    await page.getByRole('tab', { name: 'Fluxo de caixa' }).click();
    await shot(page, '24-modo-escuro-relatorios');
  });
  await ctx.close();
}

/* ---------------------------------------------------------------- Mobile */
{
  const { ctx, page } = await session({ mobile: true });
  await step('25-celular-pagina-inicial', async () => {
    await page.goto(BASE);
    await shot(page, '25-celular-pagina-inicial');
  });
  await login(page);
  await step('26-celular-visao-geral', () => shot(page, '26-celular-visao-geral'));
  await step('27-celular-menu', async () => {
    await page.getByRole('button', { name: 'Abrir menu' }).click();
    await shot(page, '27-celular-menu');
  });
  await step('28-celular-movimentacoes', async () => {
    await page.getByRole('link', { name: 'Movimentações' }).click();
    await shot(page, '28-celular-movimentacoes');
  });
  await ctx.close();
}

await browser.close();
if (failures.length) {
  console.error(`\n${failures.length} captura(s) falharam: ${failures.join(', ')}`);
  process.exit(1);
}
console.log(`\nCapturas salvas em ${opt.out}`);
