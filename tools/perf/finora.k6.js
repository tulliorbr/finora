// k6 load test for SPEC-003 NFR-PERF-01..05 and 08 (AC-003-01).
// Run against the reference scenario created by tools/perf/seed-reference.mjs:
//   docker run --rm -i -e SCENARIO="$(cat seed.json)" grafana/k6 run - < tools/perf/finora.k6.js
// Thresholds are the spec's p95 targets; k6 exits non-zero when any is missed.
import http from 'k6/http';
import { check, fail } from 'k6';
import { uuidv4 } from 'https://jslib.k6.io/k6-utils/1.4.0/index.js';

const S = JSON.parse(__ENV.SCENARIO || '{}');
const BASE = (__ENV.FINORA_URL || S.url || 'http://host.docker.internal:8088').replace('localhost', __ENV.K6_HOST_ALIAS || 'host.docker.internal');

export const options = {
  scenarios: {
    reads: { executor: 'constant-vus', vus: 5, duration: '1m', exec: 'reads' },
    // NFR-PERF-08: ≥ 50 mutations/s on the same workspace, no errors.
    writes: { executor: 'constant-arrival-rate', rate: 50, timeUnit: '1s', duration: '1m', preAllocatedVUs: 30, maxVUs: 80, exec: 'writes', startTime: '1m10s' },
  },
  thresholds: {
    'http_req_duration{op:transactions}': ['p(95)<300'], // NFR-PERF-01
    'http_req_duration{op:accounts}': ['p(95)<300'], // NFR-PERF-01
    'http_req_duration{op:createTransaction}': ['p(95)<500'], // NFR-PERF-02
    'http_req_duration{op:dashboard}': ['p(95)<800'], // NFR-PERF-03
    'http_req_duration{op:report1y}': ['p(95)<1000'], // NFR-PERF-04
    'http_req_duration{op:cashflow5y}': ['p(95)<3000'], // NFR-PERF-04
    'http_req_duration{op:statement1y}': ['p(95)<400'], // NFR-PERF-05
    'checks{op:createTransaction}': ['rate==1'], // NFR-PERF-08: no errors
    http_req_failed: ['rate<0.01'],
  },
};

function jar(cookies) {
  return Object.entries(cookies).map(([k, v]) => `${k}=${v[0]}`).join('; ');
}

export function setup() {
  if (!S.email) fail('SCENARIO env (output of seed-reference.mjs) is required');
  const af = http.get(`${BASE}/api/auth/antiforgery`);
  const login = http.post(`${BASE}/api/auth/login`, JSON.stringify({ email: S.email, password: S.password }), {
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': af.json('token') },
  });
  if (login.status !== 200) fail(`login failed: ${login.status} ${login.body}`);
  const cookies = http.cookieJar().cookiesForURL(BASE);
  const categories = gqlRaw(jar(cookies), '{ categories(kind: EXPENSE) { id } }').categories;
  return { cookie: jar(cookies), categoryIds: categories.map((c) => c.id) };
}

function gqlRaw(cookie, query, variables, op) {
  const res = http.post(`${BASE}/graphql`, JSON.stringify({ query, variables }), {
    headers: { 'Content-Type': 'application/json', 'GraphQL-Preflight': '1', 'Finora-Workspace-Id': S.workspaceId, Cookie: cookie },
    tags: op ? { op } : {},
  });
  const body = res.status === 200 ? res.json() : null;
  if (body && body.data && !body.errors) return body.data;
  return op ? null : fail(`graphql ${res.status}: ${res.body}`);
}

const today = new Date().toISOString().slice(0, 10);
const yearAgo = new Date(Date.now() - 365 * 86_400_000).toISOString().slice(0, 10);
const fiveYearsAgo = new Date(Date.now() - 5 * 365 * 86_400_000).toISOString().slice(0, 10);

export function reads(data) {
  const acc = S.accountIds[Math.floor(Math.random() * S.accountIds.length)];
  const calls = [
    ['transactions', '{ transactions(first: 25) { edges { node { id amount status account { name } category { name } } } pageInfo { endCursor } } }'],
    ['accounts', '{ accounts(first: 25) { edges { node { id name currentBalance } } } }'],
    ['dashboard', '{ dashboardSummary { balance { total } month { result } topExpenseCategories { name amount } lastSixMonths { month income expenses } } }'],
    ['report1y', `{ financialReport(filter: { from: "${yearAgo}", to: "${today}" }) { totals { income expenses result } monthly { month result } } }`],
    ['cashflow5y', `{ cashFlow(from: "${fiveYearsAgo}", to: "${today}", granularity: MONTH) { buckets { closingBalance } } }`],
    ['statement1y', `{ account(id: "${acc}") { statement(from: "${yearAgo}", to: "${today}", first: 50) { summary { closingBalance } edges { node { amount runningBalance } } } } }`],
  ];
  for (const [op, q] of calls) {
    const d = gqlRaw(data.cookie, q, undefined, op);
    check(d, { [`${op} ok`]: (x) => x !== null }, { op });
  }
}

export function writes(data) {
  // Same workspace, spread over its accounts (NFR-PERF-08); each account is a serialization point by design (FOR UPDATE).
  // A single hot category would serialize every write on its balance row (BR-011-61) - see docs/performance.md.
  const acc = S.accountIds[(__VU * 7 + __ITER) % S.accountIds.length];
  const cat = data.categoryIds[(__VU * 13 + __ITER * 7) % data.categoryIds.length];
  const d = gqlRaw(data.cookie,
    'mutation($in: CreateTransactionInput!) { createTransaction(input: $in) { transaction { id } errors { __typename } } }',
    { in: { idempotencyKey: uuidv4(), type: 'EXPENSE', status: 'SETTLED', description: 'Carga simulada', amount: '1.00', accountId: acc, categoryId: cat } },
    'createTransaction');
  check(d, { 'mutation ok': (x) => x !== null && x.createTransaction.transaction !== null && !x.createTransaction.errors }, { op: 'createTransaction' });
}
