# ADR-0005 — Datas de negócio e fusos

- Status: Aceito
- Data: 2026-12-15

## Contexto
Competência, vencimento e liquidação não são instantes.

## Decisão
`date`/`DateOnly` para datas de negócio; `timestamptz` UTC para instantes; `hoje` pelo fuso IANA do workspace via `TimeProvider`.

## Consequências
Requer disciplina de tipos; elimina dependência do fuso do servidor.
