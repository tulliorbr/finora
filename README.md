<div align="center">

# Finora

**Finanças pessoais e de pequenos negócios com a precisão de um livro contábil: contas, cartões, contas a pagar, recorrências e relatórios, sobre um razão de partidas dobradas imutável.**

[![CI](https://github.com/tulliorbr/finora/actions/workflows/ci.yml/badge.svg)](https://github.com/tulliorbr/finora/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-strict-3178C6?logo=typescript&logoColor=white)
![GraphQL](https://img.shields.io/badge/GraphQL-Hot%20Chocolate%2016-E10098?logo=graphql&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![OpenTelemetry](https://img.shields.io/badge/OpenTelemetry-traces%20%C2%B7%20m%C3%A9tricas%20%C2%B7%20logs-425CC7?logo=opentelemetry&logoColor=white)

![Visão geral do Finora](docs/screenshots/04-visao-geral.png)

</div>

## Demonstração

Com o stack no ar (ver [Rodando localmente](#rodando-localmente)), crie o ambiente de demonstração e entre em **http://localhost:8088**:

```bash
node tools/demo/seed-demo.mjs
```

Conta principal: `ana.silva@finora.dev` (senha local: `Vitrine@Orcamento2026`). Convidados no mesmo workspace: `bruno.costa@finora.dev` (editor) e `carla.mendes@finora.dev` (leitora), senha `Convidado@Simulado2026`.

A seed usa só a API pública, então passa pelas mesmas regras da interface. Ela cria 24 meses de histórico pessoal em 8 contas (uma arquivada), um segundo workspace de PJ com notas fiscais e custos, recorrências, contas vencidas, um estorno, um cancelamento e duas importações de extrato (uma concluída e uma aguardando revisão).

> Todos os nomes, empresas, valores, fixtures e cargas de teste deste repositório são **simulados**.

## O que ele faz

| | |
|---|---|
| 📒 **Razão de partidas dobradas** | Cada movimentação gera lançamentos balanceados num livro *append-only*. Correções viram estorno ou ajuste, nunca edição silenciosa |
| 📅 **Contas a pagar e a receber** | Competência, vencimento e liquidação separados. Vencidas em destaque e saldo projetado até o fim do mês |
| 🔁 **Recorrências** | Aluguel, salário e assinaturas viram séries mensais, semanais ou anuais. As próximas ocorrências entram como previstas |
| 📥 **Importação de extratos** | CSV do banco com detecção de codificação e separador, mapeamento de colunas salvo por perfil, revisão de duplicadas antes de confirmar |
| 📊 **Relatórios** | Resultado mensal, despesas por categoria, fluxo de caixa e comparação entre períodos, em regime de caixa ou competência, com exportação CSV |
| 👥 **Workspaces compartilhados** | Família ou sócios com papéis de proprietário, administrador, editor e leitor, convites por link e dados isolados por workspace |
| 🔐 **Conta segura** | Senha forte com checklist ao vivo, sessão por cookie `__Host-`, CSRF, bloqueio por tentativas e limite de requisições |
| 🌗 **Interface acessível** | Controles próprios e acessíveis por teclado, modo escuro, layout para celular e WCAG 2.2 AA verificado no E2E |

## Telas

| Página inicial | Cadastro com senha forte |
|---|---|
| ![Página inicial](docs/screenshots/01-pagina-inicial.png) | ![Cadastro](docs/screenshots/03-cadastro.png) |
| **Movimentações com filtros** | **Nova movimentação** |
| ![Movimentações](docs/screenshots/05-movimentacoes.png) | ![Nova movimentação](docs/screenshots/08-nova-movimentacao.png) |
| **Estorno: correção sem apagar nada** | **Extrato com saldo linha a linha** |
| ![Detalhe com estorno](docs/screenshots/09-detalhe-movimentacao.png) | ![Extrato da conta](docs/screenshots/11-extrato-da-conta.png) |
| **Fluxo de caixa com projeção** | **Revisão de importação** |
| ![Fluxo de caixa](docs/screenshots/16-relatorio-fluxo-de-caixa.png) | ![Revisão de importação](docs/screenshots/19-revisao-da-importacao.png) |
| **Membros e papéis** | **Modo escuro** |
| ![Configurações](docs/screenshots/20-configuracoes-e-membros.png) | ![Modo escuro](docs/screenshots/23-modo-escuro-visao-geral.png) |

**No celular**: o menu lateral vira gaveta, e tabelas e filtros se reorganizam.

| Página inicial | Visão geral | Menu | Movimentações |
|---|---|---|---|
| ![Celular: página inicial](docs/screenshots/25-celular-pagina-inicial.png) | ![Celular: visão geral](docs/screenshots/26-celular-visao-geral.png) | ![Celular: menu](docs/screenshots/27-celular-menu.png) | ![Celular: movimentações](docs/screenshots/28-celular-movimentacoes.png) |

<details>
<summary>Todas as telas (28 capturas)</summary>

| | |
|---|---|
| **Login** ![Login](docs/screenshots/02-login.png) | **Filtro com lista suspensa** ![Filtro](docs/screenshots/06-filtro-lista.png) |
| **Calendário em pt-BR** ![Calendário](docs/screenshots/07-filtro-calendario.png) | **Contas** ![Contas](docs/screenshots/10-contas.png) |
| **Recorrências** ![Recorrências](docs/screenshots/12-recorrencias.png) | **Categorias** ![Categorias](docs/screenshots/13-categorias.png) |
| **Relatório: resultado** ![Resultado](docs/screenshots/14-relatorio-resultado.png) | **Relatório: por categoria** ![Por categoria](docs/screenshots/15-relatorio-por-categoria.png) |
| **Relatório: comparar períodos** ![Comparar](docs/screenshots/17-relatorio-comparar.png) | **Importações** ![Importações](docs/screenshots/18-importacoes.png) |
| **Troca de workspace** ![Workspaces](docs/screenshots/21-troca-de-workspace.png) | **Workspace PJ** ![PJ](docs/screenshots/22-workspace-pj.png) |
| **Relatórios no modo escuro** ![Modo escuro](docs/screenshots/24-modo-escuro-relatorios.png) | |

As capturas são geradas por script a partir do ambiente de demonstração: `cd frontend && npm run screenshots`.
</details>

## Destaques de engenharia

O difícil num sistema financeiro não é somar valores: é **garantir que cada centavo feche, mesmo com cliques duplos, concorrência, importações e correções feitas meses depois**. Foi aí que o projeto investiu.

- **Razão imutável, garantido no banco.** Toda movimentação gera lançamentos que somam zero, e triggers do PostgreSQL recusam lançamento desbalanceado, `UPDATE` ou `DELETE`. O saldo é a soma das partidas; `account_balances` é só uma projeção atualizada na mesma transação e reconciliada diariamente. ([ADR-0003](docs/adr/0003-razao-de-partidas-dobradas-imutavel-com-projecao-de-saldo-tr.md))
- **Dinheiro nunca é float.**
  - No backend, `decimal`/`numeric(19,4)`; no transporte e no frontend, string decimal com big.js.
  - Um teste de arquitetura (NetArchTest) e o ESLint barram `float`/`double`.
  - ([ADR-0004](docs/adr/0004-representacao-monetaria.md))
- **Idempotência e travas ordenadas.**
  - Toda mutação financeira leva um `idempotencyKey`, então um clique duplo ou uma retentativa de rede não duplica lançamentos.
  - As linhas são travadas sempre na mesma ordem, o que evita deadlock.
  - Os agregados usam versão otimista.
- **Três datas de negócio.** Competência, vencimento e liquidação são separadas, e "hoje" segue o fuso do workspace, não o do servidor. ([ADR-0005](docs/adr/0005-datas-de-negocio-e-fusos.md))
- **GraphQL onde ajuda, REST onde é melhor.** O domínio fica no GraphQL (Hot Chocolate), com limites de custo e de profundidade e tipos gerados para o frontend (Codegen). Autenticação, upload, CSV, webhooks e health ficam em REST. ([ADR-0006](docs/adr/0006-fronteira-graphql-x-rest.md))
- **Multi-tenant por workspace.** `workspace_id` em toda tabela de tenant, FKs compostas, filtro global no EF e checagem por recurso. Acesso entre workspaces responde `NOT_FOUND`. ([ADR-0008](docs/adr/0008-multi-tenancy-por-workspace.md))
- **Jobs sem infraestrutura extra.** Uma fila em tabela PostgreSQL com `FOR UPDATE SKIP LOCKED` processa importações, recorrências e reconciliação, com retentativa e backoff. ([ADR-0009](docs/adr/0009-jobs-assincronos-em-tabela-postgresql.md))
- **Segurança em camadas.**
  - Cookie `__Host-` HttpOnly, antiforgery, preflight obrigatório no GraphQL, bloqueio após tentativas e rate limiting.
  - Webhook do banco simulado assinado com HMAC-SHA256.
  - A API conecta com um usuário só de DML.
- **Observabilidade.** OpenTelemetry (traces, métricas e logs) da requisição até o banco, visível no Aspire Dashboard. ([docs/observability.md](docs/observability.md))

### Arquitetura

```mermaid
flowchart LR
  subgraph Browser["Navegador (React + TS)"]
    UI[Telas] --> AP[Apollo Client · tipos do Codegen]
  end
  AP -- "GraphQL + idempotencyKey" --> NG
  UI -- "REST: login, upload, CSV" --> NG
  NG[nginx · same-origin] --> API
  BANK[Banco simulado] -- "webhook HMAC" --> API
  subgraph Server["ASP.NET Core (.NET 10) · monólito modular"]
    API[Finora.Api · Hot Chocolate + Minimal APIs] --> APP[Finora.Application]
    APP --> DOM[Finora.Domain]
    APP --> INF[Finora.Infrastructure · EF Core]
    JOBS[Jobs: importação, recorrências, reconciliação] --> APP
  end
  INF --> DB[(PostgreSQL 17 · razão com triggers)]
  JOBS -. "SKIP LOCKED" .-> DB
  Server -. OTLP .-> OBS[Aspire Dashboard]
```

## Stack

| Camada | Tecnologias |
|---|---|
| Frontend | React 19, TypeScript (strict), Vite 8, Apollo Client 4, GraphQL Codegen, React Hook Form + Zod, Radix UI, react-day-picker, big.js |
| Backend | ASP.NET Core (.NET 10), Hot Chocolate 16 (GraphQL), Minimal APIs, ASP.NET Core Identity, EF Core 10 |
| Dados | PostgreSQL 17 (triggers de imutabilidade e balanceamento, `numeric(19,4)`, `SKIP LOCKED`) |
| Qualidade | xUnit + Testcontainers, FsCheck (property-based), NetArchTest, Vitest + Testing Library, Playwright + axe, k6 |
| Operação | Docker multi-stage, Docker Compose, GitHub Actions, OpenTelemetry + Aspire Dashboard |

## Rodando localmente

Requer Docker (com Compose). Para desenvolver: .NET SDK 10.0.4xx e Node 24.

```bash
docker compose up -d --build        # postgres, api, web, aspire-dashboard
node tools/demo/seed-demo.mjs       # (opcional) ambiente de demonstração
```

| Serviço | URL |
|---|---|
| App (nginx servindo o build + proxy same-origin) | http://localhost:8088 |
| API direta | http://localhost:5080 (`/graphql`, `/api/*`, `/health/ready`) |
| Aspire Dashboard (traces, métricas, logs) | http://localhost:18898 |
| PostgreSQL | `127.0.0.1:5442` (usuário dono `finora`; a API usa `finora_app`, só DML) |

O compose roda no ambiente **Local**, que libera HTTP sem TLS (`Security:AllowInsecureTransport`). Essa flag derruba a aplicação se for usada em Production.

<details>
<summary>Modo desenvolvimento (hot reload)</summary>

```bash
docker compose up -d postgres                       # só o banco
cd backend && dotnet run --project src/Finora.Api   # http://localhost:5080, migra ao iniciar
cd frontend && npm ci && npm run dev                # http://localhost:5173, proxy para a API
```

Mudou o schema GraphQL? Rode `UPDATE_SCHEMA_SNAPSHOT=1 dotnet test --project tests/Finora.Api.Tests -- --filter-method "*Schema_snapshot*"` no backend e depois `npm run codegen` no frontend. O CI verifica os dois.
</details>

<details>
<summary>Webhook do banco simulado</summary>

```bash
node tools/sandbox-bank/send-event.mjs --workspace=<workspaceId> --account=<accountId> --amount=-42.90 --description="Compra simulada"
```

Veja [`tools/sandbox-bank/README.md`](tools/sandbox-bank/README.md).
</details>

## Testes

| Suíte | Comando | Cobre |
|---|---|---|
| Domínio | `cd backend && dotnet test --project tests/Finora.Domain.Tests` | Regras de lançamento, datas de negócio, política de senha, propriedades com FsCheck (as partidas sempre batem com o efeito líquido; um estorno total zera os saldos) |
| Arquitetura | `cd backend && dotnet test --project tests/Finora.ArchitectureTests` | Dependências entre camadas e proibição de `float`/`double` em dinheiro |
| Integração + API | `cd backend && dotnet test` | PostgreSQL 17 real (Testcontainers): triggers do razão, idempotência sob concorrência, isolamento entre workspaces, importação, jobs, segurança de borda, snapshot do schema |
| Frontend | `cd frontend && npm run lint && npm run typecheck && npm test` | Formulários, controles, regras de senha, telas e acessibilidade (axe) |
| E2E | `FINORA_RATE_LIMIT_SCALE=20 docker compose up -d --build` e depois `cd frontend && npx playwright test` | Jornadas completas contra o stack do compose, responsivo e WCAG 2.2 AA |
| Carga | ver [docs/performance.md](docs/performance.md) | Cenário de referência com k6 e 1 vCPU por serviço |

Os testes referenciam critérios de aceite com `[Trait("AC", "AC-xxx-yy")]` ou com o ID no nome.

## Como foi construído

Com **Spec-Driven Development**: cada comportamento nasce numa spec com critérios de aceite, vira tarefa no plano, código e teste.

- [`specs/`](specs/README.md): 20 specs (SPEC-000..019): descoberta, requisitos funcionais e não funcionais, domínio, razão, importação, relatórios, segurança e implantação.
- [`docs/adr/`](docs/adr): 13 decisões de arquitetura, com alternativas e consequências.
- [`specs/plan.md`](specs/plan.md): plano incremental por marcos (M0–M13).
- [`specs/traceability.md`](specs/traceability.md): matriz requisito → critério de aceite → tarefa → implementação → teste.
- [`docs/execution-log.md`](docs/execution-log.md): registro honesto da execução, com desvios em relação às specs, bugs encontrados e limitações.
- Relatórios de [desempenho](docs/performance.md), [segurança](docs/security-review.md) e [observabilidade](docs/observability.md).

## Implantação

API no Fly.io, PostgreSQL no Neon e frontend no Cloudflare Pages com proxy same-origin, todos em planos gratuitos. A configuração está em [`deploy/`](deploy/) e os workflows em `.github/workflows/`: `ci.yml` em push/PR e `deploy.yml` manual, com aprovação. **Nenhum deploy real foi executado**, porque isso depende das contas do responsável. O passo a passo, os custos e os limites estão em **[docs/deployment.md](docs/deployment.md)**.

## Limitações conhecidas

Detalhes em [`docs/execution-log.md`](docs/execution-log.md). As principais:
- *trusted documents* do GraphQL ([ADR-0010](docs/adr/0010-trusted-documents-em-producao.md)) ainda não implementados;
- `dashboardSummary` no limite da meta sob carga mista com 1 vCPU;
- exclusão de conta de usuário prevista para a R2;
- erros de validação de documento do Hot Chocolate 16 sem código mapeado.

## Licença

Distribuído sob a licença [MIT](LICENSE).
