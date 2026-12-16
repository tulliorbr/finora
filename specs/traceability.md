# Matriz de Rastreabilidade

Gerada no M13 a partir das specs (critérios definidos), dos testes (`[Trait("AC", …)]`, nomes `AC_xxx_yy` e títulos do Playwright) e das tarefas do `plan.md`.
Status: **Concluído** (teste automatizado verde) · **Parcial** (teste cobre parte do critério) · **Manual** (verificado por medição/inspeção, sem teste automatizado) · **Sem teste**.

Resumo: 133 critérios — Concluído: 123, Sem teste: 4, Parcial: 3, Manual: 3.

## 1. Requisitos

| Requisito | Spec | Critérios | Tarefa(s) | Implementação | Status |
|---|---|---|---|---|---|
| FR-IAM-01 | 016 | AC-016-01, 13 | T-030 | `AuthEndpoints`, `PasswordPolicy`, `WorkspaceService` | Concluído |
| FR-IAM-02 | 016 | AC-016-02, 09, 12 | T-030, T-034 | `AuthEndpoints`, `RateLimits` | Concluído |
| FR-IAM-03..04 | 016 | AC-016-04 | T-031, T-032 | `RequestContextMiddleware`, `Authz` | Concluído |
| FR-IAM-05 | 016 | AC-016-05, 06, 07 | T-033 | `WorkspaceService` (convites/membros) | Concluído |
| FR-IAM-06 | 016 | AC-016-08 | T-031 | `RequestContext` (cabeçalho `Finora-Workspace-Id`) | Concluído |
| FR-ACC-01..05 | 007 | AC-007-01..12 | T-040, T-041 | `AccountService`, `AccountQueries`, `BalanceReader` | Concluído com lacunas |
| FR-CAT-01..04 | 008 | AC-008-01..08 | T-042 | `CategoryService` | Concluído com lacunas |
| FR-TRX-01..06, 08 | 009 | AC-009-01..09, 15..17 | T-050, T-053, T-054 | `TransactionService`, `TransactionQueries` | Concluído |
| FR-TRX-07 | 009 | AC-009-10..14 | T-060..062 | `RecurrenceService`, `Recurrence` (domínio) | Concluído |
| FR-TRF-01..02 | 010 | AC-010-01..03 | T-051 | `Transaction.CreateTransfer`, `LedgerPoster` | Concluído |
| FR-REV-01..03 | 010 | AC-010-04..15 | T-052 | `Transaction` (estorno/ajuste/reclassificação) | Concluído |
| FR-RPT-01..09 | 015 | AC-015-01..09, 12 | T-070, T-071 | `ReportService` | Concluído com lacunas |
| FR-EXP-01 | 015, 013 | AC-015-10, 11; AC-013-05 | T-072 | `CsvExporter`, `ExportEndpoints` | Concluído com lacunas |
| FR-IMP-01..05 | 014 | AC-014-01..11 | T-080..083 | `ImportService`, `JobProcessor` | Concluído |
| FR-INT-01 | 013 | AC-013-04 | T-084 | `IntegrationEndpoints` (webhook sandbox) | Concluído |
| NFR-FIN-01..14 | 011 | AC-011-01..18 | T-010..025 | domínio + `LedgerPoster`, triggers, `CommandRunner`, `Reconciler` | Concluído com lacunas |
| NFR-SEC-01..12 | 016 | AC-016-03, 04, 09..12 | T-034, T-122 | ver `docs/security-review.md` | Concluído |
| NFR-PERF-01..10 | 003 | AC-003-01, 02 | T-121, T-123 | ver `docs/performance.md` | Concluído com lacunas |
| NFR-UX/OPS/MNT | 003 | AC-003-03, 04 | T-090..106, T-110 | frontend; compose | Concluído com lacunas |
| NFR-OBS-01..08 | 017 | AC-017-01..03 | T-120 | ver `docs/observability.md` | Concluído com lacunas |
| Jornadas E2E | 001 | AC-001-01..08 | T-110 | `frontend/e2e/journeys.spec.ts` | Concluído |

Detalhe das lacunas por critério na seção 2. Requisito "Concluído com lacunas" = implementado, com algum critério da spec Parcial/Manual/Sem teste.

## 2. Critérios de aceite → testes

