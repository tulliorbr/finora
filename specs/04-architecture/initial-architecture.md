# SPEC-004 — Arquitetura Inicial (proposta)

| Campo | Valor |
|---|---|
| ID | SPEC-004 |
| Fase | A — Discovery (proposta preliminar; detalhamento na Fase C) |
| Status | **Aprovada como direção** (2026-12-15); detalhamento na Fase C |
| Depende de | SPEC-000 (respostas Q1–Q12) |

## 1. Estilo arquitetural

**Monólito modular** em ASP.NET Core, um único processo e um único banco PostgreSQL, com módulos de fronteiras explícitas verificadas por testes de arquitetura. Sem Redis, filas ou serviços externos no R1 — jobs assíncronos usam uma tabela de jobs no Postgres (`FOR UPDATE SKIP LOCKED`) processada por `BackgroundService`.

Justificativa: o domínio é coeso, o volume é pequeno (A01) e transações ACID entre contas/lançamentos são centrais. Microsserviços trariam transações distribuídas sem benefício.

## 2. C4 — Nível 1 (Contexto)

```mermaid
C4Context
  Person(user, "Usuário", "Pessoa ou membro de pequena organização")
  System(finora, "Finora", "Gestão financeira: contas, movimentações, relatórios")
  System_Ext(provider, "Provedor financeiro (simulado)", "Envia eventos via webhook; sandbox no R1")
  System_Ext(otel, "Backend de observabilidade", "Aspire Dashboard local / OTLP gerenciado")
  Rel(user, finora, "Usa", "HTTPS")
  Rel(provider, finora, "Webhooks assinados", "HTTPS/HMAC")
  Rel(finora, otel, "Traces, métricas, logs", "OTLP")
```

## 3. C4 — Nível 2 (Containers)

```mermaid
C4Container
  Person(user, "Usuário")
  Container(spa, "SPA", "React + TS + Vite + Apollo", "Static hosting")
  Container(api, "Finora API", "ASP.NET Core + Hot Chocolate", "GraphQL /graphql, REST /api/*")
  ContainerDb(db, "PostgreSQL", "17", "Dados, razão, jobs, idempotência")
  Rel(user, spa, "HTTPS")
  Rel(spa, api, "GraphQL (trusted documents) + REST (auth, upload, CSV)", "HTTPS, cookie HttpOnly")
  Rel(api, db, "EF Core / Npgsql")
```

## 4. Estratégia do razão (ledger) — avaliação

### Opções

| | A — Movimentações + saldo armazenado | **B — Partidas dobradas (recomendada)** | C — Ledger só para transferências |
|---|---|---|---|
| Modelo | `transaction(amount, account)`; `account.balance += amount` | `JournalEntry` com ≥ 2 `Posting` somando 0; contas e categorias são contas do razão | Transferência = 2 linhas; demais movimentações simples |
| Integridade | Depende de disciplina no código | Invariante verificável (Σ = 0) no domínio **e** no banco | Parcial |
| Estorno/correção | Tende a UPDATE/DELETE | Lançamento compensatório natural | Inconsistente entre tipos |
| Relatórios | Simples | Resultado = Σ partidas em contas de Receita/Despesa | Dois caminhos de cálculo |
| Recategorização | UPDATE | Lançamento de reclassificação (histórico preservado) | UPDATE |
| Complexidade | Baixa | Média (escondida atrás de `Transaction`) | Média, sem o benefício completo |

### Decisão proposta (ADR-0003)

Adotar **B**, separando duas camadas:

1. **Camada de intenção** — `Transaction` (mutável enquanto prevista; ciclo de vida, datas, descrição, recorrência).
2. **Camada de efeito** — `JournalEntry`/`Posting` **imutáveis** (append-only). Toda alteração de saldo nasce de um lançamento.

Convenção de sinais: valor positivo = débito, negativo = crédito. Para cada lançamento e moeda, **Σ amount = 0**.

| Evento | Partidas |
|---|---|
| Saldo inicial R$ 1.000 em Conta Corrente | Corrente +1000 / Patrimônio:Saldos Iniciais −1000 |
| Receita R$ 5.000 (Salário) | Corrente +5000 / Receita:Salário −5000 |
| Despesa R$ 200 (Mercado) | Despesa:Mercado +200 / Corrente −200 |
| Transferência R$ 300 Corrente → Poupança | Poupança +300 / Corrente −300 |
| Despesa no cartão R$ 150 | Despesa:Lazer +150 / Cartão (passivo) −150 |
| Estorno parcial R$ 50 da despesa | Corrente +50 / Despesa:Mercado −50 (referencia o original) |
| Ajuste de valor 200 → 220 | Estorno total do original + novo lançamento de 220, mesma transação de BD |

### Saldos

