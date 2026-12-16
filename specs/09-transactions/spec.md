# SPEC-009 — Movimentações: Receitas, Despesas, Previstas, Liquidação e Recorrência

| Campo | Valor |
|---|---|
| ID | SPEC-009 |
| Status | Em revisão |
| Requisitos cobertos | FR-TRX-01 … FR-TRX-08 |
| Depende de | SPEC-011, SPEC-007, SPEC-008, SPEC-016 |
| Relacionada | SPEC-010 (transferências, estornos, ajustes) |

## 1. Objetivo

Permitir registrar receitas e despesas previstas ou efetivadas, liquidar e cancelar previstas, e gerar previstas a partir de recorrências, com estados, datas e efeitos no razão definidos sem ambiguidade.

## 2. Escopo e atores

Atores: Owner, Admin, Editor (escrita); Viewer (leitura).
Dentro: receita, despesa, liquidação, cancelamento, edição, recorrência, consulta/filtros.
Fora: transferência, estorno, ajuste, reclassificação (SPEC-010); parcelamento (R2); anexos, tags (R2).

## 3. Requisitos funcionais

| ID | Requisito |
|---|---|
| FR-TRX-01 | Criar receita ou despesa **efetivada** (gera lançamento `SETTLEMENT`). |
| FR-TRX-02 | Criar receita ou despesa **prevista** (sem efeito no razão). |
| FR-TRX-03 | Liquidar prevista, com valor, data e conta de liquidação possivelmente diferentes do previsto. |
| FR-TRX-04 | Cancelar prevista. |
| FR-TRX-05 | Editar prevista (todos os campos) e efetivada (somente campos descritivos). |
| FR-TRX-06 | Consultar movimentações com filtros, ordenação e paginação por cursor. |
| FR-TRX-07 | Criar, editar e encerrar séries recorrentes que geram previstas. |
| FR-TRX-08 | Identificar previstas vencidas. |

## 4. Modelo de domínio

`Transaction` (agregado):

| Campo | Tipo | Regras |
|---|---|---|
| `id` | UUID v7 | gerado no servidor |
| `type` | `INCOME` \| `EXPENSE` \| `TRANSFER` | imutável após criação |
| `status` | `PLANNED` \| `SETTLED` \| `PARTIALLY_REVERSED` \| `REVERSED` \| `CANCELLED` | ver §5 |
| `description` | texto 1–200, trim | obrigatório |
| `notes` | texto 0–2000 | opcional |
| `amount` | Money > 0 | valor vigente (previsto ou liquidado) |
| `plannedAmount` | Money? | valor previsto original, preservado após liquidação com valor diferente |
| `reversedAmount` | Money ≥ 0 | Σ estornos (SPEC-010) |
| `accountId` | conta financeira | obrigatório; ativa |
| `categoryId` | categoria | obrigatório para INCOME/EXPENSE; natureza compatível; ativa |
| `competenceDate` | LocalDate | obrigatório; padrão = `dueDate` (prevista) ou `settlementDate` (efetivada) |
| `dueDate` | LocalDate? | obrigatório em PLANNED; preservado após liquidação |
| `settlementDate` | LocalDate? | obrigatório em SETTLED e derivados; ≤ hoje |
| `seriesId`, `occurrenceIndex` | opcionais | vínculo com recorrência |
| `isSeriesException` | bool | ocorrência editada individualmente |
| `origin` | `MANUAL` \| `RECURRENCE` \| `IMPORT` \| `INTEGRATION` | rastreio |
| `importRowId` / `externalId` | opcionais | SPEC-014 |
| `version`, `createdAt/By`, `updatedAt/By` | | SPEC-011 |

### Datas — definições

| Data | Significado | Usada em |
|---|---|---|
| `competenceDate` | Período a que o fato econômico pertence (ex.: luz de novembro paga em dezembro → 2026-11-30 ou 2026-11-01) | relatórios em regime de competência |
| `dueDate` | Data limite combinada para pagar/receber | previstas, vencidas, projeções |
| `settlementDate` | Data em que o dinheiro efetivamente saiu/entrou | razão (`effectiveDate`), saldos, regime de caixa |

## 5. Estados e transições

