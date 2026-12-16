#!/usr/bin/env node
// Creates a showcase environment with SIMULATED data through the real API, so every screen has something
// realistic to show (dashboard, reports, statements, imports, members, two workspaces).
//
//   FINORA_URL=http://localhost:8088 node tools/demo/seed-demo.mjs [--email=...] [--password=...] [--months=24]
//
// What it creates (all names, companies and values are fictitious):
//   - "Finanças de Ana" (personal): 8 accounts (one archived), ~24 months of history, overdue bills,
//     a reversal, a cancellation, 10 recurring series, two bank-statement imports (one completed, one in review)
//   - "Estúdio Ana — PJ" (freelance business): 2 accounts, 12 months of client invoices and business costs
//   - two members (editor and viewer) who accepted invitations, plus one pending invitation
//
// Everything goes through the same rules as the UI: balanced postings, idempotency keys, ordered locks.
// Re-running with the same e-mail fails on register; pass another --email.
import { parseArgs } from 'node:util';

const { values: opt } = parseArgs({
  options: {
    url: { type: 'string', default: process.env.FINORA_URL ?? 'http://localhost:8088' },
    email: { type: 'string', default: 'ana.silva@finora.dev' },
    password: { type: 'string', default: 'Vitrine@Orcamento2026' },
    name: { type: 'string', default: 'Ana Silva' },
    months: { type: 'string', default: '24' },
  },
});
const BASE = opt.url;
const MONTHS = Number(opt.months);
const log = (s) => process.stderr.write(`${s}\n`);

/** One browser-like session: its own cookie jar and current workspace. */
class Session {
  jar = new Map();
  workspaceId = null;

  async call(path, init = {}) {
    for (;;) {
      const headers = { ...(init.headers ?? {}), cookie: [...this.jar].map(([k, v]) => `${k}=${v}`).join('; ') };
      const res = await fetch(BASE + path, { ...init, headers });
      for (const c of res.headers.getSetCookie()) {
        const [kv] = c.split(';');
        const i = kv.indexOf('=');
        this.jar.set(kv.slice(0, i), kv.slice(i + 1));
      }
      if (res.status !== 429) return res;
      const wait = Number(res.headers.get('retry-after') ?? '5');
      log(`limite de requisições, aguardando ${wait}s`);
      await new Promise((r) => setTimeout(r, (wait + 1) * 1000));
    }
  }
  async csrf() {
    return (await (await this.call('/api/auth/antiforgery')).json()).token;
  }
  async postJson(path, body) {
    const res = await this.call(path, { method: 'POST', headers: { 'content-type': 'application/json', 'X-CSRF-TOKEN': await this.csrf() }, body: JSON.stringify(body) });
    if (!res.ok) throw new Error(`${path} ${res.status} ${await res.text()}`);
    return res;
  }
  /** Registers, or just signs in when the account already exists (e.g. invited members from an earlier run). */
  async signUp(displayName, email, password, { existingOk = false } = {}) {
    try {
      await this.postJson('/api/auth/register', { displayName, email, password });
    } catch (e) {
      if (!existingOk) throw e;
    }
    await this.postJson('/api/auth/login', { email, password });
    return this;
  }
  async gql(query, variables) {
    const res = await this.call('/graphql', {
      method: 'POST',
      headers: { 'content-type': 'application/json', 'GraphQL-Preflight': '1', ...(this.workspaceId ? { 'Finora-Workspace-Id': this.workspaceId } : {}) },
      body: JSON.stringify({ query, variables }),
    });
    const body = await res.json();
    if (body.errors) throw new Error(JSON.stringify(body.errors));
    return body.data;
  }
  async mutate(name, query, input) {
    const data = (await this.gql(query, { in: input }))[name];
    if (data.errors?.length) throw new Error(`${name}: ${JSON.stringify(data.errors)}`);
    return data;
  }
  async upload(fileName, csv, accountId) {
    const form = new FormData();
    form.append('accountId', accountId);
    form.append('file', new Blob([csv], { type: 'text/csv' }), fileName);
    const res = await this.call('/api/imports', { method: 'POST', headers: { 'X-CSRF-TOKEN': await this.csrf(), 'Finora-Workspace-Id': this.workspaceId }, body: form });
    if (!res.ok) throw new Error(`upload ${res.status} ${await res.text()}`);
    return (await res.json()).importId;
  }
}

