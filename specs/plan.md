# Plano de Execução (Fase D)

Status: Aprovado (execução autônoma autorizada em 2026-12-15). Cada tarefa referencia requisitos/ACs; o status real fica na matriz `traceability.md`.

| Milestone | Tarefas | Requisitos | Saída verificável |
|---|---|---|---|
| **M0 Fundação** | T-001 git + estrutura; T-002 solução .NET 10 e projetos; T-003 Directory.Build/Packages (versões centralizadas, analyzers, nullable, warnings como erro); T-004 Docker Compose (postgres, api, web, aspire-dashboard); T-005 CI GitHub Actions; T-006 health checks | NFR-OPS-01..03, NFR-MNT-05 | `dotnet build` limpo; `docker compose config` válido |
| **M1 Domínio** | T-010 `Currency/Money/MoneyAllocator`; T-011 `JournalEntry/Posting` + INV-01/02; T-012 `FinancialAccount`; T-013 `Category`; T-014 `Transaction` (estados, efeito líquido, estorno, ajuste, reclassificação, transferência); T-015 `RecurrenceRule/RecurringSeries`; T-016 testes de arquitetura | NFR-FIN-01..04, 12; FR-TRX-*, FR-TRF-*, FR-REV-* | testes unit + property verdes |
| **M2 Persistência e ledger** | T-020 DbContext, mapeamentos, migration inicial com triggers; T-021 `LedgerPoster` com travas ordenadas e saldo atômico; T-022 `IdempotencyGuard`; T-023 auditoria; T-024 `Reconciler`; T-025 fixture Testcontainers/Respawn | NFR-FIN-05..10, 13, 14 | AC-011-05..13, 16, 17 |
| **M3 Identidade e workspaces** | T-030 Identity + cookies + endpoints REST auth; T-031 contexto de workspace por cabeçalho; T-032 papéis e autorização; T-033 convites/membros; T-034 rate limiting | FR-IAM-*, NFR-SEC-* | AC-016-*, AC-013-01/02 |
| **M4 Contas e categorias** | T-040 casos de uso de contas (abertura, ajuste de saldo inicial, arquivamento); T-041 extrato e saldos; T-042 categorias + padrão; T-043 GraphQL (tipos, escalares, erros, paginação, DataLoaders, limites) | FR-ACC-*, FR-CAT-* | AC-007-*, AC-008-*, AC-012-* |
| **M5 Movimentações** | T-050 criar/liquidar/cancelar/editar; T-051 transferências; T-052 estorno/ajuste/reclassificação; T-053 consulta com filtros/ordenação/cursor; T-054 GraphQL | FR-TRX-01..06, 08; FR-TRF-*; FR-REV-* | AC-009-01..09, 15..17; AC-010-* |
| **M6 Recorrência** | T-060 séries + materializador + job; T-061 edição por escopo; T-062 GraphQL | FR-TRX-07 | AC-009-10..14 |
| **M7 Relatórios** | T-070 consultas SQL RPT-01..12; T-071 GraphQL; T-072 exportação CSV REST | FR-RPT-*, FR-EXP-01 | AC-015-*, AC-013-05 |
| **M8 Importação e integrações** | T-080 upload REST + fila de jobs; T-081 parser/detecção/mapeamento; T-082 classificação e confirmação; T-083 GraphQL; T-084 webhook sandbox | FR-IMP-*, FR-INT-01 | AC-014-*, AC-013-03/04 |
| **M9 Frontend base** | T-090 Vite/React/TS, roteamento, layout acessível; T-091 Apollo + link de workspace + codegen; T-092 auth; T-093 utilitários de dinheiro/data | NFR-UX-*, NFR-MNT-04 | Vitest verde, build |
| **M10 Telas** | T-100 dashboard; T-101 contas/extrato; T-102 movimentações (form, ações); T-103 categorias; T-104 relatórios/gráficos/CSV; T-105 importação; T-106 configurações/membros | SPEC-001 | testes de componente |
| **M11 E2E** | T-110 Playwright com Compose: jornadas AC-001-01..08 | SPEC-001 | E2E verde |
| **M12 Qualidade operacional** | T-120 OpenTelemetry + métricas; T-121 k6; T-122 revisão de segurança; T-123 análise de índices | NFR-OBS-*, NFR-PERF-*, NFR-SEC-* | relatórios em `docs/` |
| **M13 Documentação e deploy** | T-130 README, guia de desenvolvimento; T-131 Dockerfiles de produção, `deploy.yml`, `docs/deployment.md` | SPEC-019 | revisão |

## Ordem e critérios

Execução sequencial M0 → M13. Uma tarefa só é marcada concluída quando seus testes estão verdes (Definição de Pronto). Desvios e limitações são registrados em `docs/execution-log.md`.
