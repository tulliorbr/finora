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
| SPEC-000 | `00-product-overview/` | Discovery: visão, personas, escopo, premissas, riscos, decisões | A | Aprovada |
| SPEC-001 | `01-personas-and-flows/` | Jornadas detalhadas e wireframes de baixa fidelidade | B | **Em revisão** |
| SPEC-002 | `02-functional-requirements/` | Catálogo consolidado de requisitos funcionais | B | **Em revisão** |
| SPEC-003 | `03-non-functional-requirements/` | Desempenho, disponibilidade, acessibilidade (WCAG 2.2 AA), limites | B | **Em revisão** |
| SPEC-004 | `04-architecture/` | C4, módulos, fronteiras, ADRs | A/C | Direção aprovada |
| SPEC-005 | `05-domain-model/` | Agregados, invariantes, eventos, máquinas de estado | C | Planejada |
| SPEC-006 | `06-data-model/` | ER, tabelas, constraints, triggers, índices, migrations | C | Planejada |
| SPEC-007 | `07-accounts/` | Contas, tipos, saldo inicial, arquivamento, saldo e extrato | B | **Em revisão** |
| SPEC-008 | `08-categories/` | Categorias, hierarquia, arquivamento, compatibilidade | B | **Em revisão** |
| SPEC-009 | `09-transactions/` | Receitas, despesas, previstas, liquidação, cancelamento, recorrência, datas | B | **Em revisão** |
| SPEC-010 | `10-transfers-and-reversals/` | Transferência atômica, estorno total/parcial, ajuste, reclassificação | B | **Em revisão** |
| SPEC-011 | `11-financial-invariants/` | Dinheiro, arredondamento, ledger, saldos, reconciliação, idempotência, concorrência | B | **Em revisão** |
| SPEC-012 | `12-graphql-schema/` | SDL, convenções, paginação, erros, custos, evolução | C | Planejada |
| SPEC-013 | `13-rest-integrations/` | Auth, upload, exportação, webhooks, health (OpenAPI) | C | Planejada |
| SPEC-014 | `14-imports/` | Importação CSV, mapeamento, pré-visualização, duplicidade, async | B | **Em revisão** |
| SPEC-015 | `15-reports-and-dashboard/` | Fórmulas e regras de inclusão/exclusão de cada indicador | B | **Em revisão** |
| SPEC-016 | `16-security/` | Autenticação, workspaces, papéis, matriz de permissões, rate limiting | B/C | **Em revisão** |
| SPEC-017 | `17-observability/` | Traces, métricas, logs, correlação, redação de dados | C | Planejada |
| SPEC-018 | `18-testing/` | Pirâmide, ferramentas, property-based, Testcontainers, E2E, carga | C | Planejada |
| SPEC-019 | `19-deployment/` | Compose local, CI/CD, ambientes, custos e limites de free tiers | C | Planejada |
| — | `traceability.md` | Matriz de rastreabilidade | todas | Atualizada (Fase B) |

## Fases

A Discovery ✔ · B Specs ← **atual** · C Arquitetura · D Plano · E Fundação · F Implementação · G Testes · H Performance/Observabilidade/Segurança · I Documentação/Deploy