// Deterministic generator: the demo looks the same on every machine.
let seed = 2026;
const rnd = () => ((seed = (seed * 1103515245 + 12345) % 2 ** 31) / 2 ** 31);
const between = (min, max) => min + rnd() * (max - min);
const money = (v) => v.toFixed(2);
const pick = (xs) => xs[Math.floor(rnd() * xs.length)];
const uuid = () => crypto.randomUUID();

const pad = (n) => String(n).padStart(2, '0');
const iso = (d) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const br = (d) => `${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()}`;
const now = new Date();
const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
const day = (y, m, d) => new Date(y, m, Math.min(d, new Date(y, m + 1, 0).getDate()));
const addDays = (d, n) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);

const Q = {
  CAT: 'mutation($in: CreateCategoryInput!) { createCategory(input: $in) { category { id } errors { __typename } } }',
  ACC: 'mutation($in: CreateAccountInput!) { createAccount(input: $in) { financialAccount { id version } errors { __typename } } }',
  ARCH: 'mutation($in: ArchiveAccountInput!) { archiveAccount(input: $in) { errors { __typename } } }',
  TX: 'mutation($in: CreateTransactionInput!) { createTransaction(input: $in) { transaction { id version } errors { __typename } } }',
  TR: 'mutation($in: CreateTransferInput!) { createTransfer(input: $in) { transaction { id } errors { __typename } } }',
  REV: 'mutation($in: ReverseTransactionInput!) { reverseTransaction(input: $in) { errors { __typename } } }',
  CANCEL: 'mutation($in: CancelTransactionInput!) { cancelTransaction(input: $in) { errors { __typename } } }',
  SERIES: 'mutation($in: CreateRecurringSeriesInput!) { createRecurringSeries(input: $in) { errors { __typename } } }',
  WS: 'mutation($in: CreateWorkspaceInput!) { createWorkspace(input: $in) { workspaceView { id } errors { __typename } } }',
  INVITE: 'mutation($in: CreateInvitationInput!) { createInvitation(input: $in) { createdInvitationResult { token } errors { __typename } } }',
  ACCEPT: 'mutation($in: AcceptInvitationInput!) { acceptInvitation(input: $in) { errors { __typename } } }',
  MAP: 'mutation($in: SetImportMappingInput!) { setImportMapping(input: $in) { importBatch { version } errors { __typename } } }',
  CONFIRM: 'mutation($in: ConfirmImportInput!) { confirmImport(input: $in) { errors { __typename } } }',
};

/** Ledger helpers bound to one session/workspace. */
function ledger(s) {
  let C = {};
  const out = {
    count: 0,
    async loadCategories() {
      C = Object.fromEntries((await s.gql('{ categories { id name } }')).categories.map((c) => [c.name, c.id]));
      return C;
    },
    async category(kind, name, parent, color) {
      await s.mutate('createCategory', Q.CAT, { kind, name, parentId: parent ? C[parent] : null, color });
      await out.loadCategories();
    },
    async account(name, type, initialBalance, color, opening) {
      return (await s.mutate('createAccount', Q.ACC, { idempotencyKey: uuid(), name, type, initialBalance, openingDate: iso(opening), color })).financialAccount;
    },
    /** Settled when the date has passed, planned otherwise; `planned: true` forces an open item (overdue when past). */
    async tx(type, description, amount, accountId, category, date, { planned = false, notes } = {}) {
      const settled = !planned && date <= today;
      if (!C[category]) throw new Error(`categoria ${category} não encontrada`);
      out.count++;
      return (await s.mutate('createTransaction', Q.TX, {
        idempotencyKey: uuid(), type, description, notes, amount: money(amount), accountId, categoryId: C[category],
        status: settled ? 'SETTLED' : 'PLANNED', competenceDate: iso(date), dueDate: iso(date), ...(settled ? { settlementDate: iso(date) } : {}),
      })).transaction;
    },
    async transfer(description, amount, fromAccountId, toAccountId, date) {
      const settled = date <= today;
      out.count++;
      await s.mutate('createTransfer', Q.TR, {
        idempotencyKey: uuid(), description, amount: money(amount), fromAccountId, toAccountId,
        status: settled ? 'SETTLED' : 'PLANNED', competenceDate: iso(date), dueDate: iso(date), ...(settled ? { settlementDate: iso(date) } : {}),
      });
    },
    async series(type, description, amount, accountId, category, startDate, frequency = 'MONTHLY') {
      await s.mutate('createRecurringSeries', Q.SERIES, {
        idempotencyKey: uuid(), type, description, amount, accountId, categoryId: C[category], frequency, interval: 1, startDate: iso(startDate), endType: 'NEVER',
      });
    },
  };
  return out;
}

