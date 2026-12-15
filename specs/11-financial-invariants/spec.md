# SPEC-011 — Regras Financeiras e Invariantes

| Campo | Valor |
|---|---|
| ID | SPEC-011 |
| Status | Em revisão |
| Requisitos cobertos | NFR-FIN-01 … NFR-FIN-14 |
| Depende de | SPEC-000 (Q2, Q3, Q4, Q7, Q11 aprovadas) |
| ADRs relacionados | ADR-0003, ADR-0004, ADR-0005 |

## 1. Objetivo

Definir, de forma verificável, a representação de valores monetários, o modelo de razão (ledger), o cálculo de saldos, as regras de datas, a idempotência, a concorrência e a auditoria. **Todas as demais specs financeiras herdam estas regras**; em caso de conflito, esta spec prevalece.

## 2. Escopo

Dentro: dinheiro, arredondamento, partidas dobradas, saldos, reconciliação, datas/fusos, idempotência, concorrência, auditoria, imutabilidade.
Fora: multimoeda (R2), fechamento de período (R2), regras fiscais.

## 3. Requisitos não funcionais financeiros

| ID | Requisito |
|---|---|
| NFR-FIN-01 | Nenhum valor monetário é representado com tipo de ponto flutuante binário em nenhuma camada. |
| NFR-FIN-02 | Valores têm moeda explícita; operações entre moedas diferentes são rejeitadas. |
| NFR-FIN-03 | Nenhum arredondamento implícito em valores informados pelo usuário. |
| NFR-FIN-04 | Todo efeito financeiro é registrado como lançamento balanceado e imutável. |
| NFR-FIN-05 | Saldo armazenado é sempre igual à soma das partidas (verificável a qualquer momento). |
| NFR-FIN-06 | Operações compostas (transferência, ajuste, importação) são atômicas. |
| NFR-FIN-07 | Mutations financeiras são idempotentes por chave fornecida pelo cliente. |
| NFR-FIN-08 | Alterações concorrentes não causam perda de atualização nem saldo incorreto. |
| NFR-FIN-09 | Nenhum registro financeiro é excluído fisicamente. |
| NFR-FIN-10 | Toda operação de escrita gera evento de auditoria com autor, instante e correlação. |
| NFR-FIN-11 | Datas de negócio não dependem do fuso do servidor nem do cliente. |
| NFR-FIN-12 | Correções preservam histórico (estorno/ajuste/reclassificação), nunca UPDATE de efeito. |
| NFR-FIN-13 | Invariantes críticos são garantidos também pelo banco de dados (defesa em profundidade). |
| NFR-FIN-14 | Divergência de reconciliação é detectada, medida e alertada. |

## 4. Regras de negócio

### 4.1 Dinheiro

- **BR-011-01** `Money = (amount: decimal, currency: CurrencyCode ISO 4217)`. Value object imutável; igualdade por valor.
- **BR-011-02** Cada workspace tem uma **moeda única** (`BRL` por padrão), definida na criação e **imutável após o primeiro lançamento**. Toda conta do workspace usa essa moeda.
- **BR-011-03** Unidade mínima por moeda (tabela ISO 4217): BRL/USD/EUR = 2 casas; JPY = 0; BHD = 3. No R1 só a moeda do workspace é usada.
- **BR-011-04** Um valor informado com mais casas decimais que a unidade mínima da moeda é **rejeitado** (`INVALID_MONEY_SCALE`). Zeros à direita são aceitos (`10.500` = `10.50`).
- **BR-011-05** Valores de movimentação são informados **sempre positivos**; o sinal contábil é derivado do tipo (receita, despesa, transferência). Limites: `0.01 ≤ amount ≤ 999999999999.99` (`AMOUNT_OUT_OF_RANGE`).
- **BR-011-06** Saldo inicial de conta pode ser negativo, zero ou positivo, com o mesmo limite absoluto.
- **BR-011-07** Persistência: `numeric(19,4)` no PostgreSQL; `decimal` em C#. A escala 4 é reserva para moedas de 3 casas; o domínio garante a escala da moeda.
- **BR-011-08** Transporte: escalar GraphQL `Decimal` serializado como **string** no formato `^-?\d{1,15}(\.\d{1,4})?$` (sem expoente, sem separador de milhar, ponto como separador decimal). Entrada como número JSON é rejeitada.
- **BR-011-09** Frontend: dinheiro nunca é convertido para `number`; formatação via `Intl.NumberFormat('pt-BR', { style: 'currency' })` sobre string/decimal. O frontend **não** calcula saldos, totais nem indicadores exibidos como oficiais (somente soma visual de rascunho em formulários, como pré-visualização de rateio, não persistida).