### SPEC-001

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-001-01 | J1 completa e dashboard mostra saldo inicial. | `journeys.spec.ts::AC-001-01 primeiro uso: cadastro, conta e dashboard com sald` | Concluído |
| AC-001-02 | J2 + "Desfazer" gera estorno visível no detalhe. | `journeys.spec.ts::AC-001-02 despesa paga hoje e ` | Concluído |
| AC-001-03 | J3 liquidação com valor diferente. | `journeys.spec.ts::AC-001-03 conta a pagar liquidada com valor diferente` | Concluído |
| AC-001-04 | J5 transferência; saldos das duas contas corretos. | `journeys.spec.ts::AC-001-04 transferência entre contas` | Concluído |
| AC-001-05 | J6 estorno parcial e ajuste. | `journeys.spec.ts::AC-001-05 estorno parcial e ajuste` | Concluído |
| AC-001-06 | J7 relatório e download do CSV. | `journeys.spec.ts::AC-001-06 relatório e download do CSV (Excel BR)` | Concluído |
| AC-001-07 | J8 importação com fixture simulada. | `journeys.spec.ts::AC-001-07 importação com fixture simulada` | Concluído |
| AC-001-08 | Duplo clique em "Salvar" cria uma única movimentação. | `TransactionForm.test.tsx::sends the decimal as a string and a single mutation on doubl`<br>`journeys.spec.ts::AC-001-08 duplo clique em ` | Concluído |

### SPEC-003

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-003-01 | Teste de carga (k6) no cenário de referência atinge NFR-PERF-01..05 e 08. | _k6 no cenário de referência (docs/performance.md): passa, exceto dashboardSummary sob carga mista (2 de 3 execuções)_ | Parcial |
| AC-003-02 | Teste de contagem de SQL comprova NFR-PERF-09 para `transactions`, `accounts` e `statement… | `GraphQLApiTests.cs::Accounts_and_statement_use_a_constant_number_of_queries`<br>`GraphQLApiTests.cs::Listing_transactions_with_relations_uses_constant_number_of_queries` | Concluído |
| AC-003-03 | axe sem violações sérias/críticas nas telas do E2E. | _expectAccessible (axe) nas jornadas e em Configurações — journeys.spec.ts, a11y.spec.ts_ | Concluído |
| AC-003-04 | `docker compose up` em máquina limpa sobe o ambiente e o E2E passa. | _compose + E2E 11/11 localmente; não executado em máquina limpa/CI_ | Manual |

### SPEC-007

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-007-01 | Criar conta com saldo inicial 1.000,00 → saldo atual 1.000,00, lançamento `OPENING` balanc… | `AccountAndCategoryTests.cs::AC_007_01_Initial_balance_creates_balanced_opening_entry`<br>`LedgerIntegrationTests.cs::AC_007_01_Opening_balance_is_posted_against_equity_and_is_not_income` | Concluído |
| AC-007-02 | Criar conta com saldo inicial 0 → sem lançamento. | `AccountAndCategoryTests.cs::AC_007_02_Zero_initial_balance_has_no_entry` | Concluído |
| AC-007-03 | Alterar saldo inicial de 1.000 para 1.200 → `OPENING_ADJUSTMENT` +200; saldo +200; dois la… | `AccountAndCategoryTests.cs::AC_007_03_Changing_initial_balance_posts_the_difference` | Concluído |
| AC-007-04 | Nome duplicado (ignorando caixa/acentos) entre ativas → `ACCOUNT_NAME_TAKEN`; permitido re… | `LedgerIntegrationTests.cs::Account_name_must_be_unique_among_active_accounts` | Concluído |
| AC-007-05 | Arquivar com saldo 0,01 → `ACCOUNT_BALANCE_NOT_ZERO`; com prevista pendente → `ACCOUNT_HAS… | `AccountAndCategoryTests.cs::AC_007_05_Archive_preconditions` | Concluído |
| AC-007-06 | Despesa em conta arquivada → `ACCOUNT_ARCHIVED`; arquivar concorrentemente com uma despesa… | `LedgerIntegrationTests.cs::AC_007_06_Archive_racing_with_expense_never_leaves_archived_account_with_balance` | Concluído |
| AC-007-07 | Extrato: `openingBalance + inflows − outflows = closingBalance` e o `runningBalance` da úl… | `QueriesAndReportsTests.cs::Statement_has_running_balance_and_counterparts`<br>_dataset fixo; a spec pede property-based_ | Parcial |
| AC-007-08 | Extrato paginado: o `runningBalance` da primeira linha da página 2 = `runningBalance` da ú… | `AcceptanceGapTests.cs::Statement_pages_chain_running_balance_and_transfer_shows_in_both_accounts` | Concluído |
| AC-007-09 | Transferência aparece no extrato das duas contas com contrapartida = a outra conta. | `AcceptanceGapTests.cs::Statement_pages_chain_running_balance_and_transfer_shows_in_both_accounts` | Concluído |
| AC-007-10 | Cartão com despesa de 150 → saldo −150; consolidado diminui 150; pagamento (transferência)… | `QueriesAndReportsTests.cs::Statement_has_running_balance_and_counterparts` | Concluído |
| AC-007-11 | Mudança CHECKING → CREDIT_CARD com movimentações → `ACCOUNT_TYPE_CHANGE_NOT_ALLOWED`. | `AccountAndCategoryTests.cs::AC_007_11_Nature_change_with_entries_is_rejected` | Concluído |
| AC-007-12 | `balanceAt(D)` para D antes da abertura = 0. | — | Sem teste |

