# SPEC-015 — Dashboard, Relatórios e Exportação CSV

| Campo | Valor |
|---|---|
| ID | SPEC-015 |
| Status | Em revisão |
| Requisitos cobertos | FR-RPT-01 … FR-RPT-09, FR-EXP-01 |
| Depende de | SPEC-011, SPEC-007, SPEC-008, SPEC-009, SPEC-010 |

## 1. Objetivo

Definir **cada indicador por fórmula** e regras de inclusão/exclusão, de modo que todo número exibido seja reproduzível a partir do razão e das previstas.

## 2. Definições base

| Símbolo | Definição |
|---|---|
| `W` | workspace corrente |
| `hoje` | hoje(W), SPEC-011 BR-011-42 |
| `P = [from, to]` | período fechado de datas locais; máximo 5 anos (`PERIOD_TOO_LONG`); `from ≤ to` |
| `regime` | `CASH` (padrão) usa `entry.effectiveDate`; `COMPETENCE` usa `entry.competenceDate` |
| `data(e)` | data do lançamento `e` conforme o regime |
| `Fa` | conjunto de contas financeiras do filtro (padrão: todas, inclusive arquivadas) |
| `Fc` | conjunto de categorias do filtro, **expandido com subcategorias** (padrão: todas) |
| `Ent(P)` | lançamentos de W com `data(e) ∈ P` |
| `RelA(e)` | `e` tem ao menos uma partida em conta de `Fa` |

Lançamentos considerados em receitas/despesas: todos os tipos. Por construção do razão (SPEC-011):
- `OPENING*` e transferências **não** tocam contas INCOME/EXPENSE → nunca entram em receitas/despesas.
- `REVERSAL` reduz a categoria no período do estorno (regime de caixa) ou na data do estorno (competência — o estorno é um novo fato econômico).
- `ADJUSTMENT_REVERSAL`/`ADJUSTMENT` anulam e relançam nas datas corretas.
- `RECLASSIFICATION` move valores entre categorias sem alterar o total.

Previstas (`PLANNED`) **nunca** entram em indicadores realizados; aparecem somente em indicadores marcados como **projetados**.

## 3. Indicadores

| ID | Indicador | Fórmula | Observações |
|---|---|---|---|
| **RPT-01** | Saldo da conta `a` em `D` | `Σ partidas(a) com effectiveDate ≤ D` | sempre caixa; independente do regime |
| **RPT-02** | Saldo consolidado em `D` | `Σ RPT-01(a, D)` para `a ∈ Fa` | também exibido como `ativos = Σ contas ASSET` e `dívidas = Σ contas LIABILITY` (negativo) |
| **RPT-03** | Receitas em P | `−Σ partidas em contas INCOME ∩ Fc`, de `e ∈ Ent(P)` com `RelA(e)` | pode ser negativa se estornos superarem receitas |
| **RPT-04** | Despesas em P | `Σ partidas em contas EXPENSE ∩ Fc`, de `e ∈ Ent(P)` com `RelA(e)` | idem |
| **RPT-05** | Resultado em P | `RPT-03 − RPT-04` | rótulo: "Resultado (receitas − despesas)" |
| **RPT-06** | Evolução mensal | para cada mês `m` em P: RPT-03, RPT-04, RPT-05 em `m ∩ P`, e RPT-02 no último dia de `m` (limitado a `hoje`) | meses parciais nas bordas são rotulados "parcial" |
| **RPT-07** | Distribuição por categoria | para cada categoria (agregada em nível `ROOT` ou `LEAF`): valor líquido como em RPT-03/04; `% = valor / Σ valores positivos do mesmo kind × 100` | categorias com valor ≤ 0 aparecem em lista separada "líquido negativo/zero" e não compõem percentuais; % half-even 2 casas (BR-011-12) |
| **RPT-08** | Fluxo de caixa (realizado) | para cada bucket `b` (dia/semana ISO/mês) em P: `entradas = Σ partidas > 0` e `saídas = Σ |partidas < 0|` das contas `Fa`, **excluindo lançamentos cujas duas partidas financeiras estão em `Fa`** (transferência interna); `saldoInicial(b) = RPT-02(início(b) − 1)`; `saldoFinal(b) = saldoInicial + entradas − saídas` | sempre caixa; transferência para conta fora de `Fa` é entrada/saída |
| **RPT-09** | Fluxo de caixa projetado | buckets com fim > hoje: realizado até hoje + previstas `PLANNED` de contas `Fa` com `dueDate` no bucket; **previstas vencidas** (`dueDate < hoje`) entram no bucket que contém `hoje` | rótulo "projetado"; transferências previstas internas a `Fa` excluídas |
| **RPT-10** | Comparação de períodos | para métrica `M` ∈ {RPT-03, 04, 05, 07 por categoria}: `Δ = M(B) − M(A)`; `Δ% = Δ / |M(A)| × 100`, **nulo** se `M(A) = 0` | períodos A e B independentes, mesmos filtros |
| **RPT-11** | A pagar / a receber em aberto | contagem e `Σ amount` de `PLANNED` EXPENSE / INCOME com `dueDate ≤ D`; subtotal vencidas (`dueDate < hoje`) | |
| **RPT-12** | Saldo projetado fim do mês | `RPT-02(hoje) + Σ efeitos de PLANNED (Fa) com dueDate ≤ último dia do mês corrente` | inclui vencidas |

