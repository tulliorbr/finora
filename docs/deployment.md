# Implantação — SPEC-019 / ADR-0011

> **Status:** os artefatos estão prontos (imagem, workflows, configuração), mas **nenhum deploy foi executado**. Isso exige contas e segredos do responsável (Neon, Fly.io, Cloudflare, GitHub). Os limites de planos gratuitos abaixo foram registrados na SPEC-019 e **mudam com frequência**: confira as condições vigentes antes de contratar.

## 1. Topologia

```
navegador ──https──► Cloudflare Pages (app.<domínio>)
                       ├─ /            → SPA estática (frontend/dist, fallback _redirects)
                       └─ /graphql, /api/* → Pages Function (deploy/cloudflare/functions) ──https──► Fly.io (API, 1 máquina)
                                                                                                       │
                                                                                                       └──TLS──► Neon (PostgreSQL)
```

- **Mesma origem:** o SPA usa caminhos relativos, e a Pages Function encaminha `/graphql` e `/api/*` para a API. O cookie de sessão `__Host-finora` (Secure, SameSite=Lax) fica first-party no domínio do app, e não é preciso CORS.
- **Uma réplica:** o rate limiting é em memória e o worker de jobs disputa leases por `SKIP LOCKED`. Escalar horizontalmente exige um rate limiter distribuído (ADR-0011, premissa A04).
- **TLS** termina no edge do Fly, que entrega `X-Forwarded-Proto=https`. A API emite HSTS fora do ambiente Local.

## 2. Pré-requisitos (uma vez)

1. **Neon:** crie o projeto (região próxima de `gru`) e dois papéis:
   ```sql
   -- dono do schema, usado só pelas migrations
   create role finora_migrator login password '<gerar>';
   grant create on schema public to finora_migrator;  -- ou torne-o owner do database
   -- runtime, só DML (NFR-SEC-09)
   create role finora_app login password '<gerar>';
   grant usage on schema public to finora_app;
   alter default privileges for role finora_migrator in schema public grant select, insert, update, delete on tables to finora_app;
   alter default privileges for role finora_migrator in schema public grant usage, select on sequences to finora_app;
   ```
   Use as connection strings com `SSL Mode=Require`. `pg_stat_statements` costuma vir disponível no Neon (`create extension if not exists pg_stat_statements;` com o papel dono).
2. **Fly.io:** `fly apps create finora-api` e depois `fly volumes create finora_keys --size 1 --region gru`. O volume guarda as chaves de Data Protection: sem ele, as sessões caem a cada deploy. Segredos:
   ```bash
   fly secrets set ConnectionStrings__Finora="Host=...;Database=...;Username=finora_app;Password=...;SSL Mode=Require" \
                   Webhooks__SandboxBank__Secret="<gerar 32+ bytes>" \
                   OTEL_EXPORTER_OTLP_ENDPOINT="<opcional: backend OTLP>"
   ```
   Complete `ForwardedHeaders__KnownNetworks__1..` em `deploy/fly.toml` com **todas** as faixas de https://www.cloudflare.com/ips/. Sem isso, o rate limiter enxerga o IP de saída da Cloudflare e clientes atrás do mesmo PoP dividem o mesmo limite.
3. **Cloudflare Pages:** crie o projeto `finora` (upload direto, sem integração Git) e defina a variável `API_ORIGIN=https://finora-api.fly.dev`.
4. **GitHub:** crie o environment `production` com *required reviewers* e os segredos `DATABASE_URL_MIGRATOR`, `FLY_API_TOKEN`, `CLOUDFLARE_API_TOKEN` e `CLOUDFLARE_ACCOUNT_ID`, mais a variável `API_BASE_URL`. Ajuste `app` e `primary_region` em `deploy/fly.toml`.

## 3. Deploy

`Actions → deploy → Run workflow` (`.github/workflows/deploy.yml`):

1. build da imagem `backend/Dockerfile` e push para o GHCR;
2. `dotnet ef migrations bundle`, executado com `DATABASE_URL_MIGRATOR` (a API nunca roda DDL: `Database__MigrateOnStartup=false`);
3. `flyctl deploy --image …`;
4. build do frontend, cópia das Pages Functions e do `_redirects`, e `wrangler pages deploy`;
5. smoke test em `/health/ready` (até 150 s, para absorver o cold start).

**Rollback:** `fly deploy --image ghcr.io/<repo>/api:<sha anterior>`. Migrations são aditivas por convenção; se houver uma destrutiva, ela deve vir acompanhada de um plano de reversão escrito na PR.

## 4. Configuração da API (variáveis)

| Variável | Produção | Observação |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | desliga introspecção; proíbe `Security__AllowInsecureTransport` |
| `ConnectionStrings__Finora` | papel `finora_app` | segredo |
| `ConnectionStrings__FinoraMigrations` | — | só se quiser migrar no startup (não recomendado) |
| `Database__MigrateOnStartup` | `false` | migrations ficam no pipeline |
| `ForwardedHeaders__Enabled` / `__ForwardLimit` / `__KnownNetworks__N` | `true` / `2` / Fly 6PN + Cloudflare | IP real do cliente para rate limit e auditoria |
| `Webhooks__SandboxBank__Secret` | segredo | HMAC do banco simulado |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | opcional | traces, métricas e logs (ex.: Grafana Cloud free) |
| `RateLimits__Scale` | **não definir** | existe só para E2E e carga |

## 5. Custos e riscos (ver SPEC-019 §4)

| Serviço | Plano | Risco principal |
|---|---|---|
| Neon | Free | compute suspende quando ocioso (≈1 s na 1ª consulta); armazenamento ~0,5 GB; restauração com histórico curto |
| Fly.io | pay-as-you-go, `shared-cpu-1x` 512 MB com auto stop | custo baixo, não necessariamente zero; pode exigir cartão; cold start de alguns segundos (NFR-OPS-04 aceita ≤ 15 s) |
| Cloudflare Pages | Free | limite de builds e de invocações de Functions por dia |
| GitHub Actions / GHCR | grátis em repositório público | minutos limitados em privado |

Referência de capacidade: no cenário de referência (1 vCPU, 512 MB), a API sustentou 50 mutations/s e as metas de leitura, exceto o `dashboardSummary` sob carga mista (`docs/performance.md`). A importação de 20 mil linhas atinge **429 MB** de pico. Com 512 MB a folga é pequena, então prefira 1 GB se a importação for usada com arquivos grandes.

## 6. Checklist pós-deploy

- [ ] `GET /health/ready` = 200; `/graphql` sem `GraphQL-Preflight` = 400.
- [ ] Resposta do app com `Strict-Transport-Security`, CSP e `X-Frame-Options`.
- [ ] Cadastro, login e criação de uma movimentação pela UI; o `audit_event` traz o `correlation_id` igual ao `Finora-Trace-Id`.
- [ ] Job diário de reconciliação executado e `finora.ledger.reconciliation.divergences = 0`.
- [ ] `create table x(i int)` com `finora_app` falha (sem DDL).
