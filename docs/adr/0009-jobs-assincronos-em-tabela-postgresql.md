# ADR-0009 — Jobs assíncronos em tabela PostgreSQL

- Status: Aceito
- Data: 2026-12-15

## Contexto
Sem Redis/filas no R1.

## Decisão
`background_jobs` com `FOR UPDATE SKIP LOCKED`, `BackgroundService` com polling, retentativas com backoff.

## Consequências
Throughput limitado; suficiente para o volume (A01).
