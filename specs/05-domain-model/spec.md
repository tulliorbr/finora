# SPEC-005 — Modelo de Domínio

| Campo | Valor |
|---|---|
| ID | SPEC-005 |
| Status | Aprovada (execução autônoma autorizada em 2026-12-15) |
| Depende de | SPEC-007..011 |

## 1. Camadas e dependências

```
Finora.Domain        ← sem dependências externas (somente BCL)
Finora.Application   → Domain; Microsoft.EntityFrameworkCore (abstrações de consulta) — ver ADR-0002
Finora.Infrastructure→ Application, Domain; Npgsql, EF Core provider, Identity stores
Finora.Api           → Application, Infrastructure; Hot Chocolate, ASP.NET Core
```

Regras verificadas por `Finora.ArchitectureTests`: Domain não referencia nenhum outro projeto nem pacote de infraestrutura; Application não referencia Infrastructure/Api/HotChocolate/Npgsql; nenhum tipo `float`/`double` em propriedades de Domain/Application.

## 2. Value objects

| VO | Regras |
|---|---|
| `Currency` | código ISO 4217 + `MinorUnits`; catálogo fechado (BRL, USD, EUR, JPY, BHD). |
| `Money` | `(decimal Amount, Currency)`; `Validate()` aplica escala (BR-011-04); operações `+ − neg` exigem mesma moeda (`CURRENCY_MISMATCH`). |
| `MoneyAllocator` | alocação por maior resto (BR-011-11). |
| `RecurrenceRule` | frequência, intervalo, início, fim; `OccurrenceDate(n)`; `Occurrences(until)`. |
| `BusinessDate` helpers | intervalo válido 2000-01-01..2100-12-31. |

## 3. Agregados e invariantes

| Agregado | Raiz | Invariantes locais |
|---|---|---|
| Workspace | `Workspace` | moeda imutável após 1º lançamento; fuso IANA válido |
| Membership | `Membership` | papel válido; último Owner (verificado no caso de uso) |
| FinancialAccount | `FinancialAccount` | nome 1–80; tipo/natureza (BR-007-06); arquivamento (BR-007-08, pré-condições fornecidas pelo caso de uso) |
| Category | `Category` | 2 níveis, kind do pai, nome 1–60 |
| Transaction | `Transaction` | máquina de estados (SPEC-009 §5); INV-06/07/10/11; efeito líquido (INV-010-A) |
| RecurringSeries | `RecurringSeries` | regra válida; template coerente |
| JournalEntry | `JournalEntry` | INV-01/02; imutável após criação |
| ImportBatch | `ImportBatch` | máquina de estados SPEC-014 §3 |

### 3.1 Transaction — efeito líquido

A `Transaction` mantém `LedgerAccountId` da conta (`DebitSide/CreditSide` derivados do tipo) e calcula o efeito líquido sem ler lançamentos:

| Tipo | +R (débito) | −R (crédito) |
|---|---|---|
| EXPENSE | categoria | conta |
| INCOME | conta | categoria |
| TRANSFER | destino | origem |

`R = amount − reversedAmount`. Cada operação que gera efeito retorna um `JournalEntryDraft` que o `LedgerPoster` (Application) persiste. Testes de propriedade verificam que o efeito calculado coincide com a soma real das partidas (INV-010-A).

## 4. Serviços de domínio/aplicação

| Serviço | Responsabilidade |
|---|---|
| `LedgerPoster` | único ponto que grava lançamentos: valida INV-01, trava saldos em ordem, aplica deltas, grava partidas |
| `IdempotencyGuard` | executa comando dentro da transação com registro de chave (BR-011-50..54) |
| `WorkspaceClock` | `Today` no fuso do workspace a partir de `TimeProvider` |
| `RecurrenceMaterializer` | gera ocorrências idempotentes no horizonte (BR-009-21/22) |
| `Reconciler` | verifica INV-05 e INV-12 |
| `ImportPipeline` | parse → validação → classificação → confirmação |

## 5. Erros de domínio

`DomainException(code, message, field?)` com códigos estáveis das specs. A Api mapeia para erros GraphQL tipados (`ValidationError`, `NotFoundError`, `ForbiddenError`, `ConflictError`, `BusinessRuleError`) — SPEC-012 §5.

## 6. Eventos

Sem barramento de eventos no R1. Auditoria é registrada pelo caso de uso na mesma transação. Eventos de domínio ficam como evolução (outbox) se houver integrações assíncronas.
