#!/usr/bin/env node
// Creates a demo account with ~13 months of SIMULATED personal-finance history through the real API,
// so the app has something realistic to show (dashboard, reports, statement, budgets of a typical month).
//
//   FINORA_URL=http://localhost:8088 node tools/demo/seed-demo.mjs [--email=demo@finora.local] [--password=...]
//
// Everything is created through the public API (no SQL), so it goes through the same rules as the UI:
// balanced postings, idempotency keys, ordered locks. Re-running with the same e-mail fails on register.
import { parseArgs } from 'node:util';

const { values: opt } = parseArgs({
  options: {
    url: { type: 'string', default: process.env.FINORA_URL ?? 'http://localhost:8088' },
    email: { type: 'string', default: 'demo@finora.local' },
    password: { type: 'string', default: 'vitrine-orcamento-2026' },
    months: { type: 'string', default: '12' },
  },
});
const BASE = opt.url;
const MONTHS = Number(opt.months);

const jar = new Map();
async function call(path, init = {}) {
  for (;;) {
    const headers = { ...(init.headers ?? {}), cookie: [...jar].map(([k, v]) => `${k}=${v}`).join('; ') };
    const res = await fetch(BASE + path, { ...init, headers });
    for (const c of res.headers.getSetCookie()) {
      const [kv] = c.split(';');
      const i = kv.indexOf('=');
      jar.set(kv.slice(0, i), kv.slice(i + 1));
    }
    if (res.status !== 429) return res;
    const wait = Number(res.headers.get('retry-after') ?? '5');
    process.stderr.write(`rate limited, waiting ${wait}s\n`);
    await new Promise((r) => setTimeout(r, (wait + 1) * 1000));
  }
}
const csrf = async () => (await (await call('/api/auth/antiforgery')).json()).token;
async function postJson(path, body) {
  const res = await call(path, { method: 'POST', headers: { 'content-type': 'application/json', 'X-CSRF-TOKEN': await csrf() }, body: JSON.stringify(body) });
  if (!res.ok) throw new Error(`${path} ${res.status} ${await res.text()}`);
  return res;
}
let workspaceId = null;
async function gql(query, variables) {
  const res = await call('/graphql', {
    method: 'POST',
    headers: { 'content-type': 'application/json', 'GraphQL-Preflight': '1', ...(workspaceId ? { 'Finora-Workspace-Id': workspaceId } : {}) },
    body: JSON.stringify({ query, variables }),
  });
  const body = await res.json();
  if (body.errors) throw new Error(JSON.stringify(body.errors));
  return body.data;
}
async function mutate(name, query, input) {
  const data = (await gql(query, { in: input }))[name];
  if (data.errors?.length) throw new Error(`${name}: ${JSON.stringify(data.errors)}`);
  return data;
}

// Deterministic generator: the demo looks the same on every machine.
let seed = 2026;
const rnd = () => ((seed = (seed * 1103515245 + 12345) % 2 ** 31) / 2 ** 31);
const between = (min, max) => min + rnd() * (max - min);
const money = (v) => v.toFixed(2);
const pick = (xs) => xs[Math.floor(rnd() * xs.length)];

const pad = (n) => String(n).padStart(2, '0');
const iso = (d) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const now = new Date();
const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
const day = (y, m, d) => new Date(y, m, Math.min(d, new Date(y, m + 1, 0).getDate()));

await postJson('/api/auth/register', { displayName: 'Ana Demo', email: opt.email, password: opt.password });
await postJson('/api/auth/login', { email: opt.email, password: opt.password });
workspaceId = (await gql('{ viewer { workspaces { workspaceId } } }')).viewer.workspaces[0].workspaceId;

// Categories: the defaults plus a few children that make the reports more telling.
const CAT = 'mutation($in: CreateCategoryInput!) { createCategory(input: $in) { category { id } errors { __typename } } }';
let categories = (await gql('{ categories { id name kind } }')).categories;
const byName = (n) => {
  const c = categories.find((x) => x.name === n);
  if (!c) throw new Error(`category ${n} not found`);
  return c.id;
};
await mutate('createCategory', CAT, { kind: 'EXPENSE', name: 'Assinaturas', parentId: byName('Lazer'), color: '#7c3aed' });
await mutate('createCategory', CAT, { kind: 'EXPENSE', name: 'Academia', parentId: byName('Saúde'), color: '#059669' });
await mutate('createCategory', CAT, { kind: 'EXPENSE', name: 'Farmácia', parentId: byName('Saúde'), color: '#10b981' });
await mutate('createCategory', CAT, { kind: 'EXPENSE', name: 'Viagens', parentId: byName('Lazer'), color: '#0ea5e9' });
categories = (await gql('{ categories { id name kind } }')).categories;
const C = Object.fromEntries(categories.map((c) => [c.name, c.id]));

