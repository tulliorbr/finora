# SPEC-012 — Schema GraphQL: Convenções, Limites, Erros e Evolução

| Campo | Valor |
|---|---|
| ID | SPEC-012 |
| Status | Aprovada (execução autônoma) |
| Depende de | SPEC-007..011, 014..016 |

## 1. Fonte da verdade

- Os tipos e operações são os definidos nas specs funcionais (SPEC-007 §5, 008 §5, 009 §8, 010 §5, 014 §5, 015 §6, 016 §7).
- O SDL gerado pelo servidor é versionado em `backend/schema.graphql`. Teste `SchemaSnapshotTests` compara o SDL em execução com o arquivo: qualquer diferença falha o build até que o arquivo seja atualizado conscientemente (revisão de breaking change).
- O frontend gera tipos a partir desse arquivo (GraphQL Code Generator) — o CI falha se os tipos gerados estiverem desatualizados.

## 2. Convenções

| Item | Convenção |
|---|---|
| Queries | substantivo: `accounts`, `account(id)`, `transactions`, `transaction(id)`, `categories`, `dashboardSummary`, `cashFlow`, `financialReport`, `periodComparison`, `import(id)`, `imports`, `recurringSeries`, `viewer`, `workspace`, `node(id)`/`nodes(ids)` |
| Mutations | `verboSubstantivo(input: VerboSubstantivoInput!): VerboSubstantivoPayload!` |
| IDs | Relay global object identification (`Node`), opacos |
| Listas grandes | Connections cursor-based (`first/after/last/before`), padrão 25, máximo 100 |
| Listas limitadas | `categories`, `viewer.workspaces`, `workspace.members` retornam lista (≤ 500) |
| Escalares | `Decimal` (string), `LocalDate`, `DateTime`, `UUID`, `CurrencyCode` (string ISO) |
| Enums | `SCREAMING_SNAKE_CASE` |
| Nulabilidade | campos não nulos por padrão; nulos apenas quando semanticamente opcionais |

## 3. Workspace ativo

Cabeçalho HTTP `Finora-Workspace-Id: <uuid>` obrigatório para todas as operações exceto `viewer`, `createWorkspace` e `acceptInvitation` (SPEC-016 BR-016-20).

## 4. Limites (NFR-SEC-04)

| Limite | Valor |
|---|---|
| Profundidade máxima | 10 |
| Custo de campo máximo por operação (cost analysis do Hot Chocolate) | 5.000 |
| Custo de tipo máximo | 5.000 |
| Tamanho de página | 1–100 (`PAGE_SIZE_EXCEEDED`) |
| Requer `first` ou `last` em conexões | sim (padrão 25 aplicado se omitido) |
| Corpo da requisição | 256 KB |
| Introspecção | habilitada em Development; desabilitada em Production |
| Trusted documents | Production aceita somente operações persistidas (`id` → documento) registradas no build do frontend; Development aceita documentos ad-hoc |

## 5. Erros

### 5.1 Erros de domínio (esperados) — no payload

Mutation conventions: cada payload expõe `errors: [<Mutation>Error!]` com union dos tipos abaixo, todos implementando `Error { message: String!, code: String! }`:

| Tipo | Quando | Campos extras |
|---|---|---|
| `ValidationError` | entrada inválida (escala, faixa, datas, tamanhos) | `field` |
| `NotFoundError` | recurso inexistente ou de outro workspace | — |
| `BusinessRuleError` | regra violada (estado, arquivado, pré-condição) | — |
| `ConcurrencyConflictError` | `expectedVersion` divergente | `currentVersion` |
| `IdempotencyKeyReusedError` | chave com input diferente | — |

O `code` contém o código estável da spec (ex.: `ACCOUNT_BALANCE_NOT_ZERO`).

### 5.2 Erros técnicos/autorização — em `errors[]`

| `extensions.code` | Situação |
|---|---|
| `AUTH_NOT_AUTHENTICATED` | sem sessão |
| `FORBIDDEN` | papel insuficiente |
| `WORKSPACE_REQUIRED` | cabeçalho ausente |
| `NOT_FOUND` | query por id não encontrada (queries retornam `null` + sem erro) |
| `PAGE_SIZE_EXCEEDED`, `MAX_DEPTH`, `COST_EXCEEDED` | limites |
| `INTERNAL_ERROR` | exceção não tratada — mensagem genérica, detalhes só no log com trace id |

Mensagens são em pt-BR e estáveis; o cliente decide com base no `code`.

## 6. DataLoaders e N+1

Relações `Transaction.account`, `.destinationAccount`, `.category`, `.series`, `Category.parent`, `createdBy`, `Posting.target` usam DataLoaders em lote por id (escopo de requisição). `FinancialAccount.currentBalance` usa DataLoader de saldos. Teste conta comandos SQL por operação (NFR-PERF-09).

## 7. Evolução

- Mudanças aditivas são livres.
- Remoção/alteração de tipo: primeiro `@deprecated(reason)` por ≥ 1 release, depois remoção com ADR.
- Snapshot (§1) é o detector de mudanças; o PR descreve a classificação (aditiva/breaking).

## 8. Subscriptions

Não implementadas (sem necessidade documentada). Importação usa polling.

## 9. Critérios de aceite

- **AC-012-01** Snapshot do schema igual ao arquivo versionado.
- **AC-012-02** Query de profundidade 11 rejeitada com `MAX_DEPTH` (ou código equivalente do servidor) antes da execução.
- **AC-012-03** `first: 101` → `PAGE_SIZE_EXCEEDED`.
- **AC-012-04** Listar 100 movimentações com conta, categoria e autor executa nº constante de comandos SQL (≤ 6).
- **AC-012-05** `Decimal` enviado como número → erro de validação de variável.
- **AC-012-06** Exceção inesperada retorna `INTERNAL_ERROR` sem stack trace.
