# ADR-0006 — Fronteira GraphQL × REST

- Status: Aceito
- Data: 2026-12-15

## Contexto
GraphQL não é adequado para tudo.

## Decisão
GraphQL para domínio; REST para auth, upload, download CSV, webhooks e health (SPEC-013).

## Consequências
Dois estilos de contrato a manter; cada um usado onde é mais natural.
