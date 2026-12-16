#!/usr/bin/env node
// Sends a signed, SIMULATED bank event to the Finora sandbox webhook (SPEC-013 FR-INT-01).
// Usage:
//   node tools/sandbox-bank/send-event.mjs --workspace <uuid> --account <uuid> --amount=-42.90 \
//        [--description "Compra simulada"] [--date 2026-12-15] [--external-id ext-1] [--event-id evt-1] \
//        [--url http://localhost:8088] [--secret $FINORA_WEBHOOK_SECRET]
import { createHmac, randomUUID } from 'node:crypto';
import { parseArgs } from 'node:util';

const { values: a } = parseArgs({
  options: {
    workspace: { type: 'string' }, account: { type: 'string' }, amount: { type: 'string' },
    description: { type: 'string', default: 'Evento simulado do banco sandbox' },
    date: { type: 'string', default: new Date().toISOString().slice(0, 10) },
    'external-id': { type: 'string', default: `sandbox-${randomUUID()}` },
    'event-id': { type: 'string', default: `evt-${randomUUID()}` },
    url: { type: 'string', default: process.env.FINORA_URL ?? 'http://localhost:8088' },
    secret: { type: 'string', default: process.env.FINORA_WEBHOOK_SECRET ?? 'dev-only-sandbox-secret-change-me' },
  },
});

if (!a.workspace || !a.account || !a.amount) {
  console.error('Obrigatórios: --workspace, --account, --amount (ex.: --amount=-42.90 para saída).');
  process.exit(2);
}
if (!/^-?\d+(\.\d{1,2})?$/.test(a.amount)) {
  console.error('--amount deve ser decimal com ponto e até 2 casas (ex.: -42.90).');
  process.exit(2);
}

const body = JSON.stringify({
  type: 'transaction.posted', workspaceId: a.workspace, accountId: a.account,
  externalId: a['external-id'], date: a.date, amount: a.amount, description: a.description,
});
const t = Math.floor(Date.now() / 1000);
const v1 = createHmac('sha256', a.secret).update(`${t}.${body}`).digest('hex');

const res = await fetch(new URL('/api/webhooks/sandbox-bank', a.url), {
  method: 'POST',
  headers: { 'Content-Type': 'application/json', 'Finora-Signature': `t=${t},v1=${v1}`, 'Finora-Event-Id': a['event-id'] },
  body,
});
console.log(res.status, await res.text());
process.exitCode = res.ok ? 0 : 1;
