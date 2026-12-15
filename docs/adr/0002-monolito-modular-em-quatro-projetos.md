# ADR-0002 — Monólito modular em quatro projetos

- Status: Aceito
- Data: 2026-12-15

## Contexto
Domínio coeso, volume pequeno, transações ACID entre contas e lançamentos.

## Decisão
Projetos Domain, Application, Infrastructure, Api; módulos por namespace; testes de arquitetura. Application referencia abstrações do EF Core (DbSet/IQueryable) para consultas, evitando uma camada de repositórios genéricos; Domain permanece livre de dependências.

## Consequências
Acoplamento controlado da Application ao EF Core (aceito); extração de módulos futura exige separar contextos.
