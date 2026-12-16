# Banco sandbox (simulado)

Envia eventos **fictícios** assinados com HMAC-SHA256 para `POST /api/webhooks/sandbox-bank`
(SPEC-013). Útil para demonstrar idempotência por `Finora-Event-Id` e deduplicação por `externalId`.

```bash
node tools/sandbox-bank/send-event.mjs --workspace <id> --account <id> --amount=-42.90 --event-id evt-1
# repetir o mesmo --event-id → 200 "duplicate_event", nenhuma nova movimentação
```

O segredo vem de `--secret` ou `FINORA_WEBHOOK_SECRET` (padrão de desenvolvimento igual ao do `docker-compose.yml`).
Nunca use o segredo padrão fora do ambiente local.