| De | Evento | Para | Efeito no razão |
|---|---|---|---|
| — | `createTransaction(status: PLANNED)` | PLANNED | nenhum |
| — | `createTransaction(status: SETTLED)` | SETTLED | `SETTLEMENT` |
| PLANNED | `settleTransaction` | SETTLED | `SETTLEMENT` |
| PLANNED | `cancelTransaction` | CANCELLED | nenhum |
| PLANNED | `updateTransaction` | PLANNED | nenhum |
| SETTLED / PARTIALLY_REVERSED | `reverseTransaction` (SPEC-010) | PARTIALLY_REVERSED / REVERSED | `REVERSAL` |
| SETTLED | `adjustTransaction` (SPEC-010) | SETTLED | `ADJUSTMENT_REVERSAL` + `ADJUSTMENT` |
| SETTLED / PARTIALLY_REVERSED | `reclassifyTransaction` (SPEC-010) | inalterado | `RECLASSIFICATION` |
| SETTLED / PARTIALLY_REVERSED | `updateTransaction` (descritivos) | inalterado | nenhum |

Qualquer outra transição → `INVALID_STATE_TRANSITION`. `CANCELLED` e `REVERSED` são terminais.

**Vencida (derivado, não persistido):** `status = PLANNED ∧ dueDate < hoje(workspace)`. Exposto como campo `isOverdue: Boolean!` e filtro `overdue: Boolean`.

## 6. Regras de negócio

- **BR-009-01** A categoria deve ter natureza compatível: INCOME ↔ categoria de receita; EXPENSE ↔ categoria de despesa (`CATEGORY_KIND_MISMATCH`). Pode ser categoria raiz ou subcategoria.
- **BR-009-02** Conta e categoria devem estar ativas e no mesmo workspace no momento de criar, editar (prevista) ou liquidar (`ACCOUNT_ARCHIVED`, `CATEGORY_ARCHIVED`, `NOT_FOUND`).
- **BR-009-03** Criação efetivada: `settlementDate` obrigatória (padrão: hoje), ≤ hoje; `dueDate` opcional; `competenceDate` padrão = `settlementDate`.
- **BR-009-04** Criação prevista: `dueDate` obrigatória (pode ser passada ou futura, dentro do intervalo); `settlementDate` proibida; `competenceDate` padrão = `dueDate`.
- **BR-009-05** Liquidação: input `settlementDate` (padrão hoje, ≤ hoje), `amount` opcional (padrão = `amount` previsto), `accountId` opcional (padrão = conta prevista). Se o valor difere, `plannedAmount` guarda o previsto e `amount` passa a ser o liquidado. `competenceDate` não muda. Gera `SETTLEMENT` com `effectiveDate = settlementDate` e `competenceDate = transaction.competenceDate`.
- **BR-009-06** Liquidação antecipada (antes de `dueDate`) e liquidação com atraso são permitidas; a diferença de valor (juros, multa, desconto) é absorvida no próprio valor liquidado na mesma categoria no R1.
- **BR-009-07** Edição de efetivada: apenas `description` e `notes`. Mudança de valor, conta, data de liquidação ou competência → `adjustTransaction`; de categoria → `reclassifyTransaction` (`FIELD_REQUIRES_ADJUSTMENT`).
- **BR-009-08** Cancelamento: somente PLANNED; `reason` opcional (≤ 500); registrado em auditoria. Movimentação cancelada permanece consultável (filtro por status).
- **BR-009-09** Nenhuma movimentação é excluída fisicamente (SPEC-011 BR-011-71).

### 6.1 Recorrência

`RecurringSeries`: `template` (type INCOME/EXPENSE, description, amount, accountId, categoryId, notes), `rule`, `status` (`ACTIVE` \| `ENDED`), `version`.

`rule`:

| Campo | Regra |
|---|---|
| `frequency` | `WEEKLY` \| `MONTHLY` \| `YEARLY` |
| `interval` | inteiro 1–12 (ex.: a cada 2 meses) |
| `startDate` | LocalDate — data da 1ª ocorrência; define o dia âncora |
| `end` | `NEVER` \| `UNTIL_DATE(untilDate ≥ startDate)` \| `COUNT(1–360)` |