// Accounts open on the first day of the oldest month.
const start = new Date(today.getFullYear(), today.getMonth() - MONTHS, 1);
const ACC = 'mutation($in: CreateAccountInput!) { createAccount(input: $in) { financialAccount { id } errors { __typename } } }';
const account = async (name, type, initialBalance, color) =>
  (await mutate('createAccount', ACC, { idempotencyKey: crypto.randomUUID(), name, type, initialBalance, openingDate: iso(start), color })).financialAccount.id;
const A = {
  checking: await account('Conta corrente', 'CHECKING', '3850.00', '#2563eb'),
  savings: await account('Reserva de emergência', 'SAVINGS', '12000.00', '#059669'),
  card: await account('Cartão de crédito', 'CREDIT_CARD', '0.00', '#dc2626'),
  wallet: await account('Carteira', 'CASH', '180.00', '#d97706'),
  invest: await account('Investimentos', 'INVESTMENT', '24500.00', '#7c3aed'),
};

const TX = 'mutation($in: CreateTransactionInput!) { createTransaction(input: $in) { transaction { id } errors { __typename } } }';
const TR = 'mutation($in: CreateTransferInput!) { createTransfer(input: $in) { errors { __typename } } }';
let count = 0;
async function tx(type, description, amount, accountId, category, date) {
  const settled = date <= today;
  await mutate('createTransaction', TX, {
    idempotencyKey: crypto.randomUUID(), type, description, amount: money(amount), accountId, categoryId: C[category],
    status: settled ? 'SETTLED' : 'PLANNED', competenceDate: iso(date), dueDate: iso(date), ...(settled ? { settlementDate: iso(date) } : {}),
  });
  count++;
}
async function transfer(description, amount, fromAccountId, toAccountId, date) {
  const settled = date <= today;
  await mutate('createTransfer', TR, {
    idempotencyKey: crypto.randomUUID(), description, amount: money(amount), fromAccountId, toAccountId,
    status: settled ? 'SETTLED' : 'PLANNED', competenceDate: iso(date), dueDate: iso(date), ...(settled ? { settlementDate: iso(date) } : {}),
  });
  count++;
}

const markets = ['Supermercado Bom Preço', 'Hortifruti da Esquina', 'Atacadão do Bairro', 'Mercadinho Central'];
const restaurants = ['Cantina Bella', 'Sushi da Praça', 'Padaria Pão Quente', 'Hamburgueria 77', 'Restaurante Sabor Caseiro', 'Café do Centro'];
const shopping = ['Livraria Página Um', 'Loja de Esportes', 'Eletrônicos Online', 'Presente de aniversário', 'Roupas — loja do shopping'];
let previousCardBill = 0;

