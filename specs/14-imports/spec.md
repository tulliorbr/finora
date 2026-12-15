# SPEC-014 — Importação de Extratos CSV

| Campo | Valor |
|---|---|
| ID | SPEC-014 |
| Status | Em revisão |
| Requisitos cobertos | FR-IMP-01 … FR-IMP-05 |
| Depende de | SPEC-009, SPEC-011, SPEC-013 (upload REST), SPEC-016 |

## 1. Objetivo

Importar extratos CSV para uma conta, com mapeamento de colunas, validação, pré-visualização, detecção de duplicidades e confirmação explícita, processando de forma assíncrona sem serviços externos.

## 2. Requisitos funcionais

| ID | Requisito |
|---|---|
| FR-IMP-01 | Enviar arquivo CSV para uma conta. |
| FR-IMP-02 | Mapear colunas e formatos (data, valor, descrição, identificador externo). |
| FR-IMP-03 | Pré-visualizar linhas válidas, inválidas e duplicadas, com ajuste de categoria e exclusão de linhas. |
| FR-IMP-04 | Confirmar a importação, criando movimentações efetivadas de forma atômica e idempotente. |
| FR-IMP-05 | Salvar e reutilizar perfis de mapeamento por conta. |

## 3. Ciclo de vida do lote (`ImportBatch`)

```mermaid
stateDiagram-v2
  [*] --> UPLOADED
  UPLOADED --> PARSED: job detecta encoding/separador/cabeçalho
  UPLOADED --> FAILED: arquivo ilegível
  PARSED --> VALIDATING: setImportMapping
  VALIDATING --> PREVIEW_READY: job valida e detecta duplicidades
  PREVIEW_READY --> VALIDATING: novo mapeamento
  PREVIEW_READY --> IMPORTING: confirmImport
  IMPORTING --> COMPLETED
  IMPORTING --> FAILED: rollback total
  UPLOADED --> EXPIRED
  PARSED --> EXPIRED
  PREVIEW_READY --> EXPIRED: 7 dias sem confirmação
  PREVIEW_READY --> CANCELLED: cancelImport
```

## 4. Regras de negócio

### 4.1 Upload e parsing

- **BR-014-01** Upload via `POST /api/imports` (multipart: `file`, `accountId`), máx. **5 MB** e **20.000 linhas** (`FILE_TOO_LARGE`, `TOO_MANY_ROWS`). Tipos aceitos: `text/csv`, `text/plain`, `application/vnd.ms-excel` com extensão `.csv`/`.txt`. Resposta `202` com `importId`.
- **BR-014-02** Arquivo armazenado no Postgres (`bytea`) até conclusão/expiração — sem object storage no R1.
- **BR-014-03** Detecção: encoding (UTF-8 com/sem BOM, Windows-1252/ISO-8859-1 por heurística de bytes inválidos em UTF-8); separador entre `;`, `,`, `\t`, `|` (mais consistente nas 50 primeiras linhas); presença de cabeçalho. O usuário pode sobrescrever tudo no mapeamento.
- **BR-014-04** Parsing conforme RFC 4180 (aspas, quebras de linha em campo entre aspas).

### 4.2 Mapeamento

- **BR-014-10** Campos: `dateColumn` + `dateFormat` (`dd/MM/yyyy`, `yyyy-MM-dd`, `dd/MM/yy`, `MM/dd/yyyy`); valor como `amountColumn` (com sinal) **ou** `creditColumn` + `debitColumn`; `decimalSeparator` (`,` ou `.`) e `thousandsSeparator` (`.`, `,`, espaço ou nenhum); `descriptionColumns` (1–3, concatenadas com " - "); `externalIdColumn` opcional; `invertSign` (extratos de cartão em que compra é positiva); `skipRows` iniciais.
- **BR-014-11** Perfil de mapeamento salvo por conta (`ImportProfile`) e sugerido automaticamente quando o cabeçalho coincide.

### 4.3 Validação de linhas

- **BR-014-20** Linha válida: data parseável e dentro de SPEC-011 BR-011-43 e ≤ hoje; valor parseável, ≠ 0, escala ≤ 2 casas e dentro da faixa; descrição não vazia após trim (truncada em 200 com aviso).
- **BR-014-21** Valor > 0 → `INCOME`; < 0 → `EXPENSE` com `amount = |valor|`. Movimentações importadas são **efetivadas** (`settlementDate = competenceDate = data`), `origin = IMPORT`.
- **BR-014-22** Categoria: sugerida pela última categoria usada em movimentação da mesma conta com descrição normalizada igual; senão "Outras receitas"/"Outras despesas". Usuário pode alterar por linha antes de confirmar.
- **BR-014-23** Linhas inválidas são exibidas com motivo e nunca importadas.

### 4.4 Duplicidades

- **BR-014-30** `descNorm` = descrição em maiúsculas, sem acentos, espaços colapsados, sem dígitos de sequência típicos (ex.: `*1234`). `fingerprint = SHA-256(accountId | data | valor com sinal | descNorm)`.
- **BR-014-31** Classificação de cada linha válida:
  - `DUPLICATE` — (a) `externalId` já importado na mesma conta; ou (b) a k-ésima ocorrência de um `fingerprint` no arquivo, quando já existem ≥ k movimentações importadas com esse fingerprint na conta (permite duas compras idênticas legítimas no mesmo dia).
  - `POSSIBLE_DUPLICATE` — existe movimentação efetivada (qualquer origem) na conta com mesmo valor com sinal e `settlementDate` a até ±2 dias, ainda não pareada com outra linha do arquivo.
  - `NEW` — demais.