- **BR-009-20** Data da ocorrência `n` (n ≥ 0) é calculada **a partir do `startDate`**, nunca da ocorrência anterior:
  - WEEKLY: `startDate + 7·interval·n` dias.
  - MONTHLY: mês `startDate + interval·n`; dia = `min(diaÂncora, últimoDiaDoMês)`. Ex.: âncora 31/01 → 28/02 (29 em bissexto), 31/03, 30/04, 31/05.
  - YEARLY: ano `+interval·n`; 29/02 em ano não bissexto → 28/02.
- **BR-009-21** Ocorrências são materializadas como movimentações `PLANNED` (`origin = RECURRENCE`, `dueDate = competenceDate = data da ocorrência`) dentro de um **horizonte de 12 meses** a partir de hoje(workspace). Materialização ocorre na criação/edição da série e por job diário.
- **BR-009-22** Idempotência da geração: `UNIQUE(seriesId, occurrenceIndex)`. Rodar o job N vezes produz o mesmo resultado.
- **BR-009-23** Ocorrências **nunca** são geradas para datas anteriores ao `startDate` ou após o fim da série. Ocorrências passadas não liquidadas permanecem `PLANNED` (vencidas).
- **BR-009-24** Edição de ocorrência com escopo (`scope` em `updateTransaction`):
  - `THIS`: altera só a ocorrência; marca `isSeriesException = true`.
  - `THIS_AND_FUTURE`: encerra a série original na ocorrência anterior (`UNTIL_DATE`), cria nova série a partir desta ocorrência com os novos valores; ocorrências `PLANNED` futuras **não-exceção** da série original com data ≥ esta são canceladas (`reason = "SERIES_SPLIT"`) e regeneradas na nova série. Exceções futuras permanecem.
  - `ALL`: atualiza o template; todas as ocorrências `PLANNED` não-exceção (passadas vencidas e futuras) recebem os novos valores. Mudança de `rule` com `ALL` é tratada como `THIS_AND_FUTURE` a partir da primeira ocorrência `PLANNED`.
  - Ocorrências liquidadas/canceladas nunca são alteradas por edição de série.
- **BR-009-25** `endRecurringSeries(seriesId, lastDate)`: status `ENDED`; ocorrências `PLANNED` com `dueDate > lastDate` são canceladas (`reason = "SERIES_ENDED"`).
- **BR-009-26** Série não pode ser criada nem gerar ocorrências se conta ou categoria do template estiver arquivada (garantido por SPEC-007/008: arquivamento exige ausência de séries ativas).
- **BR-009-27** Recorrências geram apenas previstas; não há liquidação automática no R1.

## 7. Consultas, filtros e ordenação

`transactions(filter, orderBy, first, after, last, before)`:

| Filtro | Tipo | Semântica |
|---|---|---|
| `types` | `[TransactionType!]` | IN |
| `statuses` | `[TransactionStatus!]` | IN; padrão: todos exceto CANCELLED |
| `accountIds` | `[ID!]` | conta principal **ou** conta destino (transferências) |
| `categoryIds` | `[ID!]` | inclui subcategorias |
| `dateField` + `from`/`to` | `COMPETENCE` \| `DUE` \| `SETTLEMENT` \| `DATE` + LocalDate | intervalo fechado; `DATE` = liquidação ou, sem ela, vencimento (a data exibida e usada na ordenação da lista; inclui previstas). Padrão: `SETTLEMENT` |
| `overdue` | Boolean | BR §5 |
| `seriesId` | ID | |
| `search` | String 2–100 | `ILIKE` em descrição (com índice trigram) |
| `amountMin`/`amountMax` | Decimal | sobre `amount` |

Ordenação permitida: `SETTLEMENT_DATE`, `DUE_DATE`, `COMPETENCE_DATE`, `AMOUNT`, `CREATED_AT` × `ASC/DESC`; desempate sempre por `id` (cursor estável). Padrão: data relevante ao status DESC (`coalesce(settlementDate, dueDate)`), `id` DESC. Página: padrão 25, máximo 100.

## 8. Contratos GraphQL (rascunho — consolidado na SPEC-012)

