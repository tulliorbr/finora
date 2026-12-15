# ADR-0004 — Representação monetária

- Status: Aceito
- Data: 2026-12-15

## Contexto
Evitar erros de ponto flutuante e ambiguidades.

## Decisão
`decimal` em C#, `numeric(19,4)` no Postgres, escalar GraphQL `Decimal` como string, sem `number` no frontend; sem arredondamento implícito; alocação por maior resto; half-even só para exibição.

## Consequências
Clientes precisam tratar strings; maior segurança.