- **BR-014-32** Padrão: `NEW` incluída; `DUPLICATE` excluída e não incluível; `POSSIBLE_DUPLICATE` excluída por padrão e incluível manualmente.

### 4.5 Confirmação

- **BR-014-40** `confirmImport(importId, idempotencyKey, expectedVersion)` só em `PREVIEW_READY`; reexecuta a detecção de duplicidade (o razão pode ter mudado desde a pré-visualização).
- **BR-014-41** Processamento em job; todas as movimentações, lançamentos, saldos e auditoria em **uma única transação de banco** (tudo ou nada). Conta deve estar ativa.
- **BR-014-42** Cada movimentação guarda `importRowId`, `externalId` e `fingerprint`. Resultado: contagens de importadas, ignoradas (duplicadas, inválidas, excluídas pelo usuário).
- **BR-014-43** Lotes não confirmados expiram em 7 dias; arquivo e linhas são expurgados (BR-011-72). Lotes concluídos mantêm metadados e contagens; o arquivo bruto é expurgado após 30 dias.

### 4.6 Processamento assíncrono

- **BR-014-50** Todos os passos pesados usam a fila em tabela `background_job` (`FOR UPDATE SKIP LOCKED`), com tentativas (máx. 3, backoff exponencial) e status consultável. Cliente faz polling da query `import(id)` (intervalo sugerido 1–2 s). Sem subscriptions.

### 4.7 Fixtures

- **BR-014-60** `fixtures/imports/` contém CSVs **simulados**, com nome e primeira linha de comentário identificando `DADOS SIMULADOS`, cobrindo formatos de bancos brasileiros genéricos (sem marcas reais), Latin-1, separador `;`, colunas débito/crédito, cartão com sinal invertido, linhas inválidas e duplicadas.

## 5. Contratos

REST: `POST /api/imports` → `202 { "importId": "..." }` (SPEC-013).

```graphql
enum ImportStatus { UPLOADED PARSED VALIDATING PREVIEW_READY IMPORTING COMPLETED FAILED EXPIRED CANCELLED }
enum ImportRowClassification { NEW DUPLICATE POSSIBLE_DUPLICATE INVALID }
type ImportBatch implements Node {
  id: ID!  status: ImportStatus!  account: FinancialAccount!  fileName: String!
  detected: ImportDetection  mapping: ImportMapping
  rows(classification: [ImportRowClassification!], first: Int, after: String): ImportRowConnection!
  summary: ImportSummary   # contagens e totais de entradas/saídas a importar
  error: String  version: Int!
}
type Query { import(id: ID!): ImportBatch  imports(first: Int, after: String): ImportBatchConnection! }
type Mutation {
  setImportMapping(input: SetImportMappingInput!): SetImportMappingPayload!
  updateImportRows(input: UpdateImportRowsInput!): UpdateImportRowsPayload!   # incluir/excluir, categoria
  confirmImport(input: ConfirmImportInput!): ConfirmImportPayload!
  cancelImport(input: CancelImportInput!): CancelImportPayload!
}
```

## 6. Critérios de aceite

- **AC-014-01** CSV Latin-1 com `;` e vírgula decimal é detectado corretamente; acentos preservados.
- **AC-014-02** Linha com data `31/02/2026` → `INVALID` com motivo; demais seguem.
- **AC-014-03** Importar o mesmo arquivo duas vezes: na segunda, todas as linhas `DUPLICATE`; nada importado.
- **AC-014-04** Arquivo com duas linhas idênticas (dois cafés de 5,00) importado pela primeira vez: ambas `NEW`; reimportado: ambas `DUPLICATE`.
- **AC-014-05** Movimentação manual de −120,00 em 10/12 e linha −120,00 em 11/12 → `POSSIBLE_DUPLICATE`.
- **AC-014-06** `confirmImport` repetido com a mesma chave → uma única importação.
- **AC-014-07** Falha injetada na linha 500 de 1.000 → status `FAILED`, nenhuma movimentação criada, saldo inalterado.
- **AC-014-08** Arquivo de 6 MB → `FILE_TOO_LARGE` (413) sem criar lote.
- **AC-014-09** 20.000 linhas processadas até `PREVIEW_READY` em < 30 s e confirmadas em < 60 s no ambiente de CI.
- **AC-014-10** Viewer não pode enviar nem confirmar; usuário de outro workspace recebe 404 ao consultar o lote.
- **AC-014-11** Após confirmação, saldo da conta = saldo anterior + Σ valores importados; reconciliação sem divergência.

## 7. Autorização

| Operação | Owner | Admin | Editor | Viewer |
|---|---|---|---|---|
| enviar/mapear/confirmar/cancelar | ✔ | ✔ | ✔ | ✘ |
| consultar lotes | ✔ | ✔ | ✔ | ✔ |

## 8. Testes

Unitário (parser, detecção, normalização, classificação), property (classificação estável e idempotente), integração (job + Postgres, atomicidade AC-007), REST (upload/limites), GraphQL, E2E (fluxo completo com fixture simulada).

## 9. Riscos

Heurística de encoding pode errar em arquivos curtos → usuário pode sobrescrever; pré-visualização mostra amostra antes de validar.