### SPEC-008

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-008-01 | Workspace novo possui as categorias padrão, ativas e editáveis. | `SecurityApiTests.cs::Registration_creates_personal_workspace_owner_membership_and_default_categories` | Concluído |
| AC-008-02 | Criar subcategoria de subcategoria → `CATEGORY_MAX_DEPTH`. | `AccountAndCategoryTests.cs::AC_008_02_03_Category_hierarchy_rules` | Concluído |
| AC-008-03 | Subcategoria de despesa sob raiz de receita → `CATEGORY_KIND_MISMATCH`. | `AccountAndCategoryTests.cs::AC_008_02_03_Category_hierarchy_rules` | Concluído |
| AC-008-04 | Arquivar categoria usada por prevista → `CATEGORY_IN_USE`; após cancelar/liquidar a previs… | `AcceptanceGapTests.cs::Category_used_by_planned_cannot_be_archived_until_it_is_cancelled` | Concluído |
| AC-008-05 | Arquivar raiz arquiva os filhos; reativar filho com pai arquivado → `PARENT_ARCHIVED`. | `AccountAndCategoryTests.cs::AC_008_05_Unarchive_child_requires_active_parent` | Concluído |
| AC-008-06 | Mover "Restaurantes" de Alimentação para Lazer: nenhum lançamento novo; relatório por cate… | `AcceptanceGapTests.cs::Moving_subcategory_changes_root_report_in_all_periods_without_new_entries` | Concluído |
| AC-008-07 | Usar categoria arquivada em nova despesa → `CATEGORY_ARCHIVED`. | `TransactionTests.cs::Archived_account_or_category_is_rejected` | Concluído |
| AC-008-08 | Mudar `kind` de categoria com movimentações → `CATEGORY_KIND_CHANGE_NOT_ALLOWED`. | _funcionalidade ausente: UpdateCategoryInput não permite mudar kind (código de erro existe, nunca lançado)_ | Sem teste |