/* ================================================================= People */
const ana = await new Session().signUp(opt.name, opt.email, opt.password);
ana.workspaceId = (await ana.gql('{ viewer { workspaces { workspaceId } } }')).viewer.workspaces[0].workspaceId;
const personalId = ana.workspaceId;

/* ======================================================= Personal workspace */
const P = ledger(ana);
await P.loadCategories();
await P.category('EXPENSE', 'Assinaturas', 'Lazer', '#7c3aed');
await P.category('EXPENSE', 'Viagens', 'Lazer', '#0ea5e9');
await P.category('EXPENSE', 'Academia', 'Saúde', '#059669');
await P.category('EXPENSE', 'Farmácia', 'Saúde', '#10b981');
await P.category('EXPENSE', 'Plano de saúde', 'Saúde', '#14b8a6');
await P.category('EXPENSE', 'Pets', 'Compras', '#f59e0b');
await P.category('EXPENSE', 'Casa e decoração', 'Moradia', '#a16207');
await P.category('EXPENSE', 'Seguro do carro', 'Transporte', '#64748b');
await P.category('EXPENSE', 'Manutenção do carro', 'Transporte', '#475569');
await P.category('INCOME', 'Cashback', 'Reembolsos', '#16a34a');

const start = new Date(today.getFullYear(), today.getMonth() - MONTHS, 1);
const A = {
  checking: (await P.account('Conta corrente', 'CHECKING', '3850.00', '#2563eb', start)).id,
  digital: (await P.account('Conta digital', 'CHECKING', '640.00', '#0891b2', start)).id,
  savings: (await P.account('Reserva de emergência', 'SAVINGS', '9000.00', '#059669', start)).id,
  trip: (await P.account('Viagem — Japão 2027', 'SAVINGS', '0.00', '#db2777', start)).id,
  card: (await P.account('Cartão de crédito', 'CREDIT_CARD', '0.00', '#dc2626', start)).id,
  wallet: (await P.account('Carteira', 'CASH', '180.00', '#d97706', start)).id,
  invest: (await P.account('Investimentos', 'INVESTMENT', '18500.00', '#7c3aed', start)).id,
};
const oldSavings = await P.account('Poupança antiga', 'SAVINGS', '1200.00', '#94a3b8', start);

const markets = ['Supermercado Bom Preço', 'Hortifruti da Esquina', 'Atacadão do Bairro', 'Mercadinho Central', 'Empório Natural'];
const restaurants = ['Cantina Bella', 'Sushi da Praça', 'Padaria Pão Quente', 'Hamburgueria 77', 'Restaurante Sabor Caseiro', 'Café do Centro', 'Pizzaria Forno a Lenha', 'Tacos & Cia'];
const shopping = ['Livraria Página Um', 'Loja de Esportes', 'Eletrônicos Online', 'Presente de aniversário', 'Roupas — loja do shopping', 'Utilidades do Lar'];
const fun = ['Cinema', 'Show', 'Teatro', 'Parque', 'Museu', 'Escape room'];
const freelas = ['site institucional', 'consultoria', 'landing page', 'dashboard', 'revisão de código'];
let previousCardBill = 0;
let reversible = null;