Filtro por `statuses` aplica-se a listagens (SPEC-009) e a RPT-11; indicadores realizados usam o razão e ignoram o filtro de status.

### 3.1 Dashboard (`dashboardSummary`)

Período fixo: mês corrente (regime de caixa), sem filtros, exceto `Fa` opcional.

| Cartão | Indicador |
|---|---|
| Saldo consolidado | RPT-02(hoje), com ativos e dívidas |
| Saldo projetado no fim do mês | RPT-12 |
| Receitas do mês | RPT-03 |
| Despesas do mês | RPT-04 |
| Resultado do mês | RPT-05 |
| Contas a pagar / receber | RPT-11 (até fim do mês), destaque vencidas |
| Top 5 despesas por categoria raiz | RPT-07 |
| Evolução 6 meses | RPT-06 nos 6 meses civis até o corrente |
| Saldo por conta | RPT-01(hoje) por conta ativa |

## 4. Regras gerais

- **BR-015-01** Todos os indicadores são calculados no servidor; o frontend apenas formata.
- **BR-015-02** Toda resposta de relatório inclui metadados: `period`, `regime`, `filters` aplicados, `generatedAt`, `currency`.
- **BR-015-03** Rótulos financeiros na UI exibem tooltip com a definição resumida da fórmula (ex.: "Resultado = receitas − despesas efetivadas no período, por data de liquidação").
- **BR-015-04** Buckets: diário permitido para P ≤ 92 dias; semanal ≤ 2 anos; mensal ≤ 5 anos (`GRANULARITY_NOT_ALLOWED`).
- **BR-015-05** Semana = semana ISO (segunda a domingo).
- **BR-015-06** Indicadores de valores somam em `decimal` sem arredondamento; somente percentuais são arredondados (exibição).
- **BR-015-07** Consistência: RPT-05 do período = Σ RPT-05 dos meses de RPT-06; Σ RPT-07 (inclusive lista negativa) = RPT-04/RPT-03; saldo final de RPT-08 no último bucket = RPT-02(to) quando `Fa` = todas.

## 5. Exportação CSV (FR-EXP-01)

Via REST (SPEC-013): `GET /api/exports/{transactions|statement|report}.csv?...` com os mesmos filtros.