```graphql
enum TransactionType { INCOME EXPENSE TRANSFER }
enum TransactionStatus { PLANNED SETTLED PARTIALLY_REVERSED REVERSED CANCELLED }
enum TransactionCreateStatus { PLANNED SETTLED }
enum SeriesEditScope { THIS THIS_AND_FUTURE ALL }

type Transaction implements Node {
  id: ID!
  type: TransactionType!
  status: TransactionStatus!
  description: String!
  notes: String
  amount: Money!
  plannedAmount: Money
  reversedAmount: Money!
  remainingAmount: Money!          # amount − reversedAmount
  account: FinancialAccount!
  destinationAccount: FinancialAccount   # somente TRANSFER
  category: Category                     # nulo em TRANSFER
  competenceDate: LocalDate!
  dueDate: LocalDate
  settlementDate: LocalDate
  isOverdue: Boolean!
  origin: TransactionOrigin!
  series: RecurringSeries
  journalEntries: [JournalEntry!]!       # histórico de efeitos
  version: Int!
  createdAt: DateTime!
  createdBy: UserSummary!
}

input CreateTransactionInput {
  idempotencyKey: UUID!
  type: TransactionType!                 # INCOME | EXPENSE (TRANSFER → createTransfer)
  status: TransactionCreateStatus!
  description: String!
  notes: String
  amount: Decimal!
  accountId: ID!
  categoryId: ID!
  competenceDate: LocalDate
  dueDate: LocalDate
  settlementDate: LocalDate
}
input SettleTransactionInput {
  idempotencyKey: UUID!  transactionId: ID!  expectedVersion: Int!
  settlementDate: LocalDate  amount: Decimal  accountId: ID
}
input CancelTransactionInput { idempotencyKey: UUID! transactionId: ID! expectedVersion: Int! reason: String }
input UpdateTransactionInput {
  transactionId: ID!  expectedVersion: Int!  scope: SeriesEditScope = THIS
  description: String  notes: String  amount: Decimal  accountId: ID  categoryId: ID
  competenceDate: LocalDate  dueDate: LocalDate
}
input CreateRecurringSeriesInput {
  idempotencyKey: UUID!
  type: TransactionType!  description: String!  notes: String  amount: Decimal!
  accountId: ID!  categoryId: ID!
  frequency: RecurrenceFrequency!  interval: Int! = 1  startDate: LocalDate!
  endType: RecurrenceEndType!  untilDate: LocalDate  occurrenceCount: Int
}

type Mutation {
  createTransaction(input: CreateTransactionInput!): CreateTransactionPayload!
  settleTransaction(input: SettleTransactionInput!): SettleTransactionPayload!
  cancelTransaction(input: CancelTransactionInput!): CancelTransactionPayload!
  updateTransaction(input: UpdateTransactionInput!): UpdateTransactionPayload!
  createRecurringSeries(input: CreateRecurringSeriesInput!): CreateRecurringSeriesPayload!
  endRecurringSeries(input: EndRecurringSeriesInput!): EndRecurringSeriesPayload!
}
type Query {
  transactions(filter: TransactionFilterInput, orderBy: TransactionOrderInput, first: Int, after: String, last: Int, before: String): TransactionConnection!
  transaction(id: ID!): Transaction
  recurringSeries(first: Int, after: String): RecurringSeriesConnection!
}
```

Payloads seguem o padrão `{ <entidade>, errors: [<Op>Error!] }` com union dos erros listados em §10.

## 9. Critérios de aceite