for (let m = 0; m <= MONTHS; m++) {
  const y = start.getFullYear();
  const mo = start.getMonth() + m;
  const at = (d) => day(y, mo, d);
  const monthStart = at(1);
  const isCurrent = monthStart.getMonth() === today.getMonth() && monthStart.getFullYear() === today.getFullYear();
  let cardBill = 0;
  const card = async (description, amount, category, date) => {
    cardBill += amount;
    await tx('EXPENSE', description, amount, A.card, category, date);
  };

  // Income
  await tx('INCOME', 'Salário', 8650, A.checking, 'Salário', at(5));
  if (monthStart.getMonth() === 11) await tx('INCOME', '13º salário — 2ª parcela', 4325, A.checking, 'Salário', at(20));
  if (rnd() < 0.45) await tx('INCOME', `Projeto freelance — ${pick(['site institucional', 'consultoria', 'landing page', 'dashboard'])}`, between(900, 3200), A.checking, 'Vendas e serviços', at(Math.floor(between(12, 26))));
  await tx('INCOME', 'Rendimento da reserva', between(95, 120), A.savings, 'Rendimentos', at(28));
  await tx('INCOME', 'Rendimento dos investimentos', between(180, 290), A.invest, 'Rendimentos', at(28));

  // Fixed bills
  await tx('EXPENSE', 'Aluguel', 2350, A.checking, 'Aluguel', at(10));
  await tx('EXPENSE', 'Condomínio', 520, A.checking, 'Condomínio', at(10));
  await tx('EXPENSE', 'Conta de luz', between(160, 310), A.checking, 'Energia', at(15));
  await tx('EXPENSE', 'Conta de água', between(70, 110), A.checking, 'Água', at(18));
  await tx('EXPENSE', 'Internet fibra 500 MB', 119.9, A.checking, 'Internet', at(12));
  await tx('EXPENSE', 'Academia', 129.9, A.checking, 'Academia', at(6));
  await tx('EXPENSE', 'Curso de inglês', 349, A.checking, 'Educação', at(8));
  await tx('EXPENSE', 'Tarifa do pacote de serviços', 24.9, A.checking, 'Tarifas bancárias', at(2));

  // Card spending
  await card('Streaming de vídeo', 55.9, 'Assinaturas', at(3));
  await card('Streaming de música', 21.9, 'Assinaturas', at(7));
  for (let w = 0; w < 4; w++) await card(pick(markets), between(180, 520), 'Mercado', at(2 + w * 7 + Math.floor(rnd() * 3)));
  const meals = 3 + Math.floor(rnd() * 4);
  for (let i = 0; i < meals; i++) await card(pick(restaurants), between(38, 190), 'Restaurantes', at(1 + Math.floor(rnd() * 27)));
  await card('Posto de combustível', between(210, 280), 'Combustível', at(4 + Math.floor(rnd() * 5)));
  await card('Posto de combustível', between(190, 270), 'Combustível', at(18 + Math.floor(rnd() * 6)));
  if (rnd() < 0.6) await card('Farmácia', between(35, 160), 'Farmácia', at(1 + Math.floor(rnd() * 27)));
  if (rnd() < 0.5) await card(pick(shopping), between(80, 450), 'Compras', at(1 + Math.floor(rnd() * 27)));
  if (rnd() < 0.5) await card(pick(['Cinema', 'Show', 'Teatro', 'Parque']), between(60, 240), 'Lazer', at(1 + Math.floor(rnd() * 27)));
  if (monthStart.getMonth() === 6) await card('Passagens — férias', 1890, 'Viagens', at(9));
  if (monthStart.getMonth() === 0) await tx('EXPENSE', 'IPVA — cota única', 1640, A.checking, 'Impostos e taxas', at(20));

  // Cash
  await tx('EXPENSE', 'Feira de domingo', between(45, 90), A.wallet, 'Mercado', at(14));
  await tx('EXPENSE', 'Transporte por aplicativo', between(25, 70), A.wallet, 'Transporte público', at(22));
  await transfer('Saque', 200, A.checking, A.wallet, at(13));

  // Card bill of the previous month, savings and investments
  if (previousCardBill > 0) await transfer('Pagamento da fatura do cartão', previousCardBill, A.checking, A.card, at(9));
  await transfer('Aporte mensal', 1000, A.checking, A.invest, at(6));
  if (m % 2 === 0) await transfer('Reserva de emergência', 400, A.checking, A.savings, at(6));
  previousCardBill = cardBill;
  process.stderr.write(`${monthStart.getFullYear()}-${pad(monthStart.getMonth() + 1)}: ${count} lançamentos até agora${isCurrent ? ' (mês atual: itens futuros como previstos)' : ''}\n`);
}

// Recurring series for the bills that keep coming (materialize ahead as planned items).
const nextMonth = (d) => iso(new Date(today.getFullYear(), today.getMonth() + 1, d));
const SERIES = 'mutation($in: CreateRecurringSeriesInput!) { createRecurringSeries(input: $in) { errors { __typename } } }';
for (const [description, amount, category, accountId, d] of [
  ['Aluguel', '2350.00', 'Aluguel', A.checking, 10],
  ['Condomínio', '520.00', 'Condomínio', A.checking, 10],
  ['Internet fibra 500 MB', '119.90', 'Internet', A.checking, 12],
  ['Academia', '129.90', 'Academia', A.checking, 6],
  ['Streaming de vídeo', '55.90', 'Assinaturas', A.card, 3],
]) {
  await mutate('createRecurringSeries', SERIES, {
    idempotencyKey: crypto.randomUUID(), type: 'EXPENSE', description, amount, accountId, categoryId: C[category],
    frequency: 'MONTHLY', interval: 1, startDate: nextMonth(d), endType: 'NEVER',
  });
}
await mutate('createRecurringSeries', SERIES, {
  idempotencyKey: crypto.randomUUID(), type: 'INCOME', description: 'Salário', amount: '8650.00', accountId: A.checking, categoryId: C['Salário'],
  frequency: 'MONTHLY', interval: 1, startDate: nextMonth(5), endType: 'NEVER',
});

console.log(`\nPronto: ${count} lançamentos simulados em 5 contas e 6 séries recorrentes.`);
console.log(`Acesse ${BASE} com ${opt.email} / ${opt.password}`);
