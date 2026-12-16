# Finora

Plataforma de finanças pessoais e de pequenos negócios com **razão de partidas dobradas imutável**, API **GraphQL** (Hot Chocolate) mais REST onde faz sentido, frontend **React** e **PostgreSQL**. O projeto foi construído com *Spec-Driven Development*: toda funcionalidade nasce de uma spec aprovada em [`specs/`](specs/README.md), e cada critério de aceite aponta para um teste.

> Todos os dados de exemplo, fixtures e cargas de teste deste repositório são **simulados**.

## Telas

| | |
|---|---|
| ![Página inicial](docs/screenshots/01-pagina-inicial.png) | ![Visão geral](docs/screenshots/04-visao-geral.png) |
| ![Movimentações](docs/screenshots/05-movimentacoes.png) | ![Nova movimentação](docs/screenshots/08-nova-movimentacao.png) |
| ![Relatório de fluxo de caixa](docs/screenshots/16-relatorio-fluxo-de-caixa.png) | ![Revisão de importação](docs/screenshots/19-revisao-da-importacao.png) |
| ![Cadastro com senha forte](docs/screenshots/03-cadastro.png) | ![Modo escuro](docs/screenshots/23-modo-escuro-visao-geral.png) |

Todas as 28 capturas (desktop, modo escuro e celular) estão em [`docs/screenshots/`](docs/screenshots/). Os dados são simulados.

## O que tem aqui

| Pasta | Conteúdo |
|---|---|
| `specs/` | Specs SPEC-000..019, plano (`plan.md`) e matriz de rastreabilidade (`traceability.md`) |
| `docs/adr/` | Decisões de arquitetura (ADR-0001..0013) |
| `docs/` | Relatórios de [desempenho](docs/performance.md), [segurança](docs/security-review.md), [observabilidade](docs/observability.md), [implantação](docs/deployment.md) e [registro de execução / desvios](docs/execution-log.md) |
| `backend/` | .NET 10: `Finora.Domain` → `Finora.Application` → `Finora.Infrastructure` → `Finora.Api`, mais testes (domínio, arquitetura, integração e API) |
| `frontend/` | React 19 + TypeScript + Vite, Apollo Client, GraphQL Codegen, RHF + Zod, Radix UI, Vitest/RTL, Playwright |
| `tools/` | `perf/` (k6 + seed do cenário de referência), `sandbox-bank/` (webhook assinado de banco simulado), `postgres/` (scripts de init) |
| `deploy/` | Configuração da API no Fly.io e proxy same-origin do Cloudflare Pages |

## Regras financeiras, em uma tela

- Dinheiro é `decimal`/`numeric(19,4)` no backend e string decimal (`"1234.56"`) no transporte e no frontend (big.js). **Nunca** float/double: um teste de arquitetura e o ESLint barram isso.
- Toda movimentação gera lançamentos balanceados (Σ = 0) num **ledger append-only**, garantido por triggers no banco. Saldo é Σ dos postings; `account_balances` é só uma projeção, reconciliada diariamente.
- Correções são feitas por **estorno** (lançamento compensatório) ou **ajuste**, nunca por `UPDATE` em lançamento.
- Datas de competência, vencimento e liquidação são separadas; "hoje" segue o fuso do workspace.
- Mutations financeiras são **idempotentes** (`idempotencyKey`) e usam travas ordenadas (sem deadlock) e versão otimista nos agregados.

## Rodando localmente

Pré-requisitos: Docker (com Compose), .NET SDK 10.0.4xx, Node 24.

```bash
docker compose up -d --build        # postgres, api, web, aspire-dashboard
```

| Serviço | URL |
|---|---|
| App (nginx servindo o build + proxy same-origin) | http://localhost:8088 |
| API direta | http://localhost:5080 (`/graphql`, `/api/*`, `/health/ready`) |
| Aspire Dashboard (traces, métricas, logs) | http://localhost:18898 |
| PostgreSQL | `127.0.0.1:5442` (usuário dono `finora`; a API usa `finora_app`, só DML) |

Para ver o app com dados, crie o ambiente de demonstração, feito inteiramente pela API pública e com dados **simulados**: 24 meses de histórico pessoal (8 contas, uma arquivada), um segundo workspace de PJ, dois membros convidados, importações de extrato, contas vencidas, estorno e recorrências.

```bash
node tools/demo/seed-demo.mjs      # depois entre em http://localhost:8088 com ana.silva@finora.dev / Vitrine@Orcamento2026
cd frontend && npm run screenshots # refaz as capturas de docs/screenshots a partir desse ambiente
```

O compose roda no ambiente **Local**, que libera HTTP sem TLS (`Security:AllowInsecureTransport`). Essa flag derruba a aplicação se for usada em Production.

### Desenvolvimento com hot reload

```bash
docker compose up -d postgres                       # só o banco
cd backend && dotnet run --project src/Finora.Api   # http://localhost:5080, migra ao iniciar
cd frontend && npm ci && npm run dev                # http://localhost:5173, proxy para a API
```

Mudou o schema GraphQL? Rode `UPDATE_SCHEMA_SNAPSHOT=1 dotnet test --project tests/Finora.Api.Tests -- --filter-method "*Schema_snapshot*"` no backend e depois `npm run codegen` no frontend. O CI verifica os dois.

## Testes

```bash
# backend (Docker necessário: Testcontainers sobe PostgreSQL 17 real)
cd backend
dotnet test                                                     # tudo
dotnet test --project tests/Finora.Domain.Tests                 # rápido: domínio + property-based (FsCheck)
dotnet test --project tests/Finora.IntegrationTests -- --filter-class "*ImportTests"

# frontend
cd frontend
npm run lint && npm run typecheck && npm test && npm run build && npm run check:bundle

# E2E contra o stack do compose (escala o rate limit para a suíte)
FINORA_RATE_LIMIT_SCALE=20 docker compose up -d --build
cd frontend && npx playwright test

# carga (cenário de referência com 1 vCPU, ver docs/performance.md)
FINORA_RATE_LIMIT_SCALE=1000 docker compose -f docker-compose.yml -f docker-compose.perf.yml up -d --build
node tools/perf/seed-reference.mjs > seed.json
docker run --rm -i -e SCENARIO="$(cat seed.json)" grafana/k6:latest run - < tools/perf/finora.k6.js
```

Os testes referenciam critérios de aceite com `[Trait("AC", "AC-xxx-yy")]` ou com o ID no nome. A matriz [`specs/traceability.md`](specs/traceability.md) liga requisito → tarefa → implementação → teste.

## Webhook do banco simulado

```bash
node tools/sandbox-bank/send-event.mjs --workspace=<workspaceId> --account=<accountId> --amount=-42.90 --description="Compra simulada"
```
Veja [`tools/sandbox-bank/README.md`](tools/sandbox-bank/README.md).

## Implantação

Os workflows estão em `.github/workflows/`: `ci.yml` em push/PR e `deploy.yml` manual, com aprovação. **Nenhum deploy real foi executado** nesta entrega, porque isso depende das contas do responsável. O passo a passo, os custos e os limites dos planos gratuitos estão em [`docs/deployment.md`](docs/deployment.md).

## Limitações conhecidas

Ver [`docs/execution-log.md`](docs/execution-log.md). Principais: *trusted documents* GraphQL não implementados, `dashboardSummary` no limite da meta sob carga mista com 1 vCPU, exclusão de conta de usuário prevista para R2, e erros de validação de documento do Hot Chocolate 16 sem código mapeado.