for (let m = 0; m <= MONTHS; m++) {
  const at = (d) => day(start.getFullYear(), start.getMonth() + m, d);
  const monthStart = at(1);
  const month = monthStart.getMonth();
  const year = monthStart.getFullYear();
  const thisYear = year >= today.getFullYear();
  const raise = thisYear ? 1.06 : 1; // salary adjustment this year
  let cardBill = 0;
  const card = async (description, amount, category, date, extra) => {
    cardBill += amount;
    return P.tx('EXPENSE', description, amount, A.card, category, date, extra);
  };

  // Income
  await P.tx('INCOME', 'Salário', 8650 * raise, A.checking, 'Salário', at(5));
  if (month === 11) await P.tx('INCOME', '13º salário — 2ª parcela', 4325 * raise, A.checking, 'Salário', at(20));
  if (month === 10) await P.tx('INCOME', '13º salário — 1ª parcela', 4325 * raise, A.checking, 'Salário', at(28));
  if (month === 2) await P.tx('INCOME', 'Participação nos lucros', 6200, A.checking, 'Salário', at(25), { notes: 'PLR do exercício anterior (valor simulado).' });
  if (rnd() < 0.5) await P.tx('INCOME', `Projeto freelance — ${pick(freelas)}`, between(900, 3200), A.digital, 'Vendas e serviços', at(Math.floor(between(12, 26))));
  if (rnd() < 0.35) await P.tx('INCOME', 'Cashback do cartão', between(18, 65), A.digital, 'Cashback', at(15));
  await P.tx('INCOME', 'Rendimento da reserva', between(80, 120), A.savings, 'Rendimentos', at(28));
  await P.tx('INCOME', 'Rendimento dos investimentos', between(160, 320), A.invest, 'Rendimentos', at(28));

  // Fixed bills
  await P.tx('EXPENSE', 'Aluguel', 2350 * (thisYear ? 1.045 : 1), A.checking, 'Aluguel', at(10));
  await P.tx('EXPENSE', 'Condomínio', 520, A.checking, 'Condomínio', at(10));
  await P.tx('EXPENSE', 'Conta de luz', between(160, 310) * (month >= 10 || month <= 2 ? 1.25 : 1), A.checking, 'Energia', at(15));
  await P.tx('EXPENSE', 'Conta de água', between(70, 110), A.checking, 'Água', at(18));
  await P.tx('EXPENSE', 'Internet fibra 500 MB', 119.9, A.checking, 'Internet', at(12));
  await P.tx('EXPENSE', 'Plano de saúde', 486.3, A.checking, 'Plano de saúde', at(7));
  await P.tx('EXPENSE', 'Academia', 129.9, A.checking, 'Academia', at(6));
  await P.tx('EXPENSE', 'Curso de inglês', 349, A.checking, 'Educação', at(8));
  await P.tx('EXPENSE', 'Tarifa do pacote de serviços', 24.9, A.checking, 'Tarifas bancárias', at(2));

  // Card spending
  await card('Streaming de vídeo', 55.9, 'Assinaturas', at(3));
  await card('Streaming de música', 21.9, 'Assinaturas', at(7));
  await card('Armazenamento em nuvem', 9.9, 'Assinaturas', at(11));
  for (let w = 0; w < 4; w++) await card(pick(markets), between(180, 560), 'Mercado', at(2 + w * 7 + Math.floor(rnd() * 3)));
  const meals = 4 + Math.floor(rnd() * 5);
  for (let i = 0; i < meals; i++) await card(pick(restaurants), between(38, 210), 'Restaurantes', at(1 + Math.floor(rnd() * 27)));
  await card('Posto de combustível', between(210, 290), 'Combustível', at(4 + Math.floor(rnd() * 5)));
  await card('Posto de combustível', between(190, 280), 'Combustível', at(18 + Math.floor(rnd() * 6)));
  await card('Pet shop — ração e areia', between(140, 230), 'Pets', at(9 + Math.floor(rnd() * 6)));
  if (rnd() < 0.6) await card('Farmácia', between(35, 160), 'Farmácia', at(1 + Math.floor(rnd() * 27)));
  // Last month's big purchase is returned below (partial reversal).
  if (m === MONTHS - 1) reversible = await card('Eletrônicos Online — fone de ouvido', 899, 'Compras', at(4));
  else if (rnd() < 0.55) await card(pick(shopping), between(80, 480), 'Compras', at(1 + Math.floor(rnd() * 27)));
  if (rnd() < 0.3) await card(pick(['Luminária da sala', 'Jogo de cama', 'Organizadores', 'Plantas e vasos']), between(70, 380), 'Casa e decoração', at(1 + Math.floor(rnd() * 27)));
  if (rnd() < 0.55) await card(pick(fun), between(60, 240), 'Lazer', at(1 + Math.floor(rnd() * 27)));
  if (month === 6) await card('Passagens — férias de julho', 1890, 'Viagens', at(9));
  if (month === 6) await card('Hospedagem — férias de julho', 1460, 'Viagens', at(12));
  if (month === 0) await P.tx('EXPENSE', 'IPVA — cota única', 1640, A.checking, 'Impostos e taxas', at(20));
  if (month === 3) await P.tx('EXPENSE', 'Seguro do carro — renovação', 2280, A.checking, 'Seguro do carro', at(14));
  if (month === 4 || month === 9) await card('Revisão do carro', between(480, 920), 'Manutenção do carro', at(16));
  if (month === 1) await card('Material escolar e livros', 420, 'Educação', at(3));

  // Cash
  await P.tx('EXPENSE', 'Feira de domingo', between(45, 90), A.wallet, 'Mercado', at(14));
  await P.tx('EXPENSE', 'Transporte por aplicativo', between(25, 70), A.wallet, 'Transporte público', at(22));
  await P.transfer('Saque', 200, A.checking, A.wallet, at(13));

  // Card bill of the previous month, savings and investments
  if (previousCardBill > 0) await P.transfer('Pagamento da fatura do cartão', previousCardBill, A.checking, A.card, at(9));
  await P.transfer('Aporte mensal', 1000, A.checking, A.invest, at(6));
  if (m % 2 === 0) await P.transfer('Reserva de emergência', 400, A.checking, A.savings, at(6));
  if (m >= MONTHS - 11) await P.transfer('Caixinha da viagem', 600, A.digital, A.trip, at(21));
  previousCardBill = cardBill;
  log(`${year}-${pad(month + 1)}: ${P.count} lançamentos até agora`);
}

