# ADR-0008 — Multi-tenancy por workspace

- Status: Aceito
- Data: 2026-12-15

## Contexto
Isolamento de dados e colaboração (Q1).

## Decisão
`workspace_id` em todas as tabelas de tenant, FKs compostas, filtro global EF, checagem por recurso, `NOT_FOUND` entre tenants; RLS como hardening futuro.

## Consequências
Disciplina em consultas SQL brutas (sempre parametrizar workspace).