### 4.2 Arredondamento

- **BR-011-10** Operações de soma/subtração são exatas (sem arredondamento).
- **BR-011-11** Divisão de um valor em partes (rateios, parcelas futuras) usa **alocação por maior resto**: cada parte recebe `floor(total × peso / Σpesos)` na unidade mínima; os centavos restantes são distribuídos um a um às partes com maior resto, desempate pela **menor posição**. Garantia: `Σ partes = total` exatamente.
- **BR-011-12** Percentuais e razões de relatório: cálculo em `decimal`, arredondado **half-even** (`MidpointRounding.ToEven`) para 2 casas **apenas na apresentação**. A soma de percentuais exibidos pode diferir de 100,00% por até `0,01 × n`; isso é documentado na UI.
- **BR-011-13** Nenhum valor arredondado para exibição é reutilizado em cálculo.

### 4.3 Razão (ledger)

- **BR-011-20** Naturezas de conta do razão: `ASSET`, `LIABILITY`, `EQUITY`, `INCOME`, `EXPENSE`.
  - Conta financeira (SPEC-007) de tipo `CREDIT_CARD` → `LIABILITY`; demais tipos → `ASSET`.
  - Categoria de receita → `INCOME`; de despesa → `EXPENSE`.
  - Conta de sistema por workspace: `EQUITY:OPENING_BALANCES` (Saldos Iniciais).
- **BR-011-21** Convenção de sinal das partidas: **positivo = débito, negativo = crédito**.
- **BR-011-22** Tipos de lançamento (`JournalEntryType`): `OPENING`, `OPENING_ADJUSTMENT`, `SETTLEMENT`, `REVERSAL`, `ADJUSTMENT_REVERSAL`, `ADJUSTMENT`, `RECLASSIFICATION`.
- **BR-011-23** Cada lançamento possui: `effectiveDate` (data de caixa), `competenceDate` (data de competência), `type`, `transactionId` (nulo apenas para `OPENING*`, que referenciam a conta), `reversesEntryId` (opcional), `createdAt`, `createdBy`, `correlationId`.
- **BR-011-24** Tabela de efeitos (A = conta financeira, C = categoria, V = valor):

| Evento | Partidas |
|---|---|
| Receita efetivada | A +V ; C(INCOME) −V |
| Despesa efetivada | C(EXPENSE) +V ; A −V |
| Transferência de A1 para A2 | A2 +V ; A1 −V |
| Saldo inicial S da conta A | A +S ; EQUITY:OPENING_BALANCES −S |
| Estorno (parcial ou total) de valor E | partidas do efeito líquido atual com sinais invertidos, proporcionais a E (ver SPEC-010) |
| Reclassificação de despesa de C1 para C2 | C2 +V_líquido ; C1 −V_líquido |

### 4.4 Invariantes

| ID | Invariante | Garantido em |
|---|---|---|
| **INV-01** | Todo lançamento tem ≥ 2 partidas e `Σ amount = 0` por moeda. | Domínio + trigger diferida no commit |
| **INV-02** | Nenhuma partida tem `amount = 0`. | Domínio + `CHECK` |
| **INV-03** | Lançamento, partidas, contas do razão e movimentação pertencem ao mesmo workspace. | Domínio + FKs compostas `(workspace_id, id)` |
| **INV-04** | `journal_entry` e `posting` são append-only (sem UPDATE/DELETE). | Trigger + privilégios do papel da aplicação |
| **INV-05** | Para toda conta do razão: `account_balance.balance = Σ posting.amount`. | Mesma transação de BD + reconciliação |
| **INV-06** | Efeito líquido de uma movimentação efetivada na conta financeira = `±(amount − Σ estornos)`. | Domínio + testes property-based |
| **INV-07** | `Σ estornos de uma movimentação ≤ amount`. | Domínio + `CHECK` em coluna `reversed_amount ≤ amount` |
| **INV-08** | Nenhuma partida é criada em conta financeira ou categoria arquivada. | Domínio (verificação sob trava) |
| **INV-09** | Nenhuma movimentação `PLANNED` referencia conta ou categoria arquivada. | Domínio (pré-condição de arquivamento) |
| **INV-10** | Movimentações `PLANNED` e `CANCELLED` não possuem lançamentos. | Domínio + teste |
| **INV-11** | Movimentações `SETTLED`, `PARTIALLY_REVERSED`, `REVERSED` possuem exatamente 1 lançamento `SETTLEMENT`. | Domínio + índice único parcial |
| **INV-12** | Soma de todas as partidas de um workspace = 0 (consequência de INV-01; usada como verificação global). | Reconciliação |