### SPEC-009

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-009-01 | Dada conta com saldo 1.000,00, quando crio despesa efetivada de 200,00 hoje, então saldo a… | `GraphQLApiTests.cs::End_to_end_create_account_and_expense_returns_decimal_strings`<br>`LedgerIntegrationTests.cs::AC_009_01_Settled_expense_updates_balance_through_a_balanced_entry`<br>`TransactionTests.cs::AC_009_01_Settled_expense_debits_category_and_credits_account` | Concluído |
| AC-009-02 | Quando crio despesa prevista de 200,00 com vencimento futuro, então saldo atual não muda, … | `TransactionTests.cs::AC_009_02_Planned_has_no_effect_and_requires_due_date` | Concluído |
| AC-009-03 | Dada prevista de 200,00 vencendo em 10/12, quando liquido em 12/12 por 210,00, então `amou… | `TransactionTests.cs::AC_009_03_Settle_with_different_amount_keeps_planned_amount_and_dates` | Concluído |
| AC-009-04 | Quando tento liquidar com `settlementDate` futura, então `DATE_IN_FUTURE`. | `TransactionTests.cs::AC_009_04_Settlement_in_the_future_is_rejected` | Concluído |
| AC-009-05 | Quando tento liquidar uma movimentação já SETTLED, então `INVALID_STATE_TRANSITION` (sem s… | `TransactionTests.cs::AC_009_05_Settling_twice_is_invalid` | Concluído |
| AC-009-06 | Quando cancelo uma prevista, então status = CANCELLED, nenhum lançamento, auditoria regist… | `TransactionTests.cs::AC_009_06_Cancel_planned_then_settle_is_invalid` | Concluído |
| AC-009-07 | Quando tento alterar `amount` de uma efetivada via `updateTransaction`, então `FIELD_REQUI… | `TransactionTests.cs::AC_009_07_Changing_amount_of_settled_requires_adjustment` | Concluído |
| AC-009-08 | Quando uso categoria de receita numa despesa, então `CATEGORY_KIND_MISMATCH`. | `TransactionTests.cs::AC_009_08_Income_category_on_expense_is_rejected` | Concluído |
| AC-009-09 | Dada prevista com `dueDate` = ontem (fuso do workspace), então `isOverdue = true`; com `du… | `TransactionTests.cs::AC_009_09_Overdue_is_derived_from_due_date_before_today` | Concluído |
| AC-009-10 | Dada série mensal iniciando em 31/01/2027, então as datas são 31/01, 28/02, 31/03, 30/04, … | `RecurrenceTests.cs::AC_009_10_Monthly_anchor_31_clamps_to_month_end` | Concluído |
| AC-009-11 | (property) Para qualquer regra válida, as datas geradas são estritamente crescentes, ≥ `st… | `RecurrenceTests.cs::AC_009_11_Generated_dates_are_increasing_bounded_and_counted` | Concluído |
| AC-009-12 | Executar o job de materialização 2 vezes não cria ocorrências duplicadas. | `AcceptanceGapTests.cs::Running_materialization_twice_creates_no_duplicates` | Concluído |
| AC-009-13 | Edição `THIS_AND_FUTURE` na 4ª ocorrência de série mensal: ocorrências 1–3 inalteradas; sé… | `AcceptanceGapTests.cs::This_and_future_edit_splits_the_series_and_preserves_past_settled_and_exceptions` | Concluído |
| AC-009-14 | Edição `ALL` não altera ocorrências liquidadas nem canceladas. | `AcceptanceGapTests.cs::All_edit_does_not_touch_settled_or_cancelled_occurrences` | Concluído |
| AC-009-15 | Filtro `categoryIds=[pai]` retorna movimentações do pai e das subcategorias. | `AcceptanceGapTests.cs::Filter_by_parent_category_includes_subcategories` | Concluído |
| AC-009-16 | Paginação: percorrer todas as páginas com `first=25` retorna cada movimentação exatamente … | `QueriesAndReportsTests.cs::Keyset_pagination_is_stable_under_concurrent_inserts_and_does_not_repeat` | Concluído |
| AC-009-17 | `first=101` → erro de validação `PAGE_SIZE_EXCEEDED`. | `GraphQLApiTests.cs::Page_size_above_one_hundred_is_rejected`<br>`QueriesAndReportsTests.cs::Page_size_above_limit_is_rejected` | Concluído |

