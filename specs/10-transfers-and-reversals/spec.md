# SPEC-010 — Transferências, Estornos, Ajustes e Reclassificação

| Campo | Valor |
|---|---|
| ID | SPEC-010 |
| Status | Em revisão |
| Requisitos cobertos | FR-TRF-01, FR-TRF-02, FR-REV-01, FR-REV-02, FR-REV-03 |
| Depende de | SPEC-011, SPEC-009, SPEC-007 |

## 1. Objetivo

Definir transferências atômicas entre contas do mesmo workspace e todas as formas de corrigir ou desfazer efeitos financeiros **sem apagar histórico**: estorno (evento de negócio), ajuste (correção de erro de registro) e reclassificação (correção de categoria).

## 2. Distinção fundamental

| Operação | Quando usar | Data efetiva dos lançamentos | Altera relatórios passados? |
|---|---|---|---|
| **Estorno** (`reverseTransaction`) | Algo aconteceu depois: devolução, reembolso, chargeback, cancelamento de compra | **data do estorno** (≥ liquidação, ≤ hoje) | Não — o efeito aparece no período do estorno |
| **Ajuste** (`adjustTransaction`) | O registro estava errado (valor digitado errado, conta errada, data errada) | **datas originais** (reverte na data original, relança na data corrigida) | Sim — corrige o passado; histórico preservado nos lançamentos e na auditoria |
| **Reclassificação** (`reclassifyTransaction`) | Categoria errada | data de liquidação original | Sim, apenas a distribuição por categoria |

## 3. Requisitos funcionais

| ID | Requisito |
|---|---|
| FR-TRF-01 | Transferir valor entre duas contas financeiras do workspace, efetivada ou prevista. |
| FR-TRF-02 | Transferência nunca é registrada parcialmente. |
| FR-REV-01 | Estornar movimentação efetivada total ou parcialmente (parcial somente receita/despesa). |
| FR-REV-02 | Ajustar valor, conta(s), data de liquidação ou competência de movimentação efetivada. |
| FR-REV-03 | Reclassificar categoria de receita/despesa efetivada. |

## 4. Regras de negócio

### 4.1 Transferências

- **BR-010-01** Transferência é **uma** `Transaction` de tipo `TRANSFER`, com `accountId` (origem) e `destinationAccountId` (destino), **sem categoria**.
- **BR-010-02** Origem ≠ destino (`SAME_ACCOUNT_TRANSFER`); ambas ativas, do mesmo workspace e da mesma moeda.
- **BR-010-03** Efetivada: **um único lançamento** `SETTLEMENT` com duas partidas (destino +V; origem −V), gravado em uma transação de banco junto com a atualização dos dois saldos, a chave de idempotência e a auditoria. Falha em qualquer passo → rollback total.
- **BR-010-04** Prevista: permitida (ex.: aplicação agendada); segue SPEC-009 para liquidação/cancelamento; liquidação pode alterar valor e data, não as contas (alterar contas = cancelar e criar nova).
- **BR-010-05** Não há verificação de saldo suficiente: contas podem ficar negativas (cheque especial, cartão). A UI exibe alerta não bloqueante quando o saldo resultante da origem `ASSET` ficar negativo.
- **BR-010-06** Pagamento de fatura de cartão = transferência de conta `ASSET` para conta `CREDIT_CARD` (reduz a dívida). Transferências **não** são receita nem despesa em nenhum relatório.
- **BR-010-07** Travas das duas contas adquiridas em ordem crescente de id (SPEC-011 BR-011-61).

### 4.2 Estornos

- **BR-010-10** Permitido em `SETTLED` e `PARTIALLY_REVERSED`. Input: `amount` opcional (padrão = `remainingAmount`), `reversalDate` (padrão hoje; `settlementDate ≤ reversalDate ≤ hoje`), `reason` obrigatório (3–500 caracteres).
- **BR-010-11** `0 < amount ≤ remainingAmount` (`REVERSAL_EXCEEDS_REMAINING`).
- **BR-010-12** Transferências: somente estorno **total** (`amount` = `remainingAmount`), senão `PARTIAL_REVERSAL_NOT_ALLOWED`.
- **BR-010-13** **Efeito líquido** de uma movimentação = Σ das partidas de todos os seus lançamentos por conta do razão. Invariante **INV-010-A**: para movimentação não totalmente estornada, o efeito líquido tem exatamente duas contas com saldo não nulo, `+R` e `−R`, onde `R = remainingAmount`. Para `REVERSED`, efeito líquido = 0 em todas as contas.
- **BR-010-14** O lançamento `REVERSAL` de valor `E` contém as partidas do efeito líquido com sinais invertidos e escaladas para `E` (exato, pois são duas partidas de módulo R → ±E). `effectiveDate = competenceDate = reversalDate`; `reversesEntryId` = lançamento `SETTLEMENT`.
- **BR-010-15** Após o estorno: `reversedAmount += E`; status = `REVERSED` se `reversedAmount = amount`, senão `PARTIALLY_REVERSED`.
- **BR-010-16** A conta financeira e a categoria afetadas devem estar ativas (INV-08). Se arquivadas, `ACCOUNT_ARCHIVED` / `CATEGORY_ARCHIVED` — o usuário reativa antes. (Arquivamento de conta exige saldo zero e de categoria exige ausência de previstas; ver SPEC-007/008.)
- **BR-010-17** Um estorno não pode ser estornado nem editado. Estorno indevido é corrigido registrando uma nova movimentação.
- **BR-010-18** Exemplo — despesa de 200,00 em Mercado, estorno parcial de 50,00:

| Lançamento | Conta corrente | Despesa:Mercado |
|---|---|---|
| SETTLEMENT (05/12) | −200,00 | +200,00 |
| REVERSAL (10/12) | +50,00 | −50,00 |
| **Efeito líquido** | **−150,00** | **+150,00** |

### 4.3 Ajustes

- **BR-010-20** Permitido somente em `SETTLED` (não em `PARTIALLY_REVERSED`/`REVERSED`: `ADJUSTMENT_NOT_ALLOWED`). Campos ajustáveis: `amount`, `accountId`, `destinationAccountId` (TRANSFER), `settlementDate` (≤ hoje), `competenceDate`. `reason` obrigatório.
- **BR-010-21** Ajuste sem nenhuma diferença → `NO_CHANGES`.
- **BR-010-22** Em uma transação de banco: (1) lançamento `ADJUSTMENT_REVERSAL` anulando todo o efeito líquido atual, com as **datas efetiva e de competência vigentes antes do ajuste**; (2) lançamento `ADJUSTMENT` com o novo efeito, nas **novas** datas; (3) atualização da `Transaction` (`version + 1`); (4) auditoria com antes/depois.
- **BR-010-23** A movimentação mantém o mesmo `id`. O histórico completo fica em `journalEntries`.
- **BR-010-24** Exemplo — despesa registrada como 200,00 em 05/12, valor correto 220,00 em 04/12:

| Lançamento | Data efetiva | Conta | Categoria |
|---|---|---|---|
| SETTLEMENT | 05/12 | −200 | +200 |
| ADJUSTMENT_REVERSAL | 05/12 | +200 | −200 |
| ADJUSTMENT | 04/12 | −220 | +220 |

### 4.4 Reclassificação

- **BR-010-30** Permitida em `SETTLED` e `PARTIALLY_REVERSED` de INCOME/EXPENSE. Nova categoria: ativa, mesma natureza, diferente da atual (`NO_CHANGES`).
- **BR-010-31** Lançamento `RECLASSIFICATION` move o efeito líquido `R` da categoria atual para a nova, com `effectiveDate = settlementDate` e `competenceDate = competenceDate` da movimentação. A conta financeira não é tocada (saldo inalterado).
- **BR-010-32** `transaction.categoryId` passa a ser a nova categoria; estornos futuros afetam a nova categoria.

### 4.5 Atomicidade (comum)

- **BR-010-40** Cada mutation desta spec executa em **uma única transação de banco**, incluindo idempotência, saldos, lançamentos, atualização da movimentação e auditoria.
- **BR-010-41** O componente de gravação do razão é o único ponto que insere lançamentos; ele valida INV-01 antes de persistir e o banco revalida no commit.

## 5. Contratos GraphQL (rascunho)

```graphql
input CreateTransferInput {
  idempotencyKey: UUID!
  status: TransactionCreateStatus!
  fromAccountId: ID!  toAccountId: ID!  amount: Decimal!
  description: String = "Transferência"  notes: String
  competenceDate: LocalDate  dueDate: LocalDate  settlementDate: LocalDate
}
input ReverseTransactionInput {
  idempotencyKey: UUID!  transactionId: ID!  expectedVersion: Int!
  amount: Decimal  reversalDate: LocalDate  reason: String!
}
input AdjustTransactionInput {
  idempotencyKey: UUID!  transactionId: ID!  expectedVersion: Int!
  amount: Decimal  accountId: ID  destinationAccountId: ID
  settlementDate: LocalDate  competenceDate: LocalDate  reason: String!
}
input ReclassifyTransactionInput {
  idempotencyKey: UUID!  transactionId: ID!  expectedVersion: Int!  categoryId: ID!  reason: String
}

type JournalEntry implements Node {
  id: ID!  type: JournalEntryType!  effectiveDate: LocalDate!  competenceDate: LocalDate!
  postings: [Posting!]!  reverses: JournalEntry  reason: String
  createdAt: DateTime!  createdBy: UserSummary!
}
type Posting { target: PostingTarget!  amount: Money! }   # positivo = débito
union PostingTarget = FinancialAccount | Category | SystemLedgerAccount

type Mutation {
  createTransfer(input: CreateTransferInput!): CreateTransferPayload!
  reverseTransaction(input: ReverseTransactionInput!): ReverseTransactionPayload!
  adjustTransaction(input: AdjustTransactionInput!): AdjustTransactionPayload!
  reclassifyTransaction(input: ReclassifyTransactionInput!): ReclassifyTransactionPayload!
}
```