- **BR-015-20** Formatos: `excel-br` (padrão): UTF-8 com BOM, separador `;`, decimal `,`, datas `dd/MM/yyyy`; `standard`: UTF-8 sem BOM, separador `,`, decimal `.`, datas ISO. Valores sem separador de milhar e sem símbolo de moeda; coluna `moeda` separada.
- **BR-015-21** Proteção contra CSV injection: campos **textuais** iniciados por `=`, `+`, `-`, `@`, tab ou CR recebem prefixo `'`. Colunas numéricas não são alteradas.
- **BR-015-22** Valores com sinal: entradas positivas, saídas negativas (extrato e transações); relatórios usam os sinais das fórmulas.
- **BR-015-23** Streaming sem carregar tudo em memória; limite de 100.000 linhas (`EXPORT_TOO_LARGE`, sugerir período menor).
- **BR-015-24** Nome do arquivo: `finora-<tipo>-<from>_<to>.csv`. Exportação gera `audit_event`.
- **BR-015-25** Colunas de `transactions.csv`: `id; tipo; status; descricao; conta; conta_destino; categoria; competencia; vencimento; liquidacao; valor; valor_estornado; moeda; origem`.

## 6. Contratos GraphQL (rascunho)

```graphql
enum ReportRegime { CASH COMPETENCE }
enum Granularity { DAY WEEK MONTH }
enum CategoryLevel { ROOT LEAF }
input ReportFilterInput { from: LocalDate! to: LocalDate! regime: ReportRegime = CASH accountIds: [ID!] categoryIds: [ID!] }

type Query {
  dashboardSummary(accountIds: [ID!]): DashboardSummary!
  financialReport(filter: ReportFilterInput!, categoryLevel: CategoryLevel = ROOT): FinancialReport!   # RPT-03..07
  cashFlow(from: LocalDate!, to: LocalDate!, granularity: Granularity!, accountIds: [ID!], includeProjection: Boolean = true): CashFlowReport!  # RPT-08/09
  periodComparison(periodA: PeriodInput!, periodB: PeriodInput!, regime: ReportRegime = CASH, accountIds: [ID!], categoryIds: [ID!]): PeriodComparison!  # RPT-10
}
```

## 7. Critérios de aceite

Dataset de referência fixo (`fixtures/reports/reference-dataset` — **dados simulados**) com resultados esperados calculados manualmente e versionados.

- **AC-015-01** Para o dataset de referência, todos os indicadores RPT-01..12 batem com a planilha de resultados esperados.
- **AC-015-02** Transferência entre contas do filtro não altera receitas, despesas, nem entradas/saídas do fluxo; com apenas a origem no filtro, aparece como saída.
- **AC-015-03** Saldo inicial de conta não aparece em receitas.
- **AC-015-04** Despesa de 200 em novembro estornada em 50 em dezembro: caixa → nov 200, dez −50 na categoria; competência → nov 200 (competência de novembro), dez −50.
- **AC-015-05** Despesa de luz com competência 30/11 liquidada em 05/12: caixa → dezembro; competência → novembro.
- **AC-015-06** Prevista vencida aparece em RPT-11 como vencida e no bucket de hoje do fluxo projetado; nunca em RPT-03/04.
- **AC-015-07** Comparação com período A com despesas = 0 → `Δ%` nulo, UI exibe "—".
- **AC-015-08** (property) Invariantes BR-015-07 valem para datasets gerados aleatoriamente.
- **AC-015-09** Percentuais de RPT-07 com 3 categorias iguais → 33,33% cada; nota de arredondamento exibida.
- **AC-015-10** CSV `excel-br` abre no Excel pt-BR com colunas e valores corretos; descrição `=HYPERLINK(...)` exportada como `'=HYPERLINK(...)`; valor `-50,00` preservado.
- **AC-015-11** Viewer pode exportar; usuário de outro workspace recebe 404.
- **AC-015-12** Relatório anual sobre 100 mil movimentações responde em p95 < 1 s (SPEC-003).

## 8. Autorização

Todos os papéis podem consultar e exportar relatórios do workspace.

## 9. Testes

Unitário (fórmulas sobre modelo em memória), integração SQL com dataset de referência, property-based (BR-015-07), GraphQL, frontend (formatação e estados vazio/erro/carregando, gráficos com dados), E2E (relatório + exportação), carga (k6, Fase H).
