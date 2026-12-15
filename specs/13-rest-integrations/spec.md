# SPEC-013 — Contratos REST, Exportação, Webhooks e Integrações

| Campo | Valor |
|---|---|
| ID | SPEC-013 |
| Status | Aprovada (execução autônoma) |
| Requisitos | FR-IAM-01/02, FR-EXP-01, FR-IMP-01, FR-INT-01 |

## 1. Convenções REST

- Base `/api`; JSON `camelCase`; erros no formato **RFC 9457 Problem Details** com `code` estável e `traceId`.
- Cabeçalho `Finora-Workspace-Id` nas rotas de workspace (`/api/imports`, `/api/exports`).
- OpenAPI gerado em Development em `/openapi/v1.json`.

## 2. Endpoints

| Método | Rota | Auth | Descrição | Respostas |
|---|---|---|---|---|
| GET | `/health/live` | — | processo ativo | 200 |
| GET | `/health/ready` | — | banco acessível e sem migrations pendentes | 200 / 503 |
| GET | `/api/auth/antiforgery` | — | emite token antiforgery (cookie + corpo) | 200 `{token}` |
| POST | `/api/auth/register` | antiforgery | `{name,email,password}` → cria usuário + workspace pessoal, inicia sessão | 200 `{user, workspaces}` / 400 |
| POST | `/api/auth/login` | antiforgery | `{email,password,rememberMe}` | 200 / 401 genérico / 429 |
| POST | `/api/auth/logout` | sessão + antiforgery | encerra sessão | 204 |
| GET | `/api/auth/me` | sessão | usuário e workspaces | 200 / 401 |
| POST | `/api/auth/dev/reset-password` | somente Development | redefinição sem e-mail (BR-016-05) | 204 / 404 fora de Dev |
| POST | `/api/imports` | sessão + antiforgery + papel ≥ Editor | multipart `file`, `accountId` | 202 `{importId}` / 400 / 413 / 403 / 404 |
| GET | `/api/exports/transactions.csv` | sessão | filtros de SPEC-009 §7 como query string; `format=excel-br\|standard` | 200 `text/csv` streaming / 400 / 422 `EXPORT_TOO_LARGE` |
| GET | `/api/exports/statement.csv` | sessão | `accountId, from, to, format` | idem |
| GET | `/api/exports/report.csv` | sessão | `from, to, regime, accountIds, categoryIds, format` (RPT-06 mensal + RPT-07) | idem |
| POST | `/api/webhooks/sandbox-bank` | assinatura HMAC | eventos do provedor **simulado** | 200 / 401 / 409 duplicado (200 idempotente) |

## 3. Webhooks (FR-INT-01)

Provedor simulado `sandbox-bank` (claramente identificado como **SIMULADO**), adaptador `IBankProvider` para integrações futuras.

- Cabeçalhos: `Finora-Signature: t=<unix>,v1=<hex(HMAC-SHA256(secret, "<t>.<body>"))>`, `Finora-Event-Id`.
- Validação: timestamp ±5 min; comparação em tempo constante; segredo por provedor em configuração.
- Idempotência: `webhook_events (provider, event_id)` — repetição retorna 200 sem reprocessar.
- Evento suportado: `transaction.posted` `{ workspaceId, accountId, externalId, date, amount, description }` → cria movimentação efetivada `origin=INTEGRATION`, com detecção de duplicidade por `externalId` (SPEC-014 BR-014-31a), em categoria "Outras receitas/despesas".
- Script `tools/sandbox-bank/send-event` gera eventos assinados para desenvolvimento.

## 4. Critérios de aceite

- **AC-013-01** Login com senha errada e com e-mail inexistente retornam a mesma resposta 401.
- **AC-013-02** POST de auth sem antiforgery → 400.
- **AC-013-03** Upload > 5 MB → 413 sem criar lote.
- **AC-013-04** Webhook com assinatura inválida → 401; timestamp com 6 min → 401; evento repetido → 200 e uma única movimentação.
- **AC-013-05** CSV exportado conforme SPEC-015 §5.
- **AC-013-06** `/health/ready` retorna 503 com banco indisponível.
