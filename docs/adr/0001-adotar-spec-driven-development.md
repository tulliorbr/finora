# ADR-0001 — Adotar Spec-Driven Development

- Status: Aceito
- Data: 2026-12-15

## Contexto
Requisitos, regras financeiras e critérios de aceite precisam ser revisáveis antes do código e rastreáveis até os testes.

## Decisão
Specs em `specs/` com IDs estáveis (SPEC/FR/NFR/BR/AC), matriz em `specs/traceability.md`, testes com trait `AC`.

## Consequências
Mais documentação inicial; ganho em rastreabilidade e revisão.