// Overdue bills (open items before today) so the dashboard and "Só vencidas" have something to show.
await P.tx('EXPENSE', 'IPTU — parcela 11/12', 187.4, A.checking, 'Impostos e taxas', addDays(today, -6), { planned: true });
await P.tx('EXPENSE', 'Mensalidade do clube', 210, A.checking, 'Lazer', addDays(today, -3), { planned: true });
await P.tx('INCOME', 'Reembolso de despesas médicas', 340, A.checking, 'Reembolsos', addDays(today, -2), { planned: true, notes: 'Aguardando o plano de saúde.' });
// Coming soon
await P.tx('EXPENSE', 'IPTU — parcela 12/12', 187.4, A.checking, 'Impostos e taxas', addDays(today, 24), { planned: true });
await P.tx('EXPENSE', 'Presentes de fim de ano', 650, A.card, 'Compras', addDays(today, 5), { planned: true });

// A return (partial reversal) and a cancelled plan.
if (reversible) {
  await ana.mutate('reverseTransaction', Q.REV, {
    idempotencyKey: uuid(), transactionId: reversible.id, expectedVersion: reversible.version, amount: '899.00', reason: 'Produto devolvido — estorno no cartão.',
  });
}
const cancelled = await P.tx('EXPENSE', 'Show cancelado pela produtora', 320, A.card, 'Lazer', addDays(today, 12), { planned: true });
await ana.mutate('cancelTransaction', Q.CANCEL, { idempotencyKey: uuid(), transactionId: cancelled.id, expectedVersion: cancelled.version, reason: 'Evento cancelado.' });

// The old savings account: emptied into the emergency fund and archived.
await P.transfer('Encerramento da poupança antiga', 1200, oldSavings.id, A.savings, day(start.getFullYear(), start.getMonth() + 3, 2));
const oldVersion = (await ana.gql('query($id: UUID!) { account(id: $id) { version } }', { id: oldSavings.id })).account.version;
await ana.mutate('archiveAccount', Q.ARCH, { accountId: oldSavings.id, expectedVersion: oldVersion });

