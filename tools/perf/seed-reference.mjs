#!/usr/bin/env node
// Builds the NFR reference scenario (SPEC-003 §1) with SIMULATED data through the real API:
// 20 accounts, ~150 categories, ~100,000 transactions over 5 years (CSV imports of 5,000 rows per account),
// 30 recurring series. Prints the credentials/ids k6 needs as JSON.
//
//   FINORA_URL=http://localhost:8088 node tools/perf/seed-reference.mjs [--rows-per-account=5000] [--accounts=20]
import { parseArgs } from 'node:util';

const { values: opt } = parseArgs({
  options: {
    url: { type: 'string', default: process.env.FINORA_URL ?? 'http://localhost:8088' },
    accounts: { type: 'string', default: '20' },
    'rows-per-account': { type: 'string', default: '5000' },
    years: { type: 'string', default: '5' },
  },
});
const BASE = opt.url;
const ACCOUNTS = Number(opt.accounts);
const ROWS = Number(opt['rows-per-account']);
const YEARS = Number(opt.years);

const jar = new Map();
async function call(path, init = {}) {
  const headers = { ...(init.headers ?? {}), cookie: [...jar].map(([k, v]) => `${k}=${v}`).join('; ') };
  const res = await fetch(BASE + path, { ...init, headers });
  for (const c of res.headers.getSetCookie()) {
    const [kv] = c.split(';');
    const i = kv.indexOf('=');
    jar.set(kv.slice(0, i), kv.slice(i + 1));
  }
  return res;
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

// Deterministic pseudo-random generator so the scenario is reproducible.
let seed = 42;
const rnd = () => ((seed = (seed * 1103515245 + 12345) % 2 ** 31) / 2 ** 31);
const pick = (xs) => xs[Math.floor(rnd() * xs.length)];
const pad = (n) => String(n).padStart(2, '0');

const email = `perf-${Date.now()}@exemplo.test`;
const password = 'Senha-De-Carga-Simulada-123'; // BR-016-01
await postJson('/api/auth/register', { displayName: 'Carga Simulada', email, password });
await postJson('/api/auth/login', { email, password });
workspaceId = (await gql('{ viewer { workspaces { workspaceId } } }')).viewer.workspaces[0].workspaceId;
console.error(`workspace ${workspaceId}`);

// ~150 categories: 15 defaults + roots with children.
for (let r = 0; r < 27; r++) {
  const kind = r % 4 === 0 ? 'INCOME' : 'EXPENSE';
  const root = (await gql('mutation($n: String!, $k: CategoryKind!) { createCategory(input: { name: $n, kind: $k }) { category { id } } }', { n: `Grupo ${r + 1}`, k: kind })).createCategory.category.id;
  for (let c = 0; c < 4; c++) {
    await gql('mutation($n: String!, $k: CategoryKind!, $p: UUID!) { createCategory(input: { name: $n, kind: $k, parentId: $p }) { category { id } } }', { n: `Item ${r + 1}.${c + 1}`, k: kind, p: root });
  }
}
const categories = (await gql('{ categories { id kind } }')).categories;
console.error(`categories ${categories.length}`);

const today = new Date();
const start = new Date(Date.UTC(today.getUTCFullYear() - YEARS, today.getUTCMonth(), 1));
const accounts = [];
for (let i = 0; i < ACCOUNTS; i++) {
  const id = (await gql('mutation($k: UUID!, $n: String!, $b: Decimal!, $d: LocalDate!) { createAccount(input: { idempotencyKey: $k, name: $n, type: CHECKING, initialBalance: $b, openingDate: $d }) { financialAccount { id } } }',
    { k: crypto.randomUUID(), n: `Conta ${i + 1}`, b: '10000.00', d: start.toISOString().slice(0, 10) })).createAccount.financialAccount.id;
  accounts.push(id);
}

const spanDays = Math.floor((today - start) / 86_400_000) - 1;
const words = ['Mercado', 'Posto', 'Farmácia', 'Restaurante', 'Livraria', 'Assinatura', 'Padaria', 'Loja', 'Serviço', 'Transferência PIX'];
for (const [i, accountId] of accounts.entries()) {
  const lines = ['Data;Descrição;Valor;Id'];
  for (let r = 0; r < ROWS; r++) {
    const d = new Date(start.getTime() + Math.floor(rnd() * spanDays) * 86_400_000);
    const income = rnd() < 0.15;
    const cents = Math.floor(rnd() * (income ? 500_000 : 50_000)) + 100;
    const value = `${income ? '' : '-'}${Math.floor(cents / 100)},${pad(cents % 100)}`;
    lines.push(`${pad(d.getUTCDate())}/${pad(d.getUTCMonth() + 1)}/${d.getUTCFullYear()};${pick(words)} simulado ${r};${value};a${i}-r${r}`);
  }
  const form = new FormData();
  form.append('accountId', accountId);
  form.append('file', new Blob([lines.join('\n')], { type: 'text/csv' }), `carga-${i + 1}.csv`);
  const up = await call('/api/imports', { method: 'POST', headers: { 'X-CSRF-TOKEN': await csrf(), 'Finora-Workspace-Id': workspaceId }, body: form });
  if (up.status !== 202) throw new Error(`upload ${up.status} ${await up.text()}`);
  const importId = (await up.json()).importId;
  const wait = async (status) => {
    for (;;) {
      const b = (await gql('query($id: UUID!) { import(id: $id) { status version error } }', { id: importId })).import;
      if (b.status === status) return b;
      if (b.status === 'FAILED') throw new Error(`import failed: ${b.error}`);
      await new Promise((r) => setTimeout(r, 1000));
    }
  };
  const t0 = performance.now();
  let b = await wait('PARSED');
  await gql(`mutation($id: UUID!, $v: Int!) { setImportMapping(input: { importId: $id, expectedVersion: $v, saveProfile: false,
    mapping: { dateColumn: 0, dateFormat: "dd/MM/yyyy", amountColumn: 2, decimalSeparator: ",", thousandsSeparator: null, descriptionColumns: [1], externalIdColumn: 3 } }) { errors { __typename } } }`, { id: importId, v: b.version });
  b = await wait('PREVIEW_READY');
  const tPreview = performance.now() - t0; // upload → preview ready (NFR-PERF-06), 1 s polling granularity
  await gql('mutation($id: UUID!, $v: Int!, $k: UUID!) { confirmImport(input: { importId: $id, expectedVersion: $v, idempotencyKey: $k }) { errors { __typename } } }', { id: importId, v: b.version, k: crypto.randomUUID() });
  const t1 = performance.now();
  await wait('COMPLETED');
  console.error(`account ${i + 1}/${ACCOUNTS}: ${ROWS} rows imported (preview ${(tPreview / 1000).toFixed(1)} s, confirm ${((performance.now() - t1) / 1000).toFixed(1)} s)`);
}

const expense = categories.filter((c) => c.kind === 'EXPENSE');
for (let s = 0; s < 30; s++) {
  await gql('mutation($in: CreateRecurringSeriesInput!) { createRecurringSeries(input: $in) { errors { __typename } } }', {
    in: {
      idempotencyKey: crypto.randomUUID(), type: 'EXPENSE', description: `Conta fixa simulada ${s + 1}`, amount: `${50 + s}.00`,
      accountId: accounts[s % accounts.length], categoryId: pick(expense).id, frequency: 'MONTHLY', interval: 1,
      startDate: today.toISOString().slice(0, 10), endType: 'NEVER',
    },
  });
}

console.log(JSON.stringify({ url: BASE, email, password, workspaceId, accountIds: accounts }));