- **Fonte da verdade:** partidas.
- **Projeção:** tabela `account_balance(ledger_account_id, balance, version)` atualizada **na mesma transação de banco** que insere as partidas (`UPDATE ... SET balance = balance + @delta`), nunca de forma independente.
- **Reconciliação:** consulta `Σ postings = balance` por conta, executada em testes de integração, em job periódico e exposta como verificação de saúde (métrica `finora.ledger.reconciliation.divergences`, esperado 0).
- Saldo em uma data passada = Σ partidas com `effective_date ≤ data` (sem depender da projeção).

### Invariantes protegidos também no banco

- Trigger `DEFERRABLE INITIALLY DEFERRED` que valida Σ = 0 por lançamento no commit.
- Triggers que rejeitam `UPDATE`/`DELETE` em `journal_entry` e `posting`.
- `CHECK` em valores (≠ 0, limites máximos) e FKs compostas incluindo `workspace_id` (impede partida apontando para conta de outro workspace).

## 5. Estados da movimentação (proposta)

```mermaid
stateDiagram-v2
  [*] --> PLANNED: criar prevista
  [*] --> SETTLED: criar efetivada
  PLANNED --> SETTLED: settle (gera lançamento)
  PLANNED --> CANCELLED: cancel (sem efeito no razão)
  SETTLED --> PARTIALLY_REVERSED: reverse parcial
  PARTIALLY_REVERSED --> PARTIALLY_REVERSED: reverse parcial
  SETTLED --> REVERSED: reverse total
  PARTIALLY_REVERSED --> REVERSED: soma dos estornos = valor
  REVERSED --> [*]
  CANCELLED --> [*]
```

- Edição livre apenas em `PLANNED`. Em `SETTLED`, campos descritivos (descrição, notas) editáveis com auditoria; campos com efeito financeiro (valor, conta, data de liquidação, categoria) só via **ajuste** (estorno + novo lançamento) ou **reclassificação**.
- `OVERDUE` não é estado persistido: é derivado (`PLANNED` com `dueDate < hoje` no fuso do workspace).

## 6. Dinheiro, datas e arredondamento (proposta para SPEC-011)

| Tema | Regra proposta |
|---|---|
| Tipo no domínio | `Money(decimal Amount, CurrencyCode Currency)` — value object imutável; `double/float` proibidos (analisador Roslyn + teste de arquitetura). |
| Banco | `numeric(19,4)`; domínio rejeita valores com mais casas que a unidade mínima da moeda (BRL = 2). |
| Entrada | Valores informados **não são arredondados**: excesso de casas → erro de validação. |
| Valores derivados | Divisões monetárias (parcelas, rateios) usam **alocação por maior resto** (soma das partes = total exato). Percentuais de relatório: `MidpointRounding.ToEven`, apenas para exibição. |
| GraphQL | Escalar `Decimal` serializado como **string** (`"1234.50"`); tipo `Money { amount: Decimal!, currency: CurrencyCode! }`. |
| Frontend | Nunca `number` para dinheiro; parse/format com biblioteca decimal e `Intl.NumberFormat('pt-BR')`. Front não calcula saldos/indicadores. |
| Limites | `0 < |amount| ≤ 999.999.999.999,99`. |
| Instantes | `timestamptz` em UTC (auditoria, criação). |
| Datas de negócio | `date` (`DateOnly`) para competência, vencimento, liquidação; sem hora/fuso. |
| "Hoje" | Calculado com `TimeProvider` no fuso IANA do workspace (padrão `America/Sao_Paulo`). |
| Liquidação futura | Não permitida (`settlementDate ≤ hoje` no fuso do workspace); futuro = prevista. |
| Recorrência | Regra (frequência, intervalo, dia, fim por data/contagem); dia 29–31 em meses curtos → último dia do mês; ocorrências previstas materializadas em horizonte móvel (proposta: 12 meses), idempotente por `UNIQUE(series_id, occurrence_index)`. |

## 7. Módulos e estrutura de solução (proposta)

```
finora/
├─ specs/                     # SDD (fonte da verdade de requisitos)
├─ docs/adr/                  # ADRs numerados
├─ backend/
│  ├─ src/
│  │  ├─ Finora.Domain/        # entidades, VOs, invariantes — sem dependências de infra
│  │  ├─ Finora.Application/   # casos de uso (commands/queries), autorização de recurso, idempotência
│  │  ├─ Finora.Infrastructure/# EF Core, migrations, repositórios, jobs, adaptadores de provedores
│  │  └─ Finora.Api/           # host: Hot Chocolate, REST minimal APIs, auth, OTel, rate limiting
│  └─ tests/
│     ├─ Finora.Domain.Tests/        # unit + property-based (FsCheck)
│     ├─ Finora.Application.Tests/
│     ├─ Finora.IntegrationTests/    # Testcontainers PostgreSQL, concorrência, migrations
│     ├─ Finora.Api.Tests/           # GraphQL: schema snapshot, cost, auth, paginação, N+1
│     └─ Finora.ArchitectureTests/   # dependências entre camadas/módulos
├─ frontend/                  # React + Vite + Apollo + codegen + RHF/Zod + Vitest + Playwright
├─ deploy/                    # docker-compose, Dockerfiles, config do Aspire Dashboard
└─ .github/workflows/
```

