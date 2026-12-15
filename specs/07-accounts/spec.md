# SPEC-007 — Contas Financeiras, Saldo e Extrato

| Campo | Valor |
|---|---|
| ID | SPEC-007 |
| Status | Em revisão |
| Requisitos cobertos | FR-ACC-01 … FR-ACC-05 |
| Depende de | SPEC-011, SPEC-016 |

## 1. Objetivo

Gerenciar as contas onde o dinheiro está (banco, carteira, cartão) e consultar saldo e extrato de forma consistente com o razão.

## 2. Requisitos funcionais

| ID | Requisito |
|---|---|
| FR-ACC-01 | Criar conta com nome, tipo, saldo inicial e data de abertura. |
| FR-ACC-02 | Editar conta (nome, cor/ícone, tipo dentro das regras, saldo inicial). |
| FR-ACC-03 | Arquivar e reativar conta. |
| FR-ACC-04 | Consultar saldo atual, saldo em data e saldo projetado. |
| FR-ACC-05 | Consultar extrato por período com saldo corrido. |

## 3. Modelo

`FinancialAccount`: `id`, `workspaceId`, `ledgerAccountId` (1:1), `name` (1–80, trim), `type`, `currency` (= workspace), `openingDate`, `initialBalance` (Money, pode ser ≤ 0), `color` (hex opcional), `icon` (opcional, enum), `status` (`ACTIVE` \| `ARCHIVED`), `archivedAt`, `version`, auditoria.

| `type` | Natureza no razão | Observação |
|---|---|---|
| `CHECKING` | ASSET | conta corrente |
| `SAVINGS` | ASSET | poupança |
| `CASH` | ASSET | dinheiro em espécie |
| `INVESTMENT` | ASSET | saldo manual, sem cotação |
| `OTHER` | ASSET | |
| `CREDIT_CARD` | LIABILITY | saldo negativo = dívida; sem fatura no R1 |

## 4. Regras de negócio

- **BR-007-01** Nome único por workspace entre contas **ativas**, comparação sem diferenciar maiúsculas/acentos (`ACCOUNT_NAME_TAKEN`).
- **BR-007-02** Limite de 200 contas ativas por workspace (`LIMIT_EXCEEDED`).
- **BR-007-03** Criação: na mesma transação de banco cria a conta do razão, a linha `account_balance` (0) e, se `initialBalance ≠ 0`, o lançamento `OPENING` (conta ±S; `EQUITY:OPENING_BALANCES` ∓S) com `effectiveDate = competenceDate = openingDate`. `openingDate` padrão hoje, ≤ hoje.
- **BR-007-04** Saldo inicial não é receita: não aparece em relatórios de receitas/despesas/resultado (SPEC-015).
- **BR-007-05** Alterar `initialBalance` gera `OPENING_ADJUSTMENT` com a diferença (`novo − atual`) na `openingDate`; histórico preservado. Alterar `openingDate` para depois da primeira movimentação liquidada da conta → `OPENING_DATE_AFTER_TRANSACTIONS`.
- **BR-007-06** Tipo: pode mudar livremente dentro da mesma natureza (ASSET↔ASSET). Mudança ASSET↔LIABILITY somente se a conta não possui lançamentos além de `OPENING*` (`ACCOUNT_TYPE_CHANGE_NOT_ALLOWED`).
- **BR-007-07** Moeda: igual à do workspace, não editável.
- **BR-007-08** Arquivamento exige: (a) saldo atual = 0 (`ACCOUNT_BALANCE_NOT_ZERO`, retornando o saldo); (b) nenhuma movimentação `PLANNED` referenciando a conta (origem ou destino) (`ACCOUNT_HAS_PLANNED_TRANSACTIONS`, com contagem); (c) nenhuma série recorrente ativa referenciando a conta (`ACCOUNT_HAS_ACTIVE_SERIES`). Verificação sob trava da conta.
- **BR-007-09** Conta arquivada: não recebe novos lançamentos (INV-08), não aparece em seletores de novas movimentações, continua visível em extratos, relatórios históricos e filtro "incluir arquivadas". Reativação sem restrições.
- **BR-007-10** Contas não são excluídas fisicamente.
- **BR-007-11** Saldo: SPEC-011 BR-011-30..33. Campo `currentBalance` lê a projeção `account_balance`; `balanceAt(date)` e `projectedBalance(date)` calculam a partir das partidas/previstas.

### 4.1 Extrato

- **BR-007-20** Extrato de conta no período `[from, to]` (máx. 5 anos): linhas = partidas da conta com `effectiveDate` no período, ordenadas por (`effectiveDate`, `journalEntry.createdAt`, `posting.id`).
- **BR-007-21** Cada linha: data efetiva, tipo de lançamento, descrição da movimentação, contrapartida (categoria, conta de transferência ou "Saldo inicial"), valor com sinal (positivo = entrada), saldo corrido após a linha, referência à movimentação.
- **BR-007-22** Resumo do período: `openingBalance = saldo em (from − 1 dia)`; `inflows = Σ partidas > 0`; `outflows = Σ |partidas < 0|`; `closingBalance = saldo em to`. Invariante: `openingBalance + inflows − outflows = closingBalance`.
- **BR-007-23** Saldo corrido calculado no servidor (função de janela SQL), correto em qualquer página do cursor.
- **BR-007-24** Opção `includePlanned`: adiciona ao final, separadamente, previstas da conta com `dueDate` no período, marcadas como previstas, sem saldo corrido oficial (somente "saldo projetado").

## 5. Contratos GraphQL (rascunho)

