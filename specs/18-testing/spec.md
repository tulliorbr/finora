# SPEC-018 — Estratégia de Testes

| Campo | Valor |
|---|---|
| ID | SPEC-018 |
| Status | Aprovada (execução autônoma) |

## 1. Pirâmide e ferramentas

| Nível | Projeto/pasta | Ferramentas | Banco |
|---|---|---|---|
| Domínio (unit + property) | `backend/tests/Finora.Domain.Tests` | xUnit v3, FsCheck | nenhum |
| Arquitetura | `backend/tests/Finora.ArchitectureTests` | NetArchTest + reflexão | nenhum |
| Integração (aplicação + persistência) | `backend/tests/Finora.IntegrationTests` | xUnit v3, Testcontainers PostgreSQL 17, Respawn | **Postgres real** |
| API (GraphQL + REST) | `backend/tests/Finora.Api.Tests` | WebApplicationFactory, Hot Chocolate executor, Testcontainers | **Postgres real** |
| Frontend unit/componentes | `frontend/src/**/*.test.tsx` | Vitest, React Testing Library, Apollo MockedProvider, axe | — |
| E2E | `frontend/e2e` | Playwright contra Docker Compose | Postgres real |
| Carga | `tools/load` | k6 | Postgres real |

Mocks são permitidos somente em testes unitários; integridade financeira e persistência são validadas contra Postgres real (requisito do briefing).

## 2. Convenções

- Nome do teste referencia o critério de aceite: `AC_009_03_Settle_with_different_amount_keeps_planned_amount`.
- Traits: `[Trait("AC", "AC-009-03")]` — o script `tools/traceability` extrai a lista para atualizar a matriz.
- Relógio controlado por `FakeTimeProvider`; fuso de teste do servidor forçado a `Asia/Tokyo` em um job do CI para detectar dependência de fuso local (AC-011-15).
- Um container Postgres por assembly de teste (fixture de coleção), limpeza com Respawn entre testes, migrations aplicadas uma vez.
- Testes de concorrência usam conexões/escopos independentes e `Task.WhenAll` com barreira.

## 3. Property-based (FsCheck)

| Propriedade | Spec |
|---|---|
| Alocação: soma exata, desvio < 1 unidade mínima | AC-011-04 |
| Sequências aleatórias de operações mantêm INV-01/05/06/07/12 (modelo em memória vs Postgres) | AC-011-05, AC-010-13/14 |
| Recorrência: datas crescentes, limites, contagem | AC-009-11 |
| Extrato: abertura + entradas − saídas = fechamento | AC-007-07 |
| Relatórios: consistência BR-015-07 | AC-015-08 |

## 4. Matriz mínima por funcionalidade (Definição de Pronto)

Cada funcionalidade precisa de: unit de regra, integração com Postgres, teste GraphQL do contrato (sucesso + erros), autorização (outro workspace + papel insuficiente), e — se exposta na UI — teste de componente; jornadas da SPEC-001 cobertas por E2E.

## 5. CI

`ci.yml`: build + format check → testes de domínio/arquitetura → integração/API (Docker disponível no runner Linux) → frontend lint/typecheck/test/build → codegen check → E2E (Compose) → upload de relatórios (TRX, cobertura, Playwright).