Módulos (namespaces dentro de cada camada): `Identity`, `Workspaces`, `Ledger` (contas, categorias, lançamentos, saldos), `Transactions` (movimentações, liquidação, estorno, recorrência), `Reporting` (consultas de leitura, SQL otimizado), `Imports`, `Integrations`. Resolvers GraphQL e endpoints REST são finos: validam forma, chamam a camada de aplicação e mapeiam erros.

## 8. Fronteira GraphQL × REST

| Interface | Uso | Motivo |
|---|---|---|
| **GraphQL** `/graphql` | Todas as consultas e mutações de domínio (contas, categorias, movimentações, transferências, estornos, relatórios, pré-visualização de importação, membros) | Grafo de dados navegável, tipagem forte para o front via codegen |
| **REST** `/api/auth/*` | Login, logout, cadastro, refresh de sessão | Fluxo de cookies/antiforgery padrão do ASP.NET; independente do schema |
| **REST** `POST /api/imports` (multipart) | Upload de arquivo CSV | Upload binário é mal suportado em GraphQL; retorna `importId` consultado via GraphQL |
| **REST** `GET /api/exports/*.csv` | Exportação CSV em streaming | Download de arquivo com `Content-Disposition`, sem limite de payload GraphQL |
| **REST** `POST /api/webhooks/{provider}` | Webhooks de provedores | Contrato definido pelo provedor; HMAC + timestamp + idempotência por `event_id` |
| **REST** `/health/live`, `/health/ready` | Health checks | Padrão de orquestradores/plataformas |

**Subscriptions:** não incluídas — nenhuma necessidade de tempo real documentada (importação assíncrona usa polling).

## 9. Diretrizes do schema GraphQL (proposta para SPEC-012)

- Schema-first no design (SDL revisado na spec antes dos resolvers); snapshot do SDL versionado e teste que falha em mudança não aprovada (detecção de breaking change).
- Relay: interface `Node`, IDs globais opacos, conexões cursor-based (`first/after`, `last/before`), `first` máx. 100.
- Convenção de nomes: queries substantivas (`accounts`, `account(id)`, `transactions`, `categories`, `dashboardSummary`, `cashFlow`, `financialReport`); mutations `verboSubstantivo(input: XInput!): XPayload!` — `createAccount`, `updateAccount`, `archiveAccount`, `unarchiveAccount`, `createCategory`, `updateCategory`, `archiveCategory`, `createTransaction`, `updateTransaction`, `settleTransaction`, `cancelTransaction`, `reverseTransaction`, `adjustTransaction`, `reclassifyTransaction`, `createTransfer`, `createRecurringSeries`, `endRecurringSeries`, `unarchiveCategory`, `setImportMapping`, `confirmImport` (lista completa nas specs 007–016).
- Erros de domínio tipados como union no payload (convenções de mutação do Hot Chocolate): ex. `InsufficientPermissionError`, `AccountArchivedError`, `ConcurrencyConflictError`, `IdempotencyKeyReuseError`, `ReversalExceedsAmountError`. Erros técnicos em `errors[]` com `extensions.code`.
- Mutations financeiras exigem `idempotencyKey: UUID!` e, quando alteram agregado existente, `expectedVersion`.
- Filtros e ordenação **explícitos e restritos** (inputs próprios, não exposição genérica do `IQueryable`).
- DataLoaders para relações (conta, categoria, membro); teste de contagem de queries SQL por operação.
- Cost analysis + limite de profundidade; **trusted documents** (persisted operations geradas pelo codegen) obrigatórios em produção.
- Autorização: política por operação + verificação de pertencimento ao workspace por recurso; campos sensíveis (ex.: e-mails de membros) restritos por papel.

## 10. Modelo de dados — rascunho (detalhado na SPEC-006)

