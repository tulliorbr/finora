# SPEC-017 — Observabilidade

| Campo | Valor |
|---|---|
| ID | SPEC-017 |
| Status | Aprovada (execução autônoma) |
| Requisitos | NFR-OBS-01 … NFR-OBS-08 |

| ID | Requisito |
|---|---|
| NFR-OBS-01 | OpenTelemetry para traces, métricas e logs, exportando via OTLP (endpoint por `OTEL_EXPORTER_OTLP_ENDPOINT`). |
| NFR-OBS-02 | Instrumentação: ASP.NET Core, HttpClient, Npgsql, Hot Chocolate (operação, resolvers lentos), jobs em background (span por job). |
| NFR-OBS-03 | Correlação: W3C `traceparent`; `traceId` incluído em logs, `audit_events.correlation_id`, Problem Details e `extensions.traceId` de erros GraphQL; cabeçalho de resposta `Finora-Trace-Id`. |
| NFR-OBS-04 | Logs estruturados (JSON em produção) com `workspaceId` (uuid), `userId`, `operation`, `code`; **sem** valores monetários, descrições, e-mails, tokens (NFR-SEC-07). |
| NFR-OBS-05 | Métricas customizadas: `finora.ledger.entries.posted` (counter, por tipo), `finora.ledger.reconciliation.divergences` (gauge), `finora.idempotency.replays` (counter), `finora.concurrency.conflicts` (counter), `finora.jobs.duration` (histogram, por tipo/resultado), `finora.imports.rows` (counter, por classificação). |
| NFR-OBS-06 | Latência e falhas HTTP/GraphQL via métricas padrão `http.server.request.duration` + tag de nome da operação GraphQL. |
| NFR-OBS-07 | Local: Aspire Dashboard (container) recebe OTLP; Produção: qualquer backend OTLP (ex.: Grafana Cloud free tier) — opcional. |
| NFR-OBS-08 | Análise SQL: logs de comandos lentos (> 200 ms) com texto parametrizado (sem valores); `pg_stat_statements` habilitado no Compose. |

## Critérios de aceite

- **AC-017-01** Requisição GraphQL produz trace com spans HTTP → GraphQL → Npgsql com o mesmo traceId que aparece no `audit_event`.
- **AC-017-02** Teste de varredura de logs (AC-016-11) passa.
- **AC-017-03** Métrica de reconciliação = 0 após suíte de integração.
