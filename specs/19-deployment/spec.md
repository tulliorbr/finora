# SPEC-019 — Implantação, Ambientes e Custos

| Campo | Valor |
|---|---|
| ID | SPEC-019 |
| Status | Aprovada (execução autônoma) |
| Decisão | Q9 — Cloudflare Pages (front) + Azure Container Apps **ou** Fly.io (API) + Neon (Postgres) |

## 1. Ambientes

| Ambiente | Como |
|---|---|
| Local | `docker compose up` — postgres, api, web (nginx servindo o build + proxy `/api` e `/graphql`), aspire-dashboard |
| CI | GitHub Actions (ubuntu-latest) com Docker para Testcontainers e Compose |
| Produção (demo) | Front estático no Cloudflare Pages; API em container; Postgres gerenciado no Neon |

## 2. Mesmo site para cookies

Front em `app.<domínio>` e API em `api.<domínio>` (mesmo site registrável) → cookie `SameSite=Lax` funciona; CORS com origem explícita e `credentials`. Alternativa sem domínio próprio: Cloudflare Pages Functions/Worker como proxy de `/api` e `/graphql` para a API (mesma origem).

## 3. Pipeline

- `ci.yml` (push/PR): SPEC-018 §5.
- `deploy.yml` (manual `workflow_dispatch`, ambiente `production` com aprovação): build da imagem → push GHCR → `dotnet ef migrations bundle` executado com papel `finora_migrator` → deploy da imagem → deploy do front (Wrangler) → smoke test `/health/ready`.
- Segredos somente em GitHub Environments: `DATABASE_URL_APP`, `DATABASE_URL_MIGRATOR`, `WEBHOOK_SECRET_SANDBOX`, `CLOUDFLARE_API_TOKEN`, credenciais da plataforma da API.

## 4. Custos e limites de planos gratuitos (verificar condições vigentes antes do deploy)

| Serviço | Plano | Limites relevantes | Risco |
|---|---|---|---|
| Neon | Free | armazenamento ~0,5 GB por projeto; compute suspende após inatividade (cold start ~1 s); horas de compute mensais limitadas | suficiente para demo; suspensão aumenta latência da 1ª requisição |
| Azure Container Apps | Consumption (grant mensal gratuito de vCPU-s/GiB-s/requisições) | escala a zero → cold start de vários segundos | custo pode surgir se escala mínima > 0 |
| Fly.io | pay-as-you-go com máquinas pequenas | auto stop/start; pode exigir cartão | custo baixo, não necessariamente zero |
| Cloudflare Pages | Free | builds/mês limitados; banda generosa | baixo |
| GitHub Actions | Free para repositório público | minutos ilimitados em público; limitados em privado | baixo |
| GHCR | público gratuito | — | baixo |

Riscos documentados: cold start (NFR-OPS-04 aceita ≤ 15 s), rate limiting em memória vale por instância (manter 1 réplica — A04), sem SLA, backups conforme plano gratuito do Neon (histórico de restauração curto).

## 5. Status desta execução

A infraestrutura como código e os workflows são entregues; o **deploy real não foi executado** por exigir contas/credenciais do responsável (Cloudflare, Azure/Fly.io, Neon, GitHub). Passo a passo em `docs/deployment.md`.