### SPEC-010

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-010-01 | Dadas contas A (1.000) e B (0), quando transfiro 300 de A para B, então A = 700, B = 300, … | `TransactionTests.cs::AC_010_01_Transfer_credits_source_and_debits_destination` | Concluído |
| AC-010-02 | Dada falha injetada após inserir a primeira partida (teste com interceptor), então nenhum … | `LedgerIntegrationTests.cs::AC_010_02_Failure_after_posting_rolls_back_everything` | Concluído |
| AC-010-03 | Transferência para a mesma conta → `SAME_ACCOUNT_TRANSFER`; para conta arquivada → `ACCOUN… | `TransactionTests.cs::AC_010_03_Transfer_to_same_account_is_rejected` | Concluído |
| AC-010-04 | Dada despesa de 200 liquidada em 05/12, quando estorno 50 em 10/12, então saldo da conta +… | `TransactionTests.cs::AC_010_04_05_Partial_then_total_reversal` | Concluído |
| AC-010-05 | Em seguida, estorno sem `amount` → estorna 150; status `REVERSED`; efeito líquido zero; no… | `TransactionTests.cs::AC_010_04_05_Partial_then_total_reversal` | Concluído |
| AC-010-06 | Estorno de 250 em despesa de 200 → `REVERSAL_EXCEEDS_REMAINING`. | `TransactionTests.cs::AC_010_06_Reversal_cannot_exceed_remaining` | Concluído |
| AC-010-07 | Estorno parcial de transferência → `PARTIAL_REVERSAL_NOT_ALLOWED`; total → saldos das duas… | `TransactionTests.cs::AC_010_07_Transfer_only_total_reversal` | Concluído |
| AC-010-08 | `reversalDate` anterior à liquidação ou futura → `INVALID_REVERSAL_DATE` / `DATE_IN_FUTURE… | `TransactionTests.cs::AC_010_08_Reversal_date_rules` | Concluído |
| AC-010-09 | Ajuste conforme BR-010-24: saldo final da conta reflete −220; saldo em 04/12 já inclui −22… | `TransactionTests.cs::AC_010_09_Adjustment_reverses_at_original_dates_and_reposts_at_new_ones` | Concluído |
| AC-010-10 | Ajuste de conta (A → B): saldo de A volta, B recebe o efeito; categoria inalterada. | `TransactionTests.cs::AC_010_10_Adjust_account_moves_effect` | Concluído |
| AC-010-11 | Ajuste em `PARTIALLY_REVERSED` → `ADJUSTMENT_NOT_ALLOWED`. | `TransactionTests.cs::AC_010_11_Adjust_after_partial_reversal_is_not_allowed` | Concluído |
| AC-010-12 | Reclassificação de Mercado → Restaurantes em despesa com estorno parcial de 50 (R = 150): … | `TransactionTests.cs::AC_010_12_Reclassification_moves_remaining_effect` | Concluído |
| AC-010-13 | (property) Para qualquer sequência válida de estornos parciais, ajustes e reclassificações… | `LedgerPropertyTests.cs::AC_010_13_Postings_always_equal_state_net_effect` | Concluído |
| AC-010-14 | (property) Estornar totalmente qualquer movimentação restaura os saldos de todas as contas… | `LedgerPropertyTests.cs::AC_010_14_Total_reversal_restores_all_balances_to_zero` | Concluído |
| AC-010-15 | 20 estornos parciais **concorrentes** de 10 sobre despesa de 100 com mesmo `expectedVersio… | `LedgerIntegrationTests.cs::AC_010_15_Concurrent_partial_reversals_never_exceed_the_amount` | Concluído |

### SPEC-011

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-011-01 | Dado um input monetário `"10.005"` em BRL, quando qualquer mutation é executada, então ret… | `MoneyTests.cs::AC_011_01_Rejects_more_decimals_than_currency_minor_units` | Concluído |
| AC-011-02 | Dado o input `10.5` como número JSON, então a requisição é rejeitada por tipo inválido do … | `MoneyTests.cs::AC_011_02_Rejects_non_canonical_transport_strings` | Concluído |
| AC-011-03 | Dado o rateio de `100.00` em 3 partes iguais, então as partes são `33.34, 33.33, 33.33`. | `MoneyTests.cs::AC_011_03_Splitting_100_in_three_gives_34_33_33` | Concluído |
| AC-011-04 | (property) Para qualquer total `t` e pesos positivos, `Σ alocar(t, pesos) = t` e cada part… | `MoneyTests.cs::AC_011_04_Allocation_sums_exactly_and_deviates_less_than_one_minor_unit` | Concluído |
| AC-011-05 | (property) Para qualquer sequência válida de operações (criar, liquidar, transferir, estor… | _property cobre criar/liquidar/transferir/estornar; não ajuste/reclassificação na mesma sequência_ | Parcial |
| AC-011-06 | Dada uma tentativa direta de `UPDATE`/`DELETE` em `posting` pelo papel da aplicação, então… | `LedgerIntegrationTests.cs::AC_011_06_Postings_cannot_be_updated_or_deleted` | Concluído |
| AC-011-07 | Dado um lançamento desbalanceado inserido diretamente via SQL, quando a transação faz comm… | `LedgerIntegrationTests.cs::AC_011_07_Unbalanced_entry_is_rejected_at_commit` | Concluído |
| AC-011-08 | Dada a mesma mutation enviada 2 vezes com a mesma chave e mesmo input, então existe 1 efei… | `GraphQLApiTests.cs::Idempotent_replay_over_http_has_single_effect`<br>`LedgerIntegrationTests.cs::AC_011_08_Repeated_request_with_same_key_has_one_effect` | Concluído |
| AC-011-09 | Dadas 2 requisições **simultâneas** com a mesma chave, então existe 1 efeito. | `LedgerIntegrationTests.cs::AC_011_09_Concurrent_requests_with_same_key_have_one_effect` | Concluído |
| AC-011-10 | Dada a mesma chave com input diferente, então `IDEMPOTENCY_KEY_REUSED` e nenhum novo efeit… | `LedgerIntegrationTests.cs::AC_011_10_Same_key_with_different_input_is_rejected` | Concluído |
| AC-011-11 | Dadas N despesas simultâneas (N ≥ 50) na mesma conta, então o saldo final = saldo inicial … | `LedgerIntegrationTests.cs::AC_011_11_Fifty_concurrent_expenses_keep_balance_exact` | Concluído |
| AC-011-12 | Dadas transferências simultâneas A→B e B→A repetidas, então não ocorre deadlock não tratad… | `LedgerIntegrationTests.cs::AC_011_12_Crossed_concurrent_transfers_do_not_deadlock` | Concluído |
| AC-011-13 | Dado `expectedVersion` desatualizado, então `CONCURRENCY_CONFLICT` com `currentVersion` e … | `LedgerIntegrationTests.cs::AC_011_13_Stale_expected_version_is_rejected_without_effect`<br>`TransactionTests.cs::Stale_version_is_a_concurrency_conflict` | Concluído |
| AC-011-14 | Dado workspace no fuso `America/Sao_Paulo` e instante `2026-03-01T02:30Z` (= 28/02 23:30 l… | `AcceptanceGapTests.cs::Today_follows_the_workspace_time_zone_whatever_the_server_zone` | Concluído |
| AC-011-15 | Dado o servidor configurado em outro fuso (ex.: UTC ou Asia/Tokyo), os resultados de AC-01… | `AcceptanceGapTests.cs::Today_follows_the_workspace_time_zone_whatever_the_server_zone` | Concluído |
| AC-011-16 | Dada uma divergência induzida em `account_balance` (teste), a reconciliação a reporta com … | `LedgerIntegrationTests.cs::AC_011_16_Reconciliation_reports_induced_divergence` | Concluído |
| AC-011-17 | Toda mutation bem-sucedida gera exatamente 1 `audit_event` com `correlationId` igual ao tr… | `LedgerIntegrationTests.cs::AC_011_17_Each_mutation_writes_one_audit_event_with_correlation` | Concluído |
| AC-011-18 | Teste de arquitetura falha se qualquer projeto de domínio/aplicação usar `float`/`double` … | `LayeringTests.cs::No_floating_point_in_monetary_members_of_domain_or_application`<br>`LayeringTests.cs::No_floating_point_money_in_domain` | Concluído |

### SPEC-012

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-012-01 | Snapshot do schema igual ao arquivo versionado. | `GraphQLApiTests.cs::Schema_snapshot_matches_versioned_file` | Concluído |
| AC-012-02 | Query de profundidade 11 rejeitada com `MAX_DEPTH` (ou código equivalente do servidor) ant… | `GraphQLApiTests.cs::Query_deeper_than_ten_levels_is_rejected` | Concluído |
| AC-012-03 | `first: 101` → `PAGE_SIZE_EXCEEDED`. | `GraphQLApiTests.cs::Page_size_above_one_hundred_is_rejected` | Concluído |
| AC-012-04 | Listar 100 movimentações com conta, categoria e autor executa nº constante de comandos SQL… | `GraphQLApiTests.cs::Listing_transactions_with_relations_uses_constant_number_of_queries` | Concluído |
| AC-012-05 | `Decimal` enviado como número → erro de validação de variável. | `GraphQLApiTests.cs::Decimal_sent_as_number_is_rejected` | Concluído |
| AC-012-06 | Exceção inesperada retorna `INTERNAL_ERROR` sem stack trace. | _INTERNAL_ERROR implementado (FinoraErrorFilter), sem teste_ | Sem teste |

### SPEC-013

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-013-01 | Login com senha errada e com e-mail inexistente retornam a mesma resposta 401. | `GraphQLApiTests.cs::Login_failures_are_generic_and_lock_out_after_five_attempts` | Concluído |
| AC-013-02 | POST de auth sem antiforgery → 400. | `GraphQLApiTests.cs::Rest_mutation_without_antiforgery_token_is_rejected` | Concluído |
| AC-013-03 | Upload > 5 MB → 413 sem criar lote. | `IntegrationApiTests.cs::Upload_over_five_megabytes_returns_413` | Concluído |
| AC-013-04 | Webhook com assinatura inválida → 401; timestamp com 6 min → 401; evento repetido → 200 e … | `IntegrationApiTests.cs::Webhook_validates_signature_timestamp_and_is_idempotent` | Concluído |
| AC-013-05 | CSV exportado conforme SPEC-015 §5. | `GraphQLApiTests.cs::Csv_export_uses_excel_br_format_and_neutralizes_formulas` | Concluído |
| AC-013-06 | `/health/ready` retorna 503 com banco indisponível. | `SecurityApiTests.cs::Readiness_is_503_when_the_database_is_unavailable` | Concluído |

### SPEC-014

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-014-01 | CSV Latin-1 com `;` e vírgula decimal é detectado corretamente; acentos preservados. | `ImportTests.cs::AC_014_01_Latin1_semicolon_file_is_detected_and_accents_preserved`<br>`IntegrationApiTests.cs::Full_import_flow_over_http` | Concluído |
| AC-014-02 | Linha com data `31/02/2026` → `INVALID` com motivo; demais seguem. | `ImportTests.cs::AC_014_02_Invalid_rows_carry_reasons_and_valid_rows_are_parsed` | Concluído |
| AC-014-03 | Importar o mesmo arquivo duas vezes: na segunda, todas as linhas `DUPLICATE`; nada importa… | `ImportTests.cs::AC_014_03_04_11_Reimport_is_all_duplicates_and_balance_matches` | Concluído |
| AC-014-04 | Arquivo com duas linhas idênticas (dois cafés de 5,00) importado pela primeira vez: ambas … | `ImportTests.cs::AC_014_03_04_11_Reimport_is_all_duplicates_and_balance_matches` | Concluído |
| AC-014-05 | Movimentação manual de −120,00 em 10/12 e linha −120,00 em 11/12 → `POSSIBLE_DUPLICATE`. | `ImportTests.cs::AC_014_05_Manual_transaction_two_days_apart_is_possible_duplicate` | Concluído |
| AC-014-06 | `confirmImport` repetido com a mesma chave → uma única importação. | `ImportTests.cs::AC_014_06_Repeated_confirmation_with_same_key_imports_once` | Concluído |
| AC-014-07 | Falha injetada na linha 500 de 1.000 → status `FAILED`, nenhuma movimentação criada, saldo… | `ImportTests.cs::AC_014_07_Failure_midway_rolls_back_everything` | Concluído |
| AC-014-08 | Arquivo de 6 MB → `FILE_TOO_LARGE` (413) sem criar lote. | `ImportTests.cs::AC_014_08_File_over_five_megabytes_is_rejected_without_batch` | Concluído |
| AC-014-09 | 20.000 linhas processadas até `PREVIEW_READY` em < 30 s e confirmadas em < 60 s no ambient… | `ImportTests.cs::AC_014_09_Twenty_thousand_rows_preview_and_confirm_within_budget` | Concluído |
| AC-014-10 | Viewer não pode enviar nem confirmar; usuário de outro workspace recebe 404 ao consultar o… | `ImportTests.cs::AC_014_10_Viewer_cannot_upload_and_other_workspace_cannot_see_batch` | Concluído |
| AC-014-11 | Após confirmação, saldo da conta = saldo anterior + Σ valores importados; reconciliação se… | `ImportTests.cs::AC_014_03_04_11_Reimport_is_all_duplicates_and_balance_matches` | Concluído |

### SPEC-015

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-015-01 | Para o dataset de referência, todos os indicadores RPT-01..12 batem com a planilha de resu… | `QueriesAndReportsTests.cs::Result_counts_income_and_expense_but_not_transfers_or_opening` | Concluído |
| AC-015-02 | Transferência entre contas do filtro não altera receitas, despesas, nem entradas/saídas do… | `QueriesAndReportsTests.cs::Account_filter_excludes_internal_transfers_from_cash_flow_but_keeps_external`<br>`QueriesAndReportsTests.cs::Result_counts_income_and_expense_but_not_transfers_or_opening` | Concluído |
| AC-015-03 | Saldo inicial de conta não aparece em receitas. | `QueriesAndReportsTests.cs::Reversal_reduces_expense_in_the_reversal_month_and_reclassification_moves_amount` | Concluído |
| AC-015-04 | Despesa de 200 em novembro estornada em 50 em dezembro: caixa → nov 200, dez −50 na catego… | `AcceptanceGapTests.cs::Reversal_in_a_later_month_reduces_that_month_in_both_regimes` | Concluído |
| AC-015-05 | Despesa de luz com competência 30/11 liquidada em 05/12: caixa → dezembro; competência → n… | `QueriesAndReportsTests.cs::Cash_and_competence_regimes_differ_by_date_used` | Concluído |
| AC-015-06 | Prevista vencida aparece em RPT-11 como vencida e no bucket de hoje do fluxo projetado; nu… | `AcceptanceGapTests.cs::Overdue_planned_is_open_item_and_projected_today_but_never_income_or_expense`<br>`QueriesAndReportsTests.cs::Projection_includes_overdue_planned_and_dashboard_is_consistent` | Concluído |
| AC-015-07 | Comparação com período A com despesas = 0 → `Δ%` nulo, UI exibe "—". | `QueriesAndReportsTests.cs::Account_filter_excludes_internal_transfers_from_cash_flow_but_keeps_external` | Concluído |
| AC-015-08 | (property) Invariantes BR-015-07 valem para datasets gerados aleatoriamente. | _property-based de relatórios não escrito_ | Sem teste |
| AC-015-09 | Percentuais de RPT-07 com 3 categorias iguais → 33,33% cada; nota de arredondamento exibid… | `QueriesAndReportsTests.cs::Projection_includes_overdue_planned_and_dashboard_is_consistent` | Concluído |
| AC-015-10 | CSV `excel-br` abre no Excel pt-BR com colunas e valores corretos; descrição `=HYPERLINK(.… | `QueriesAndReportsTests.cs::Comparison_returns_null_percentage_when_base_is_zero` | Concluído |
| AC-015-11 | Viewer pode exportar; usuário de outro workspace recebe 404. | `SecurityApiTests.cs::Viewer_can_export_and_other_workspace_gets_not_found` | Concluído |
| AC-015-12 | Relatório anual sobre 100 mil movimentações responde em p95 < 1 s (SPEC-003). | _k6: financialReport 1 ano p95 488–802 ms com ~100 mil movimentações_ | Manual |

### SPEC-016

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-016-01 | Cadastro cria usuário, workspace pessoal (BRL, America/Sao_Paulo), membership Owner e cate… | `SecurityApiTests.cs::Registration_creates_personal_workspace_owner_membership_and_default_categories` | Concluído |
| AC-016-02 | 6ª tentativa de login errada → bloqueio; mensagem idêntica para e-mail inexistente. | `GraphQLApiTests.cs::Login_failures_are_generic_and_lock_out_after_five_attempts` | Concluído |
| AC-016-03 | Para cada query/mutation de recurso: acesso com ID de outro workspace → `NOT_FOUND` e nenh… | `LedgerIntegrationTests.cs::Resources_of_another_workspace_are_not_found` | Concluído |
| AC-016-04 | Viewer executando qualquer mutation financeira → `FORBIDDEN`; Editor criando conta → `FORB… | `LedgerIntegrationTests.cs::Viewer_cannot_write_and_editor_cannot_manage_accounts` | Concluído |
| AC-016-05 | Admin tentando promover alguém a Owner → `FORBIDDEN`; último Owner saindo → `LAST_OWNER`. | `SecurityApiTests.cs::Admin_cannot_promote_to_owner_and_last_owner_cannot_leave` | Concluído |
| AC-016-06 | Convite usado duas vezes → segunda falha `INVITATION_INVALID`; expirado → `INVITATION_INVA… | `SecurityApiTests.cs::Invitation_cannot_be_used_twice` | Concluído |
| AC-016-07 | Membro removido: requisição seguinte com o mesmo cookie e `Finora-Workspace-Id` → `NOT_FOU… | `SecurityApiTests.cs::Removed_member_loses_access_on_the_next_request` | Concluído |
| AC-016-08 | Cabeçalho `Finora-Workspace-Id` de workspace sem membership → `NOT_FOUND`. | `GraphQLApiTests.cs::Other_workspace_header_is_not_found_and_missing_header_requires_workspace` | Concluído |
| AC-016-09 | 11ª requisição de login no mesmo minuto pelo mesmo IP → 429. | `SecurityApiTests.cs::Eleventh_login_from_the_same_ip_in_a_minute_is_429` | Concluído |
| AC-016-10 | Query com profundidade 11 ou custo acima do limite → erro antes da execução; operação não … | `SecurityApiTests.cs::Depth_and_cost_limits_reject_before_execution` | Concluído |
| AC-016-11 | Nenhum log da suíte de integração contém senha, cookie, valor monetário de teste conhecido… | `LogScanTests.cs::Logs_contain_no_secrets_personal_data_or_amounts` | Concluído |
| AC-016-12 | `POST /graphql` sem cabeçalho de preflight ou com `Content-Type: text/plain` → rejeitado (… | `GraphQLApiTests.cs::GraphQL_without_preflight_header_is_rejected` | Concluído |
| AC-016-13 | Cadastro com senha sem maiúscula, minúscula, número ou símbolo → 400 com a lista do que falta… | `PasswordPolicyTests.cs::Validates_each_requirement`, `SecurityApiTests.cs::Registration_rejects_a_password_without_the_required_composition…`, `auth.test.tsx`, E2E AC-001-01 | Concluído |

### SPEC-017

| AC | Critério | Teste(s) | Status |
|---|---|---|---|
| AC-017-01 | Requisição GraphQL produz trace com spans HTTP → GraphQL → Npgsql com o mesmo traceId que … | _inspeção no Aspire Dashboard; sem teste do exportador_ | Manual |
| AC-017-02 | Teste de varredura de logs (AC-016-11) passa. | `LogScanTests.cs::Logs_contain_no_secrets_personal_data_or_amounts` | Concluído |
| AC-017-03 | Métrica de reconciliação = 0 após suíte de integração. | _IntegrationTest.DisposeAsync reconcilia ao fim de cada teste de integração; carga M12: 0 divergências_ | Concluído |