```mermaid
erDiagram
  USER ||--o{ MEMBERSHIP : has
  WORKSPACE ||--o{ MEMBERSHIP : has
  WORKSPACE ||--o{ LEDGER_ACCOUNT : owns
  LEDGER_ACCOUNT ||--o| FINANCIAL_ACCOUNT : "asset/liability"
  LEDGER_ACCOUNT ||--o| CATEGORY : "income/expense"
  CATEGORY |o--o{ CATEGORY : parent
  WORKSPACE ||--o{ TRANSACTION : owns
  TRANSACTION ||--o{ JOURNAL_ENTRY : "settles/reverses/adjusts"
  JOURNAL_ENTRY ||--|{ POSTING : contains
  LEDGER_ACCOUNT ||--o{ POSTING : receives
  LEDGER_ACCOUNT ||--|| ACCOUNT_BALANCE : projection
  RECURRING_SERIES ||--o{ TRANSACTION : generates
  JOURNAL_ENTRY |o--o| JOURNAL_ENTRY : reverses
  WORKSPACE ||--o{ IMPORT_BATCH : owns
  IMPORT_BATCH ||--o{ IMPORT_ROW : contains
  WORKSPACE ||--o{ IDEMPOTENCY_KEY : scopes
  WORKSPACE ||--o{ AUDIT_EVENT : records
```

Tabelas auxiliares: `webhook_event` (dedupe por provedor + id), `background_job`, `invitation`.

Índices críticos previstos (validados com `EXPLAIN ANALYZE` na Fase H):
- `posting(workspace_id, ledger_account_id, effective_date)` — extrato e saldo em data.
- `transaction(workspace_id, status, due_date)` — previstas/vencidas e fluxo projetado.
- `transaction(workspace_id, settlement_date, id)` — paginação por cursor estável.
- `idempotency_key(workspace_id, key)` único; `import_row(workspace_id, fingerprint)`.

## 11. Concorrência e idempotência (proposta)

- **Otimista** em agregados (`version`/`xmin`): `expectedVersion` divergente → `ConcurrencyConflictError`.
- **Saldo:** incremento atômico em SQL dentro da transação; em transferências, linhas de saldo travadas em ordem crescente de id para evitar deadlock.
- **Arquivamento × lançamento simultâneo:** status da conta verificado sob trava na mesma transação.
- **Idempotência:** tabela `idempotency_key(workspace_id, key, operation, request_hash, response, created_at)` gravada na mesma transação do efeito; repetição com mesmo hash → mesma resposta; hash diferente → `IdempotencyKeyReuseError`; expiração 24h.
- Isolamento `READ COMMITTED` + travas explícitas; `SERIALIZABLE` apenas se testes de concorrência exigirem (registrado em ADR).

## 12. Segurança (resumo; detalhado na SPEC-016)

- ASP.NET Core Identity, senha com hash padrão, cookie HttpOnly/Secure/SameSite, antiforgery para endpoints REST de estado; lockout progressivo.
- Contexto de workspace resolvido por requisição a partir da membership; filtro global EF por `workspace_id` + checagem explícita no caso de uso (defesa dupla). RLS do Postgres como hardening pós-MVP.
- IDs globais opacos não substituem autorização: acesso a recurso de outro workspace retorna `NOT_FOUND` (sem revelar existência).
- Rate limiting nativo do ASP.NET Core (por usuário e por IP; mais restrito em `/api/auth/*` e webhooks).
- Segredos via variáveis de ambiente / secret store da plataforma; nunca no repositório; `dotnet user-secrets` local.
- Logs estruturados sem valores, descrições ou dados pessoais desnecessários; correlação por `traceparent` (W3C).

## 13. Observabilidade e testes (resumo)

- OpenTelemetry (traces ASP.NET Core, Hot Chocolate, Npgsql/EF; métricas de latência/erros/cost GraphQL; logs) → **Aspire Dashboard** local via Docker Compose; OTLP configurável em produção.
- Testes: xUnit, FsCheck (property-based), Testcontainers PostgreSQL + Respawn, snapshot do schema; Vitest + RTL + Apollo `MockedProvider`; Playwright E2E contra o Compose; teste de carga com k6 nas operações críticas (Fase H).

## 14. Backlog de ADRs

| ADR | Título | Status |
|---|---|---|
| 0001 | Adotar Spec-Driven Development e estrutura `specs/` | Proposto |
| 0002 | Monólito modular com camadas Domain/Application/Infrastructure/Api | Proposto |
| 0003 | Razão de partidas dobradas imutável + projeção de saldo transacional | Aprovado (Q3) |
| 0004 | Representação monetária (`decimal`, `numeric(19,4)`, escalar string) e arredondamento | Proposto |
| 0005 | Datas de negócio como `date` e fuso por workspace | Proposto |
| 0006 | Fronteira GraphQL × REST | Proposto |
| 0007 | Autenticação com ASP.NET Core Identity e cookies | Aprovado (Q8) |
| 0008 | Multi-tenancy por workspace (filtro + autorização; RLS futuro) | Aprovado (Q1) |
| 0009 | Jobs assíncronos em tabela Postgres (sem fila externa) | Proposto |
| 0010 | Trusted documents / persisted operations em produção | Proposto |
| 0011 | Plataforma de deploy de baixo custo | Aprovado em princípio (Q9): Cloudflare Pages + Azure Container Apps/Fly.io + Neon |