// Recurring series for the bills that keep coming (materialize ahead as planned items).
const nextMonth = (d) => new Date(today.getFullYear(), today.getMonth() + 1, d);
for (const [type, description, amount, category, accountId, d] of [
  ['INCOME', 'Salário', money(8650 * 1.06), 'Salário', A.checking, 5],
  ['EXPENSE', 'Aluguel', money(2350 * 1.045), 'Aluguel', A.checking, 10],
  ['EXPENSE', 'Condomínio', '520.00', 'Condomínio', A.checking, 10],
  ['EXPENSE', 'Internet fibra 500 MB', '119.90', 'Internet', A.checking, 12],
  ['EXPENSE', 'Plano de saúde', '486.30', 'Plano de saúde', A.checking, 7],
  ['EXPENSE', 'Academia', '129.90', 'Academia', A.checking, 6],
  ['EXPENSE', 'Curso de inglês', '349.00', 'Educação', A.checking, 8],
  ['EXPENSE', 'Streaming de vídeo', '55.90', 'Assinaturas', A.card, 3],
  ['EXPENSE', 'Streaming de música', '21.90', 'Assinaturas', A.card, 7],
]) await P.series(type, description, amount, accountId, category, nextMonth(d));
await P.series('EXPENSE', 'Seguro do carro — renovação', '2390.00', A.checking, 'Seguro do carro', new Date(today.getFullYear() + 1, 3, 14), 'YEARLY');

// Bank-statement imports (CSV, simulated): one confirmed, one waiting for review.
async function importCsv(fileName, rows, confirm) {
  const csv = '﻿Data;Histórico;Valor\n' + rows.map(([d, h, v]) => `${br(d)};${h};${v.toFixed(2).replace('.', ',')}`).join('\n') + '\n';
  const id = await ana.upload(fileName, csv, A.digital);
  const until = async (ok) => {
    for (let i = 0; i < 120; i++) {
      const s = (await ana.gql('query($id: UUID!) { import(id: $id) { status version error } }', { id })).import;
      if (ok.includes(s.status)) return s;
      if (s.status === 'FAILED') throw new Error(`importação ${fileName} falhou: ${s.error}`);
      await new Promise((r) => setTimeout(r, 500));
    }
    throw new Error(`importação ${fileName} não ficou pronta`);
  };
  // The first file saves a mapping profile; later files of the same layout reuse it and skip straight to the preview.
  let s = await until(['PARSED', 'PREVIEW_READY']);
  if (s.status === 'PARSED') {
    await ana.mutate('setImportMapping', Q.MAP, {
      importId: id, expectedVersion: s.version, saveProfile: true,
      mapping: { dateColumn: 0, dateFormat: 'dd/MM/yyyy', amountColumn: 2, decimalSeparator: ',', thousandsSeparator: '.', descriptionColumns: [1], invertSign: false, skipRows: 0, hasHeader: true },
    });
    s = await until(['PREVIEW_READY']);
  }
  if (confirm) {
    await ana.mutate('confirmImport', Q.CONFIRM, { importId: id, idempotencyKey: uuid(), expectedVersion: s.version });
    await until(['COMPLETED']);
  }
}
const lastMonth = new Date(today.getFullYear(), today.getMonth() - 1, 1);
const thisMonth = new Date(today.getFullYear(), today.getMonth(), 1);
const statementRows = (base, n, upTo) => {
  const names = ['PIX enviado — Marcos Ficticio', 'PIX recebido — Julia Exemplo', 'Compra débito — Padaria Pão Quente', 'PIX enviado — Feira orgânica', 'Compra débito — Banca de revistas', 'PIX recebido — rateio do churrasco', 'Compra débito — Estacionamento', 'PIX enviado — Diarista'];
  return Array.from({ length: n }, () => {
    const h = pick(names);
    const d = day(base.getFullYear(), base.getMonth(), 1 + Math.floor(rnd() * upTo));
    return [d, h, (h.includes('recebido') ? 1 : -1) * between(18, 260)];
  }).sort((a, b) => a[0] - b[0]);
};
await importCsv(`extrato-conta-digital-${iso(lastMonth).slice(0, 7)}.csv`, statementRows(lastMonth, 22, 28), true);
await importCsv(`extrato-conta-digital-${iso(thisMonth).slice(0, 7)}.csv`, statementRows(thisMonth, 14, Math.max(1, today.getDate() - 1)), false);
log(`pessoal: ${P.count} lançamentos + 2 importações`);

