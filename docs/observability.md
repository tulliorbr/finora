# Observabilidade — T-120 (M12)

Referência: SPEC-017. Local: `docker compose up` sobe o **Aspire Dashboard** em http://localhost:18898, recebendo OTLP da API (`OTEL_EXPORTER_OTLP_ENDPOINT=http://aspire-dashboard:18889`). Em produção, qualquer backend OTLP serve; sem a variável, nada é exportado e os logs JSON continuam no stdout.

| ID | Situação | Como |
|---|---|---|
| NFR-OBS-01 Traces, métricas e logs via OTLP | ✅ (logs adicionados no M12) | `Program.cs`: `AddOpenTelemetry().WithTracing/WithMetrics/WithLogging`, todos com `AddOtlpExporter` condicionado à variável. |
| NFR-OBS-02 Instrumentação | ✅ (jobs adicionados no M12) | ASP.NET Core (exceto `/health`), HttpClient, Npgsql, Hot Chocolate (`AddInstrumentation`, com o nome da operação no nome do span). **Novo:** um span `job <kind>` (`ActivitySource "Finora.Jobs"`, Consumer) por job, com `finora.job.kind`, `finora.job.id` e `finora.job.attempt`, e status Error na falha. |
| NFR-OBS-03 Correlação | ✅ com ressalva | O `traceId` W3C vai em `audit_events.correlation_id` (nos jobs, o traceId do span do job), em Problem Details (`traceId`), em `extensions.traceId` dos erros GraphQL de execução (**novo**) e no cabeçalho `Finora-Trace-Id` de **toda** resposta (**novo**). Ressalva: erros de validação de documento do HC16 não passam pelo filtro de erros e só têm o cabeçalho. |
| NFR-OBS-04 Logs estruturados sem dados sensíveis | ✅ | JSON no console fora de Development, com escopos (TraceId, SpanId, RequestPath). Verificado pelo `LogScanTests` (AC-016-11 / AC-017-02). |
| NFR-OBS-05 Métricas de negócio | ✅ | `finora.ledger.entries.posted{type}`, `finora.ledger.reconciliation.divergences` (gauge, atualizado pelo job diário), `finora.idempotency.replays`, `finora.concurrency.conflicts`, `finora.jobs.duration{kind,outcome}`, `finora.imports.rows{classification=imported\|skipped}` (tag adicionada no M12). |
| NFR-OBS-06 Latência HTTP/GraphQL | ⚠️ | `http.server.request.duration` (ASP.NET Core) está presente. **Desvio:** a métrica não tem a tag com o nome da operação GraphQL. O nome vem do corpo, controlado pelo cliente, e marcá-lo exigiria internals do HC16 sem API documentada, além de abrir cardinalidade ilimitada. A latência por operação fica disponível nos spans, que levam o nome da operação. |
| NFR-OBS-07 Aspire local | ✅ | Serviço `aspire-dashboard` no compose. |
| NFR-OBS-08 Análise SQL | ✅ (adicionado no M12) | `SlowCommandInterceptor` registra comandos com ≥ 200 ms em Warning, só com o texto parametrizado (sem valores). O Postgres do compose sobe com `shared_preload_libraries=pg_stat_statements`, `log_min_duration_statement=500` e a extensão criada por `tools/postgres/01-extensions.sql`. |

## Consultas úteis

```sql
-- top 10 por tempo total (pg_stat_statements)
select calls, round(total_exec_time) as total_ms, round(mean_exec_time, 1) as mean_ms, left(query, 120)
from pg_stat_statements order by total_exec_time desc limit 10;

-- reconciliação manual (INV-05 / INV-12): deve devolver 0 linhas
select b.ledger_account_id from account_balances b
left join (select ledger_account_id, sum(amount) t from postings group by 1) p using (ledger_account_id)
where b.balance <> coalesce(p.t, 0);
```

## AC-017

- **AC-017-01** (trace HTTP → GraphQL → Npgsql com o mesmo traceId do audit): instrumentação configurada e `correlation_id` gravado a partir de `Activity.Current`. Inspecionado no Aspire Dashboard durante o M11. **Sem teste automatizado** de ponta a ponta do exportador.
- **AC-017-02**: `LogScanTests`.
- **AC-017-03** (divergência 0): após a carga do M12, a reconciliação deu 0 divergências em 1.999 contas e Σ global = 0 (`docs/performance.md`). Nos testes de integração, a reconciliação roda ao fim dos testes financeiros.