### 4.5 Saldos

- **BR-011-30** **Saldo de conta financeira em D** = `Σ partidas da conta com effectiveDate ≤ D`. Contas de passivo (cartão) apresentam saldo negativo quando há dívida.
- **BR-011-31** **Saldo atual** = saldo em `hoje(workspace)`. Lançamentos com `effectiveDate > hoje` não existem (BR-011-42), logo saldo atual = Σ de todas as partidas.
- **BR-011-32** **Saldo projetado em D (D ≥ hoje)** = saldo atual + Σ efeitos com sinal das movimentações `PLANNED` cuja `dueDate ≤ D` (inclui vencidas não liquidadas).
- **BR-011-33** **Saldo consolidado** = Σ saldos das contas financeiras do workspace (ativo − dívida, pois passivos já são negativos).
- **BR-011-34** A tabela `account_balance` é atualizada exclusivamente pelo componente que grava lançamentos, na mesma transação de banco, via `UPDATE ... SET balance = balance + :delta, version = version + 1`.
- **BR-011-35** Reconciliação: compara `account_balance` com `Σ posting` por conta e INV-12 por workspace. Executada (a) em todo teste de integração financeiro, (b) diariamente por job, (c) sob demanda por Owner/Admin. Divergência gera log de erro, métrica `finora.ledger.reconciliation.divergences` e **não** é auto-corrigida.

### 4.6 Datas e fusos

- **BR-011-40** Instantes técnicos (`createdAt`, `updatedAt`, auditoria) são `timestamptz` em UTC; expostos como `DateTime` ISO-8601 com offset `Z`.
- **BR-011-41** Datas de negócio (`competenceDate`, `dueDate`, `settlementDate`, `reversalDate`, `openingDate`) são `date` sem hora nem fuso; expostas como escalar `LocalDate` (`yyyy-MM-dd`).
- **BR-011-42** `hoje(workspace)` = data local do instante atual no fuso IANA do workspace (padrão `America/Sao_Paulo`). Obtido via `TimeProvider` injetável. **Nenhuma data de liquidação, estorno ou abertura pode ser posterior a hoje(workspace)** (`DATE_IN_FUTURE`).
- **BR-011-43** Intervalo aceito para qualquer data de negócio: `2000-01-01` a `2100-12-31` (`DATE_OUT_OF_RANGE`). `dueDate` futura é permitida dentro do intervalo.
- **BR-011-44** Períodos de relatório são intervalos **fechados** `[from, to]` de datas locais. "Mês" = mês civil no calendário gregoriano.
- **BR-011-45** Lançamentos retroativos são permitidos no R1 (sem fechamento de período); o `createdAt` preserva quando foram registrados.

### 4.7 Idempotência

- **BR-011-50** Mutations com efeito financeiro exigem `idempotencyKey: UUID!`: `createAccount`, `updateAccount` (quando altera saldo inicial), `createTransaction`, `createTransfer`, `settleTransaction`, `cancelTransaction`, `reverseTransaction`, `adjustTransaction`, `reclassifyTransaction`, `confirmImport`.
- **BR-011-51** Escopo da chave: `(workspaceId, idempotencyKey)`. Registro: `operation`, `requestHash` (SHA-256 do nome da operação + input canônico sem a chave), `responseSnapshot`, `createdBy`, `createdAt`.
- **BR-011-52** O registro é inserido **na mesma transação de banco** que o efeito. Requisição repetida com mesma chave e mesmo hash → retorna o resultado original sem novo efeito. Mesma chave com hash diferente → `IDEMPOTENCY_KEY_REUSED`.
- **BR-011-53** Requisições simultâneas com a mesma chave: a segunda aguarda o índice único; após o commit da primeira, retorna o resultado gravado. Se a primeira falhar (rollback), a segunda executa normalmente.
- **BR-011-54** Resultados de erro de validação **não** são gravados (o cliente pode corrigir e reenviar com a mesma chave). Retenção dos registros: 24 h; após isso a chave pode ser reutilizada.

