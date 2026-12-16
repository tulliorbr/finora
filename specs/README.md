# Finora — Especificações (Spec-Driven Development)

## Método

1. Nenhuma implementação sem spec **Aprovada**.
2. Cada spec segue `_templates/spec-template.md` e tem ID estável (`SPEC-NNN`).
3. Requisitos têm IDs estáveis (`FR-<MÓDULO>-NN`, `NFR-<TEMA>-NN`) e critérios de aceite (`AC-<SPEC>-NN`) verificáveis, escritos em Dado/Quando/Então.
4. Tarefas (`T-NNN`) referenciam requisitos; testes referenciam critérios de aceite (atributo/trait `AC` no nome ou metadado do teste).
5. `traceability.md` mantém a matriz requisito → spec → tarefa → implementação → teste.
6. Decisões arquiteturais viram ADRs em `docs/adr/`.

Ciclo de status: `Rascunho` → `Em revisão` → `Aprovada` → `Em implementação` → `Concluída` (Definição de Pronto atendida) · `Substituída`.

## Índice

| ID | Pasta | Conteúdo | Fase | Status |
|---|---|---|---|---|
| SPEC-000 | `00-product-overview/` | Discovery: visão, personas, escopo, premissas, riscos, decisões | A | Concluída |
| SPEC-001 | `01-personas-and-flows/` | Jornadas detalhadas e wireframes de baixa fidelidade | B | Concluída (E2E AC-001-01..08) |
| SPEC-002 | `02-functional-requirements/` | Catálogo consolidado de requisitos funcionais | B | Concluída |
| SPEC-003 | `03-non-functional-requirements/` | Desempenho, disponibilidade, acessibilidade (WCAG 2.2 AA), limites | B | **Concluída com pendências** (dashboard sob carga, LCP) |
| SPEC-004 | `04-architecture/` | C4, módulos, fronteiras, ADRs | A/C | Concluída |
| SPEC-005 | `05-domain-model/` | Agregados, invariantes, eventos, máquinas de estado | C | Concluída |
| SPEC-006 | `06-data-model/` | ER, tabelas, constraints, triggers, índices, migrations | C | Concluída |
| SPEC-007 | `07-accounts/` | Contas, tipos, saldo inicial, arquivamento, saldo e extrato | B | Concluída |
| SPEC-008 | `08-categories/` | Categorias, hierarquia, arquivamento, compatibilidade | B | Concluída com lacuna (AC-008-08: troca de `kind` não implementada) |
| SPEC-009 | `09-transactions/` | Receitas, despesas, previstas, liquidação, cancelamento, recorrência, datas | B | Concluída |
| SPEC-010 | `10-transfers-and-reversals/` | Transferência atômica, estorno total/parcial, ajuste, reclassificação | B | Concluída |
| SPEC-011 | `11-financial-invariants/` | Dinheiro, arredondamento, ledger, saldos, reconciliação, idempotência, concorrência | B | Concluída |
| SPEC-012 | `12-graphql-schema/` | SDL, convenções, paginação, erros, custos, evolução | C | Concluída com desvios (D-01, D-02, D-05) |
| SPEC-013 | `13-rest-integrations/` | Auth, upload, exportação, webhooks, health (OpenAPI) | C | Concluída |
| SPEC-014 | `14-imports/` | Importação CSV, mapeamento, pré-visualização, duplicidade, async | B | Concluída (D-14) |
| SPEC-015 | `15-reports-and-dashboard/` | Fórmulas e regras de inclusão/exclusão de cada indicador | B | Concluída |
| SPEC-016 | `16-security/` | Autenticação, workspaces, papéis, matriz de permissões, rate limiting | B/C | **Concluída com desvios** (trusted documents, D-03) |
| SPEC-017 | `17-observability/` | Traces, métricas, logs, correlação, redação de dados | C | Concluída (D-11) |
| SPEC-018 | `18-testing/` | Pirâmide, ferramentas, property-based, Testcontainers, E2E, carga | C | Concluída (CI não executado em runner) |
| SPEC-019 | `19-deployment/` | Compose local, CI/CD, ambientes, custos e limites de free tiers | C | Artefatos prontos; **deploy não executado** |
| — | `traceability.md` | Matriz de rastreabilidade | todas | Atualizada (M13) |

## Fases

A Discovery ✔ · B Specs ✔ · C Arquitetura ✔ · D Plano ✔ · E Fundação ✔ · F Implementação ✔ · G Testes ✔ · H Performance/Observabilidade/Segurança ✔ · I Documentação/Deploy ✔ (deploy real não executado)

Desvios e limitações: [`docs/execution-log.md`](../docs/execution-log.md).