/* ============================================================ PJ workspace */
const pjId = (await ana.mutate('createWorkspace', Q.WS, { name: 'Estúdio Ana — PJ', currency: 'BRL', timeZone: 'America/Sao_Paulo' })).workspaceView.id;
ana.workspaceId = pjId;
const J = ledger(ana);
await J.loadCategories();
await J.category('EXPENSE', 'Software e licenças', 'Compras', '#6366f1');
await J.category('EXPENSE', 'Contabilidade', 'Impostos e taxas', '#475569');
await J.category('EXPENSE', 'Coworking', 'Moradia', '#0891b2');
await J.category('EXPENSE', 'Equipamentos', 'Compras', '#a16207');
const pjStart = new Date(today.getFullYear(), today.getMonth() - 12, 1);
const B = {
  bank: (await J.account('Conta PJ', 'CHECKING', '5200.00', '#0f766e', pjStart)).id,
  card: (await J.account('Cartão PJ', 'CREDIT_CARD', '0.00', '#be123c', pjStart)).id,
};
const clients = ['Aurora Arquitetura', 'Loja Horizonte', 'Clínica Bem Viver', 'Café Grão Nobre', 'Editora Ponto Final'];
let pjBill = 0;
for (let m = 0; m <= 12; m++) {
  const at = (d) => day(pjStart.getFullYear(), pjStart.getMonth() + m, d);
  let bill = 0;
  let revenue = 0;
  const n = 2 + Math.floor(rnd() * 3);
  for (let i = 0; i < n; i++) {
    const v = between(1800, 6400);
    revenue += v;
    await J.tx('INCOME', `NF ${String(120 + m * 4 + i).padStart(4, '0')} — ${pick(clients)}`, v, B.bank, 'Vendas e serviços', at(5 + i * 6));
  }
  await J.tx('EXPENSE', 'DAS — Simples Nacional', revenue * 0.06, B.bank, 'Impostos e taxas', at(20));
  await J.tx('EXPENSE', 'Honorários do contador', 290, B.bank, 'Contabilidade', at(10));
  await J.tx('EXPENSE', 'Coworking — plano flex', 690, B.bank, 'Coworking', at(5));
  for (const [d, v] of [['Licença de software de design', 119], ['Hospedagem de sites', 89.9], ['Ferramenta de gestão de projetos', 64]]) {
    bill += v;
    await J.tx('EXPENSE', d, v, B.card, 'Software e licenças', at(8));
  }
  if (m === 3) { bill += 7890; await J.tx('EXPENSE', 'Notebook de trabalho', 7890, B.card, 'Equipamentos', at(14)); }
  if (m === 7) { bill += 1340; await J.tx('EXPENSE', 'Monitor 27 polegadas', 1340, B.card, 'Equipamentos', at(11)); }
  if (pjBill > 0) await J.transfer('Pagamento da fatura do cartão PJ', pjBill, B.bank, B.card, at(9));
  pjBill = bill;
}
await J.series('EXPENSE', 'Coworking — plano flex', '690.00', B.bank, 'Coworking', nextMonth(5));
await J.series('EXPENSE', 'Honorários do contador', '290.00', B.bank, 'Contabilidade', nextMonth(10));
log(`PJ: ${J.count} lançamentos`);

/* =================================================================== Team */
ana.workspaceId = personalId;
for (const [name, email, role] of [['Bruno Costa', 'bruno.costa@finora.dev', 'EDITOR'], ['Carla Mendes', 'carla.mendes@finora.dev', 'VIEWER']]) {
  const token = (await ana.mutate('createInvitation', Q.INVITE, { role })).createdInvitationResult.token;
  const s = await new Session().signUp(name, email, 'Convidado@Simulado2026', { existingOk: true });
  await s.mutate('acceptInvitation', Q.ACCEPT, { token });
}
await ana.mutate('createInvitation', Q.INVITE, { role: 'VIEWER' }); // still pending

console.log(`\nPronto: ${P.count + J.count} lançamentos simulados em 2 workspaces, 10 contas, 12 séries recorrentes, 2 importações e 2 membros convidados.`);
console.log(`Acesse ${BASE} com ${opt.email} / ${opt.password}`);
