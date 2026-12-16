# SPEC-003 — Requisitos Não Funcionais

| Campo | Valor |
|---|---|
| ID | SPEC-003 |
| Status | Em revisão |
| Requisitos cobertos | NFR-PERF-*, NFR-UX-*, NFR-OPS-*, NFR-MNT-* |
| Relacionadas | SPEC-011 (NFR-FIN), SPEC-016 (NFR-SEC), SPEC-017 (NFR-OBS) |

## 1. Cenário de referência de carga

Workspace "grande" sintético (**dados simulados**): 20 contas, 150 categorias, 100.000 movimentações em 5 anos, 30 séries recorrentes, 10 membros. Banco: Postgres 17 com 1 vCPU / 1 GB (similar ao free tier).

## 2. Desempenho (NFR-PERF)

| ID | Operação | Meta (p95, servidor, cenário de referência) |
|---|---|---|
| NFR-PERF-01 | Queries de listagem paginada (25 itens) | < 300 ms |
| NFR-PERF-02 | Mutations financeiras (criar, liquidar, transferir, estornar) | < 500 ms |
| NFR-PERF-03 | `dashboardSummary` | < 800 ms |
| NFR-PERF-04 | `financialReport` / `cashFlow` de 1 ano | < 1 s; 5 anos mensal < 3 s |
| NFR-PERF-05 | Extrato de 1 ano, primeira página | < 400 ms |
| NFR-PERF-06 | Importação 20.000 linhas | preview < 30 s; confirmação < 60 s |
| NFR-PERF-07 | Exportação 100.000 linhas | início do download < 2 s; streaming |
| NFR-PERF-08 | Throughput sustentado de mutations no mesmo workspace | ≥ 50 req/s sem erro nem divergência |
| NFR-PERF-09 | N+1 | nº de comandos SQL por operação GraphQL é constante em relação ao tamanho da página (verificado em teste) |
| NFR-PERF-10 | Frontend | LCP < 2,5 s em 4G simulado; bundle inicial < 250 KB gzip |

## 3. Limites operacionais

| Item | Limite |
|---|---|
| Página GraphQL | padrão 25, máx. 100 |
| Profundidade GraphQL | 10 |
| Corpo de requisição GraphQL | 256 KB |
| Upload CSV | 5 MB / 20.000 linhas |
| Período de relatório | 5 anos (granularidade conforme SPEC-015) |
| Exportação | 100.000 linhas |
| Contas ativas / categorias / membros / workspaces por usuário | 200 / 500 / 20 / 10 |

## 4. Usabilidade e acessibilidade (NFR-UX)

| ID | Requisito |
|---|---|
| NFR-UX-01 | WCAG 2.2 nível AA; verificação automatizada com axe em testes de componente e E2E; navegação completa por teclado. |
| NFR-UX-02 | Responsivo de 360 px a 1920 px. |
| NFR-UX-03 | Valores sempre com moeda, sinal explícito e cor **não** como único indicador (ícone/texto "entrada"/"saída"). |
| NFR-UX-04 | Estados de carregamento, vazio e erro em toda tela de dados. |
| NFR-UX-05 | Indicadores exibem período, regime e tooltip da fórmula (SPEC-015 BR-015-03). |
| NFR-UX-06 | Previstas visualmente distintas de efetivadas; vencidas destacadas. |
| NFR-UX-07 | pt-BR com textos externalizados (preparado para i18n); datas `dd/MM/yyyy`, moeda `R$ 1.234,56`. |
| NFR-UX-08 | Navegadores: duas últimas versões de Chrome, Edge, Firefox e Safari. |
| NFR-UX-09 | Controles de formulário com aparência própria e consistente entre navegadores: lista suspensa, seletor de data (digitação `dd/mm/aaaa` + calendário pt-BR), modal e menus acessíveis por teclado e leitor de tela (ADR-0013). Página inicial pública apresenta o produto antes do login. |

## 5. Operação (NFR-OPS)

| ID | Requisito |
|---|---|
| NFR-OPS-01 | Ambiente local completo com `docker compose up` (API, Postgres, frontend, Aspire Dashboard). |
| NFR-OPS-02 | Migrations versionadas, aplicadas por etapa explícita de deploy (não no startup em produção). |
| NFR-OPS-03 | Health checks `live` (processo) e `ready` (banco + migrations aplicadas). |
| NFR-OPS-04 | Sem SLA no R1 (demo); cold start tolerado ≤ 15 s. |
| NFR-OPS-05 | Backup: recurso nativo do provedor de banco (point-in-time ou snapshots), documentado com limites. |
| NFR-OPS-06 | Shutdown gracioso: jobs em execução concluem ou são liberados para retomada. |

## 6. Manutenibilidade (NFR-MNT)

| ID | Requisito |
|---|---|
| NFR-MNT-01 | Cobertura de linhas ≥ 90% em Domain e ≥ 80% em Application; mutação (Stryker.NET) ≥ 70% no módulo Ledger. |
| NFR-MNT-02 | Testes de arquitetura impedem dependências proibidas entre camadas/módulos. |
| NFR-MNT-03 | Snapshot do schema GraphQL versionado; mudança breaking exige ADR/deprecação. |
| NFR-MNT-04 | Tipos do frontend gerados do schema (codegen) e verificados no CI. |
| NFR-MNT-05 | Lint/format obrigatórios (dotnet format, ESLint, Prettier) no CI. |
| NFR-MNT-06 | Toda tarefa atualiza a matriz de rastreabilidade. |

## 7. Critérios de aceite

- **AC-003-01** Teste de carga (k6) no cenário de referência atinge NFR-PERF-01..05 e 08.
- **AC-003-02** Teste de contagem de SQL comprova NFR-PERF-09 para `transactions`, `accounts` e `statement`.
- **AC-003-03** axe sem violações sérias/críticas nas telas do E2E.
- **AC-003-04** `docker compose up` em máquina limpa sobe o ambiente e o E2E passa.