### 4.8 Concorrência

- **BR-011-60** Agregados mutáveis (`FinancialAccount`, `Category`, `Transaction`, `RecurringSeries`, `Workspace`, `Membership`) possuem `version` (inteiro). Mutations que alteram agregado existente exigem `expectedVersion`; divergência → `CONCURRENCY_CONFLICT` (nenhum efeito).
- **BR-011-61** Ao gravar um lançamento, as linhas de `account_balance` e os registros das contas financeiras/categorias envolvidas são travados (`SELECT ... FOR UPDATE`) **em ordem crescente de id**, e as pré-condições (arquivamento, moeda) são verificadas após a trava.
- **BR-011-62** Nível de isolamento: `READ COMMITTED` com travas explícitas. Mudança para `SERIALIZABLE` exige ADR com evidência de teste.
- **BR-011-63** Deadlock ou falha de serialização detectada pelo Postgres → até 3 novas tentativas automáticas com backoff, somente para operações cuja idempotência já está garantida.

### 4.9 Auditoria e exclusão

- **BR-011-70** Toda mutation bem-sucedida gera `audit_event(workspaceId, actorUserId, operation, entityType, entityId, changes, correlationId, occurredAt)`, append-only, na mesma transação. `changes` contém antes/depois apenas de campos não monetários sensíveis; valores monetários e descrições **não** são duplicados em logs de aplicação (podem constar na auditoria do banco).
- **BR-011-71** Não há DELETE físico de: contas, categorias, movimentações, séries, lançamentos, partidas, auditoria. Estados terminais: `ARCHIVED`, `CANCELLED`, `REVERSED`.
- **BR-011-72** Dados efêmeros com expurgo físico permitido: chaves de idempotência expiradas, lotes de importação expirados/não confirmados, jobs concluídos há > 30 dias, convites expirados.

## 5. Modelo de dados afetado

`ledger_account`, `journal_entry`, `posting`, `account_balance`, `idempotency_key`, `audit_event`, colunas `version` em agregados. Detalhe físico na SPEC-006.

## 6. Contratos (tipos compartilhados)

```graphql
scalar Decimal      # string, BR-011-08
scalar LocalDate    # yyyy-MM-dd
scalar DateTime     # ISO-8601 UTC
scalar UUID
scalar CurrencyCode # ISO 4217, 3 letras maiúsculas

type Money { amount: Decimal! currency: CurrencyCode! }

enum JournalEntryType { OPENING OPENING_ADJUSTMENT SETTLEMENT REVERSAL ADJUSTMENT_REVERSAL ADJUSTMENT RECLASSIFICATION }

interface Error { message: String! code: String! }
type ConcurrencyConflictError implements Error { message: String! code: String! currentVersion: Int! }
type IdempotencyKeyReusedError implements Error { message: String! code: String! }
type ValidationError implements Error { message: String! code: String! field: String }
```

## 7. Critérios de aceite