- **AC-009-01** Dada conta com saldo 1.000,00, quando crio despesa efetivada de 200,00 hoje, então saldo atual = 800,00, existe 1 lançamento `SETTLEMENT` balanceado e status = SETTLED.
- **AC-009-02** Quando crio despesa prevista de 200,00 com vencimento futuro, então saldo atual não muda, saldo projetado na data de vencimento diminui 200,00 e não existe lançamento.
- **AC-009-03** Dada prevista de 200,00 vencendo em 10/12, quando liquido em 12/12 por 210,00, então `amount = 210,00`, `plannedAmount = 200,00`, `settlementDate = 12/12`, `dueDate = 10/12`, `competenceDate` inalterada, lançamento com `effectiveDate = 12/12`.
- **AC-009-04** Quando tento liquidar com `settlementDate` futura, então `DATE_IN_FUTURE`.
- **AC-009-05** Quando tento liquidar uma movimentação já SETTLED, então `INVALID_STATE_TRANSITION` (sem segundo lançamento).
- **AC-009-06** Quando cancelo uma prevista, então status = CANCELLED, nenhum lançamento, auditoria registrada; nova tentativa de liquidar → `INVALID_STATE_TRANSITION`.
- **AC-009-07** Quando tento alterar `amount` de uma efetivada via `updateTransaction`, então `FIELD_REQUIRES_ADJUSTMENT`.
- **AC-009-08** Quando uso categoria de receita numa despesa, então `CATEGORY_KIND_MISMATCH`.
- **AC-009-09** Dada prevista com `dueDate` = ontem (fuso do workspace), então `isOverdue = true`; com `dueDate` = hoje, `isOverdue = false`.
- **AC-009-10** Dada série mensal iniciando em 31/01/2027, então as datas são 31/01, 28/02, 31/03, 30/04, 31/05 (2028: 29/02).
- **AC-009-11** (property) Para qualquer regra válida, as datas geradas são estritamente crescentes, ≥ `startDate`, respeitam o fim, e o número de ocorrências com `COUNT(n)` é exatamente n (quando no horizonte).
- **AC-009-12** Executar o job de materialização 2 vezes não cria ocorrências duplicadas.
- **AC-009-13** Edição `THIS_AND_FUTURE` na 4ª ocorrência de série mensal: ocorrências 1–3 inalteradas; série original termina na 3ª; nova série a partir da 4ª; ocorrências futuras liquidadas e exceções preservadas.
- **AC-009-14** Edição `ALL` não altera ocorrências liquidadas nem canceladas.
- **AC-009-15** Filtro `categoryIds=[pai]` retorna movimentações do pai e das subcategorias.
- **AC-009-16** Paginação: percorrer todas as páginas com `first=25` retorna cada movimentação exatamente uma vez, mesmo com novas inserções durante a navegação ordenada por data DESC (novas não aparecem em páginas já percorridas nem duplicam).
- **AC-009-17** `first=101` → erro de validação `PAGE_SIZE_EXCEEDED`.

## 10. Cenários de erro

| Código | Situação |
|---|---|
| `NOT_FOUND` | movimentação/conta/categoria inexistente ou de outro workspace |
| `ACCOUNT_ARCHIVED`, `CATEGORY_ARCHIVED` | recurso arquivado |
| `CATEGORY_KIND_MISMATCH` | natureza incompatível |
| `CATEGORY_REQUIRED` | INCOME/EXPENSE sem categoria |
| `INVALID_STATE_TRANSITION` | transição não permitida |
| `FIELD_REQUIRES_ADJUSTMENT` | edição de campo financeiro em efetivada |
| `DUE_DATE_REQUIRED`, `SETTLEMENT_DATE_NOT_ALLOWED` | combinação de datas inválida |
| `INVALID_RECURRENCE_RULE` | interval/count/until inválidos |
| SPEC-011 | escala, faixa, datas, versão, idempotência |

## 11. Autorização

| Operação | Owner | Admin | Editor | Viewer |
|---|---|---|---|---|
| consultar | ✔ | ✔ | ✔ | ✔ |
| criar/editar/liquidar/cancelar | ✔ | ✔ | ✔ | ✘ |
| séries recorrentes | ✔ | ✔ | ✔ | ✘ |

## 12. Estratégia de testes

| AC | Nível |
|---|---|
| 01–09 | Unitário (agregado) + integração (Postgres) + GraphQL |
| 10–11 | Unitário + property-based (gerador de regras e datas) |
| 12–14 | Integração (job + Postgres) |
| 15–17 | GraphQL integração com dataset semeado |
| E2E | Playwright: criar prevista → liquidar → ver saldo |

## 13. Dependências e riscos

- Edição de séries é a parte mais propensa a bugs — cobertura property-based e casos tabelados.
- Horizonte de 12 meses gera até 52 ocorrências/ano por série semanal — volume aceitável (A01).