> O nome `transferBetweenAccounts` do briefing foi padronizado para `createTransfer` (convenção `verboSubstantivo`).

## 6. Critérios de aceite

- **AC-010-01** Dadas contas A (1.000) e B (0), quando transfiro 300 de A para B, então A = 700, B = 300, consolidado inalterado, 1 lançamento com 2 partidas, receitas e despesas do período inalteradas.
- **AC-010-02** Dada falha injetada após inserir a primeira partida (teste com interceptor), então nenhum lançamento, partida, saldo, chave de idempotência ou auditoria persiste.
- **AC-010-03** Transferência para a mesma conta → `SAME_ACCOUNT_TRANSFER`; para conta arquivada → `ACCOUNT_ARCHIVED`; para conta de outro workspace → `NOT_FOUND`.
- **AC-010-04** Dada despesa de 200 liquidada em 05/12, quando estorno 50 em 10/12, então saldo da conta +50, despesa líquida da categoria = 150, status `PARTIALLY_REVERSED`, `remainingAmount = 150`; relatório de caixa de 01–09/12 mostra despesa 200 e de 10–31/12 mostra −50 na categoria.
- **AC-010-05** Em seguida, estorno sem `amount` → estorna 150; status `REVERSED`; efeito líquido zero; novo estorno → `INVALID_STATE_TRANSITION`.
- **AC-010-06** Estorno de 250 em despesa de 200 → `REVERSAL_EXCEEDS_REMAINING`.
- **AC-010-07** Estorno parcial de transferência → `PARTIAL_REVERSAL_NOT_ALLOWED`; total → saldos das duas contas voltam ao estado anterior.
- **AC-010-08** `reversalDate` anterior à liquidação ou futura → `INVALID_REVERSAL_DATE` / `DATE_IN_FUTURE`.
- **AC-010-09** Ajuste conforme BR-010-24: saldo final da conta reflete −220; saldo em 04/12 já inclui −220; saldo em 05/12 não inclui os 200 originais; 3 lançamentos; auditoria com antes/depois.
- **AC-010-10** Ajuste de conta (A → B): saldo de A volta, B recebe o efeito; categoria inalterada.
- **AC-010-11** Ajuste em `PARTIALLY_REVERSED` → `ADJUSTMENT_NOT_ALLOWED`.
- **AC-010-12** Reclassificação de Mercado → Restaurantes em despesa com estorno parcial de 50 (R = 150): Mercado líquido 0 para essa movimentação, Restaurantes +150, saldo da conta inalterado.
- **AC-010-13** (property) Para qualquer sequência válida de estornos parciais, ajustes e reclassificações sobre uma movimentação: INV-010-A vale após cada passo e `Σ partidas de conta financeira = −remainingAmount` (despesa) / `+remainingAmount` (receita).
- **AC-010-14** (property) Estornar totalmente qualquer movimentação restaura os saldos de todas as contas do razão envolvidas ao valor que teriam sem ela.
- **AC-010-15** 20 estornos parciais **concorrentes** de 10 sobre despesa de 100 com mesmo `expectedVersion`: exatamente 1 sucede por versão; com retentativas do cliente com versão atualizada, Σ estornos nunca excede 100.

## 7. Cenários de erro

| Código | Situação |
|---|---|
| `SAME_ACCOUNT_TRANSFER` | origem = destino |
| `REVERSAL_EXCEEDS_REMAINING` | estorno maior que o saldo estornável |
| `PARTIAL_REVERSAL_NOT_ALLOWED` | estorno parcial de transferência |
| `INVALID_REVERSAL_DATE` | antes da liquidação |
| `ADJUSTMENT_NOT_ALLOWED` | ajuste fora de SETTLED |
| `NO_CHANGES` | ajuste/reclassificação sem diferença |
| `REASON_REQUIRED` | motivo ausente/curto |
| SPEC-009/011 | demais |

## 8. Autorização

| Operação | Owner | Admin | Editor | Viewer |
|---|---|---|---|---|
| transferir | ✔ | ✔ | ✔ | ✘ |
| estornar / ajustar / reclassificar | ✔ | ✔ | ✔ | ✘ |

## 9. Estratégia de testes

Unitário (cálculo de efeito líquido e partidas), property-based (AC-013/014), integração Postgres (AC-001..012), falha injetada (AC-002), concorrência (AC-015), GraphQL (contratos e erros), E2E Playwright (transferência e estorno).

## 10. Riscos

- Ajustes retroativos alteram relatórios passados: mitigado por auditoria e visualização do histórico de lançamentos na UI.
- Usuários podem confundir estorno e ajuste: a UI apresenta as duas ações com textos explicativos (SPEC-001).