```graphql
enum AccountType { CHECKING SAVINGS CASH INVESTMENT CREDIT_CARD OTHER }
enum AccountStatus { ACTIVE ARCHIVED }

type FinancialAccount implements Node {
  id: ID!  name: String!  type: AccountType!  status: AccountStatus!
  currency: CurrencyCode!  openingDate: LocalDate!  initialBalance: Money!
  color: String  icon: AccountIcon
  currentBalance: Money!
  balanceAt(date: LocalDate!): Money!
  projectedBalance(date: LocalDate!): Money!
  statement(from: LocalDate!, to: LocalDate!, includePlanned: Boolean = false,
            first: Int, after: String): AccountStatementConnection!
  version: Int!
}
type AccountStatementConnection {
  summary: StatementSummary!   # openingBalance, inflows, outflows, closingBalance
  edges: [AccountStatementEdge!]!  pageInfo: PageInfo!
}
type AccountStatementLine {
  posting: Posting!  entryType: JournalEntryType!  effectiveDate: LocalDate!
  description: String!  counterpart: PostingTarget!  amount: Money!  runningBalance: Money!
  transaction: Transaction
}

input CreateAccountInput { idempotencyKey: UUID! name: String! type: AccountType! initialBalance: Decimal! = "0" openingDate: LocalDate color: String icon: AccountIcon }
input UpdateAccountInput { idempotencyKey: UUID! accountId: ID! expectedVersion: Int! name: String type: AccountType initialBalance: Decimal openingDate: LocalDate color: String icon: AccountIcon }
input ArchiveAccountInput { accountId: ID! expectedVersion: Int! }

type Query {
  accounts(filter: AccountFilterInput, orderBy: AccountOrderInput, first: Int, after: String): FinancialAccountConnection!
  account(id: ID!): FinancialAccount
}
type Mutation {
  createAccount(input: CreateAccountInput!): CreateAccountPayload!
  updateAccount(input: UpdateAccountInput!): UpdateAccountPayload!
  archiveAccount(input: ArchiveAccountInput!): ArchiveAccountPayload!
  unarchiveAccount(input: UnarchiveAccountInput!): UnarchiveAccountPayload!
}
```

`AccountFilterInput`: `statuses` (padrão `[ACTIVE]`), `types`, `search`. Ordenação: `NAME`, `TYPE`, `CREATED_AT`, `CURRENT_BALANCE`.

## 6. Critérios de aceite

- **AC-007-01** Criar conta com saldo inicial 1.000,00 → saldo atual 1.000,00, lançamento `OPENING` balanceado contra Saldos Iniciais; receitas do período = 0.
- **AC-007-02** Criar conta com saldo inicial 0 → sem lançamento.
- **AC-007-03** Alterar saldo inicial de 1.000 para 1.200 → `OPENING_ADJUSTMENT` +200; saldo +200; dois lançamentos visíveis no histórico.
- **AC-007-04** Nome duplicado (ignorando caixa/acentos) entre ativas → `ACCOUNT_NAME_TAKEN`; permitido reutilizar nome de conta arquivada.
- **AC-007-05** Arquivar com saldo 0,01 → `ACCOUNT_BALANCE_NOT_ZERO`; com prevista pendente → `ACCOUNT_HAS_PLANNED_TRANSACTIONS`; com saldo 0 e sem pendências → `ARCHIVED`.
- **AC-007-06** Despesa em conta arquivada → `ACCOUNT_ARCHIVED`; arquivar concorrentemente com uma despesa: o resultado final nunca é conta arquivada com saldo ≠ 0.
- **AC-007-07** Extrato: `openingBalance + inflows − outflows = closingBalance` e o `runningBalance` da última linha = `closingBalance`, em qualquer período (property-based sobre datasets gerados).
- **AC-007-08** Extrato paginado: o `runningBalance` da primeira linha da página 2 = `runningBalance` da última linha da página 1 + valor da linha.
- **AC-007-09** Transferência aparece no extrato das duas contas com contrapartida = a outra conta.
- **AC-007-10** Cartão com despesa de 150 → saldo −150; consolidado diminui 150; pagamento (transferência) de 150 → cartão 0.
- **AC-007-11** Mudança CHECKING → CREDIT_CARD com movimentações → `ACCOUNT_TYPE_CHANGE_NOT_ALLOWED`.
- **AC-007-12** `balanceAt(D)` para D antes da abertura = 0.

## 7. Erros

`ACCOUNT_NAME_TAKEN`, `LIMIT_EXCEEDED`, `ACCOUNT_BALANCE_NOT_ZERO`, `ACCOUNT_HAS_PLANNED_TRANSACTIONS`, `ACCOUNT_HAS_ACTIVE_SERIES`, `ACCOUNT_TYPE_CHANGE_NOT_ALLOWED`, `OPENING_DATE_AFTER_TRANSACTIONS`, `ACCOUNT_ARCHIVED`, `PERIOD_TOO_LONG`, SPEC-011.

## 8. Autorização

| Operação | Owner | Admin | Editor | Viewer |
|---|---|---|---|---|
| consultar contas, saldo, extrato | ✔ | ✔ | ✔ | ✔ |
| criar/editar/arquivar/reativar | ✔ | ✔ | ✘ | ✘ |

## 9. Testes

Unitário (regras de arquivamento e tipo), integração (lançamento de abertura, extrato SQL, concorrência AC-006), property (AC-007), GraphQL (contratos, paginação), E2E (cadastro de conta).

## 10. Riscos

Exigir saldo zero para arquivar pode incomodar o usuário; a UI oferece atalho "zerar com transferência ou ajuste de saldo inicial" com explicação.
