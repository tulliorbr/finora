# SPEC-006 — Modelo de Dados (PostgreSQL 17)

| Campo | Valor |
|---|---|
| ID | SPEC-006 |
| Status | Aprovada (execução autônoma) |
| Depende de | SPEC-005, SPEC-011 |

## 1. Convenções

- Nomes `snake_case`; PK `id uuid` (UUID v7 gerado na aplicação).
- Toda tabela de tenant possui `workspace_id uuid not null` e índice/unique composto `(workspace_id, id)` usado por FKs compostas (INV-03).
- Dinheiro: `numeric(19,4)` + `currency char(3)`. Datas de negócio: `date`. Instantes: `timestamptz`.
- Concorrência: coluna `version integer not null default 1` incrementada pela aplicação (token de concorrência EF).
- Migrations EF Core versionadas em `Finora.Infrastructure/Persistence/Migrations`; SQL bruto (triggers, funções) incluído nas migrations.

## 2. Tabelas

| Tabela | Colunas principais | Restrições |
|---|---|---|
| `users` (Identity) | id, email, normalized_email, password_hash, display_name, security_stamp, lockout_* | unique normalized_email |
| `workspaces` | id, name, currency, time_zone, created_at, version | |
| `memberships` | id, workspace_id, user_id, role, created_at, version | unique (workspace_id, user_id) |
| `invitations` | id, workspace_id, token_hash, role, expires_at, accepted_at, revoked_at, created_by | unique token_hash |
| `ledger_accounts` | id, workspace_id, kind, system_code | unique (workspace_id, system_code) where system_code not null |
| `financial_accounts` | id, workspace_id, ledger_account_id, name, type, currency, opening_date, initial_balance, color, icon, status, archived_at, version | FK composta ledger; unique índice parcial `(workspace_id, lower(unaccent(name)))` where status='ACTIVE' — implementado com coluna `name_key` normalizada pela aplicação |
| `categories` | id, workspace_id, ledger_account_id, kind, name, name_key, parent_id, color, icon, status, is_system_default, version | FK composta parent; unique parcial `(workspace_id, kind, coalesce(parent_id,'00000000-…'), name_key)` where ACTIVE |
| `transactions` | id, workspace_id, type, status, description, notes, amount, planned_amount, reversed_amount, currency, account_id, destination_account_id, category_id, competence_date, due_date, settlement_date, series_id, occurrence_index, is_series_exception, origin, import_row_id, external_id, fingerprint, version, created_at/by, updated_at/by | `check (amount > 0)`, `check (reversed_amount between 0 and amount)`, `check` de coerência tipo/categoria/destino; unique (series_id, occurrence_index) |
| `journal_entries` | id, workspace_id, type, transaction_id, financial_account_id, reverses_entry_id, effective_date, competence_date, reason, created_at, created_by, correlation_id | append-only; unique parcial (transaction_id) where type='SETTLEMENT' (INV-11) |
| `postings` | id, workspace_id, journal_entry_id, ledger_account_id, amount, currency, effective_date, competence_date | `check (amount <> 0)`; append-only; datas desnormalizadas para índices de relatório |
| `account_balances` | ledger_account_id (PK), workspace_id, balance, version | |
| `recurring_series` | id, workspace_id, type, description, notes, amount, account_id, category_id, frequency, interval, start_date, end_type, until_date, occurrence_count, status, materialized_until_index, version | |
| `idempotency_keys` | workspace_id, key (PK composta), operation, request_hash, result_id, created_by, created_at | expurgo > 24 h |
| `audit_events` | id, workspace_id, actor_user_id, operation, entity_type, entity_id, changes jsonb, correlation_id, occurred_at | append-only |
| `import_batches` | id, workspace_id, account_id, status, file_name, file_content bytea, detected jsonb, mapping jsonb, error, row_count, created_by, created_at, expires_at, version | |
| `import_rows` | id, workspace_id, batch_id, line_number, raw jsonb, date, amount, description, external_id, fingerprint, classification, include, category_id, error | |
| `import_profiles` | id, workspace_id, account_id, header_signature, mapping jsonb | |
| `background_jobs` | id, workspace_id, kind, payload jsonb, status, attempts, run_after, locked_until, last_error, created_at, completed_at | índice (status, run_after) |
| `webhook_events` | provider, event_id (PK composta), received_at, payload jsonb, status | |

## 3. Triggers e funções (defesa em profundidade)

```sql
-- INV-04: append-only
create function finora_forbid_mutation() returns trigger language plpgsql as $$
begin raise exception 'FINORA_APPEND_ONLY: % is append-only', tg_table_name using errcode = 'P0001'; end $$;
create trigger journal_entries_append_only before update or delete on journal_entries for each row execute function finora_forbid_mutation();
create trigger postings_append_only before update or delete on postings for each row execute function finora_forbid_mutation();
create trigger audit_events_append_only before update or delete on audit_events for each row execute function finora_forbid_mutation();

-- INV-01: balanceamento validado no commit
create function finora_check_entry_balanced() returns trigger language plpgsql as $$
declare s numeric; n int;
begin
  select coalesce(sum(amount),0), count(*) into s, n from postings where journal_entry_id = new.journal_entry_id;
  if n < 2 or s <> 0 then raise exception 'FINORA_UNBALANCED_ENTRY: % (sum=%, n=%)', new.journal_entry_id, s, n using errcode = 'P0002'; end if;
  return null;
end $$;
create constraint trigger postings_balanced after insert on postings deferrable initially deferred
  for each row execute function finora_check_entry_balanced();
```

`TRUNCATE` é permitido apenas ao papel de testes (Respawn usa `DELETE`/`TRUNCATE` em banco de teste — triggers de linha não disparam em `TRUNCATE`).

## 4. Índices críticos

| Índice | Consulta |
|---|---|
| `postings (workspace_id, ledger_account_id, effective_date, id)` | extrato, saldo em data |
| `postings (workspace_id, effective_date)` incl. `ledger_account_id, amount` | relatórios caixa |
| `postings (workspace_id, competence_date)` incl. `ledger_account_id, amount` | relatórios competência |
| `postings (journal_entry_id)` | detalhe/trigger |
| `journal_entries (transaction_id)` | histórico |
| `transactions (workspace_id, status, due_date)` | previstas/vencidas/projeção |
| `transactions (workspace_id, settlement_date desc, id desc)` | listagem padrão |
| `transactions (workspace_id, account_id)`, `(workspace_id, destination_account_id)`, `(workspace_id, category_id)` | filtros, pré-condições de arquivamento |
| `transactions using gin (description gin_trgm_ops)` | busca textual |
| `transactions (workspace_id, account_id, fingerprint)`, `(workspace_id, account_id, external_id)` | duplicidade |
| `background_jobs (status, run_after)` | fila |

## 5. Papéis de banco

| Papel | Uso | Privilégios |
|---|---|---|
| `finora_migrator` | pipeline de deploy | DDL |
| `finora_app` | aplicação | DML; sem DDL |

Local/testes usam um único superusuário por simplicidade; o script `deploy/db/roles.sql` cria os papéis em ambientes reais.
