# ADR-0010 — Trusted documents em produção

- Status: Aceito
- Data: 2026-12-15

## Contexto
Reduzir superfície de ataque GraphQL.

## Decisão
Codegen gera manifesto de operações persistidas; produção aceita apenas ids conhecidos; dev aceita documentos livres.

## Consequências
Exige sincronizar deploy de front e API.