- **AC-011-01** Dado um input monetário `"10.005"` em BRL, quando qualquer mutation é executada, então retorna `ValidationError` `INVALID_MONEY_SCALE` e nenhum dado é gravado.
- **AC-011-02** Dado o input `10.5` como número JSON, então a requisição é rejeitada por tipo inválido do escalar `Decimal`.
- **AC-011-03** Dado o rateio de `100.00` em 3 partes iguais, então as partes são `33.34, 33.33, 33.33`.
- **AC-011-04** (property) Para qualquer total `t` e pesos positivos, `Σ alocar(t, pesos) = t` e cada parte difere da proporção exata em menos de 1 unidade mínima.
- **AC-011-05** (property) Para qualquer sequência válida de operações (criar, liquidar, transferir, estornar, ajustar, reclassificar), após cada operação: INV-01, INV-05, INV-06, INV-07 e INV-12 valem.
- **AC-011-06** Dada uma tentativa direta de `UPDATE`/`DELETE` em `posting` pelo papel da aplicação, então o banco rejeita.
- **AC-011-07** Dado um lançamento desbalanceado inserido diretamente via SQL, quando a transação faz commit, então o banco rejeita (trigger diferida).
- **AC-011-08** Dada a mesma mutation enviada 2 vezes com a mesma chave e mesmo input, então existe 1 efeito e as duas respostas são equivalentes.
- **AC-011-09** Dadas 2 requisições **simultâneas** com a mesma chave, então existe 1 efeito.
- **AC-011-10** Dada a mesma chave com input diferente, então `IDEMPOTENCY_KEY_REUSED` e nenhum novo efeito.
- **AC-011-11** Dadas N despesas simultâneas (N ≥ 50) na mesma conta, então o saldo final = saldo inicial − Σ valores e a reconciliação não aponta divergência.
- **AC-011-12** Dadas transferências simultâneas A→B e B→A repetidas, então não ocorre deadlock não tratado e os saldos reconciliam.
- **AC-011-13** Dado `expectedVersion` desatualizado, então `CONCURRENCY_CONFLICT` com `currentVersion` e nenhum efeito.
- **AC-011-14** Dado workspace no fuso `America/Sao_Paulo` e instante `2026-03-01T02:30Z` (= 28/02 23:30 local), então `hoje = 2026-02-28` e liquidação em `2026-03-01` é rejeitada com `DATE_IN_FUTURE`.
- **AC-011-15** Dado o servidor configurado em outro fuso (ex.: UTC ou Asia/Tokyo), os resultados de AC-011-14 não mudam.
- **AC-011-16** Dada uma divergência induzida em `account_balance` (teste), a reconciliação a reporta com a conta e a diferença.
- **AC-011-17** Toda mutation bem-sucedida gera exatamente 1 `audit_event` com `correlationId` igual ao trace da requisição.
- **AC-011-18** Teste de arquitetura falha se qualquer projeto de domínio/aplicação usar `float`/`double` em tipos ou propriedades com nome monetário, ou se `Money` for construído a partir de `double`.

## 8. Cenários de erro

| Código | Situação | Efeito |
|---|---|---|
| `INVALID_MONEY_SCALE` | casas decimais excedentes | nenhum |
| `AMOUNT_OUT_OF_RANGE` | fora de [0.01, 999999999999.99] | nenhum |
| `CURRENCY_MISMATCH` | moeda ≠ moeda do workspace | nenhum |
| `DATE_IN_FUTURE` | data efetiva > hoje(workspace) | nenhum |
| `DATE_OUT_OF_RANGE` | fora de 2000-01-01..2100-12-31 | nenhum |
| `CONCURRENCY_CONFLICT` | versão divergente | nenhum |
| `IDEMPOTENCY_KEY_REUSED` | mesma chave, input diferente | nenhum |
| `LEDGER_INVARIANT_VIOLATION` | falha interna de balanceamento (bug) | rollback, erro 500 logado como crítico |

## 9. Autorização

Regras herdadas de SPEC-016. A reconciliação sob demanda é restrita a Owner/Admin.

## 10. Estratégia de testes

| AC | Nível | Ferramenta |
|---|---|---|
| 01–04, 14–15, 18 | Unitário / property / arquitetura | xUnit, FsCheck, NetArchTest/analisador |
| 05 | Property-based com modelo de referência em memória + verificação contra Postgres | FsCheck + Testcontainers |
| 06, 07, 16 | Integração SQL | Testcontainers PostgreSQL |
| 08–13 | Integração concorrente (tarefas paralelas, conexões reais) | Testcontainers |
| 17 | Integração API | Hot Chocolate test server |

## 11. Dependências e riscos

- Depende do suporte de `DateOnly`/`numeric` no Npgsql/EF Core 10 (suportados).
- Risco: triggers diferidas aumentam custo de commit — medir na Fase H.
- Risco: lançamentos retroativos mudam relatórios passados; mitigado por auditoria e fechamento de período no R2.
