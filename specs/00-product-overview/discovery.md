# SPEC-000 — Discovery do Produto Finora

| Campo | Valor |
|---|---|
| ID | SPEC-000 |
| Fase | A — Discovery |
| Status | **Aprovada** (2026-12-15) |
| Data | 2026-12-15 |
| Dependências | nenhuma |

## 1. Estado inicial do repositório

Inspeção realizada em 2026-12-15:

- Diretório `finora/` **vazio**, **sem repositório git** inicializado.
- Nenhum código, configuração, decisão ou dependência pré-existente.
- Toolchain local disponível: .NET SDK 8.0 / 9.0 / **10.0.401**, Node **24.16**, Docker **29.6** + Compose **v5.3**, GitHub CLI 2.102.

Conclusão: projeto greenfield. Todas as decisões abaixo são propostas novas.

## 2. Visão do produto

Finora é uma aplicação de gestão financeira para **pessoas físicas e pequenas organizações** (família, MEI, pequena associação), que permite registrar contas, categorias, receitas, despesas, transferências, agendamentos e recorrências, e obter relatórios confiáveis de saldo, resultado e fluxo de caixa.

Diferencial técnico (objetivo de portfólio/demonstração):

1. Modelagem financeira consistente baseada em **razão (ledger) de partidas dobradas imutável**.
2. API **GraphQL** bem projetada (Relay, cost analysis, erros tipados, trusted documents) com **REST** nas fronteiras onde é mais adequado.
3. Integridade transacional, idempotência e controle de concorrência **verificados por testes** contra PostgreSQL real.
4. Segurança por organização, observabilidade com OpenTelemetry e custos de operação próximos de zero.

### Não-objetivos (primeiro release)

- Não é um sistema contábil formal (sem plano de contas oficial, SPED, NF-e, conciliação fiscal).
- Sem integração real com bancos/Open Finance pagos (somente adaptadores e fixtures simuladas).
- Sem investimentos com marcação a mercado, câmbio automático ou cotações.
- Sem app mobile nativo (web responsiva apenas).

## 3. Personas

| ID | Persona | Contexto | Necessidades-chave |
|---|---|---|---|
| P1 | **Ana — pessoa física organizada** | 3 contas (corrente, poupança, carteira), cartão de crédito, salário mensal | Saber quanto tem hoje, quanto terá no fim do mês, onde gasta |
| P2 | **Carlos — gestor de pequena organização** (MEI / associação) | Conta PJ, caixa físico, despesas recorrentes, sócio/tesoureiro | Separar contas, ver resultado mensal, exportar CSV para o contador, dar acesso de leitura a outra pessoa |
| P3 | **Beatriz — membro somente leitura** (contador, cônjuge) | Convidada para um espaço | Consultar relatórios e extratos sem poder alterar |
| P4 | **Administrador técnico / avaliador** | Avalia o projeto como portfólio | Rodar tudo localmente com um comando, ver testes, traces e ADRs |

## 4. Fluxos principais (alto nível)

| ID | Fluxo | Persona |
|---|---|---|
| F01 | Cadastro → criação automática do espaço pessoal → onboarding (primeira conta com saldo inicial) | P1, P2 |
| F02 | Criar/editar/arquivar conta; consultar saldo e extrato | P1, P2 |
| F03 | Registrar despesa/receita **efetivada** (já paga/recebida) | P1, P2 |
| F04 | Registrar despesa/receita **prevista** (agendada) e depois **liquidar** (baixa), com data e valor de liquidação | P1, P2 |
| F05 | Criar **recorrência** (ex.: aluguel todo dia 5) e editar "somente esta / esta e futuras / todas" | P1, P2 |
| F06 | **Transferir** entre contas próprias (atômico) | P1, P2 |
| F07 | **Estornar** movimentação efetivada (total ou parcial) preservando histórico | P1, P2 |
| F08 | Corrigir movimentação efetivada (valor/conta/data) via **ajuste compensatório** | P1, P2 |
| F09 | Gerenciar categorias (hierarquia de 2 níveis) e arquivar | P1, P2 |
| F10 | Dashboard: saldo atual e projetado, resultado do mês, despesas por categoria | todos |
| F11 | Relatórios por período com filtros + comparação de períodos + exportação CSV | todos |
| F12 | Importar extrato CSV → mapear colunas → pré-visualizar → detectar duplicidades → confirmar | P1, P2 |
| F13 | Convidar membro para o espaço com papel (Owner/Admin/Editor/Viewer) | P2 |

## 5. Escopo proposto por release

### MVP (R1) — proposto

- Autenticação (e-mail + senha), perfil, espaço financeiro (workspace) pessoal criado no cadastro.
- Multiusuário com papéis e convite por link (ver Q1).
- Contas: tipos `CHECKING`, `SAVINGS`, `CASH`, `CREDIT_CARD` (passivo, sem ciclo de fatura), `INVESTMENT` (manual), `OTHER`; saldo inicial; arquivar/reativar.
- **Moeda única por workspace (BRL)**, com o modelo já carregando código de moeda (ver Q2).
- Categorias de receita/despesa, personalizadas, hierarquia de no máximo 2 níveis, arquivar.
- Movimentações: receita, despesa, transferência; estados previsto/efetivado/cancelado/estornado; liquidação; estorno total e parcial; ajuste compensatório.
- Recorrências com geração de ocorrências previstas em horizonte móvel.
- Dashboard e relatórios definidos com fórmulas (SPEC-015), exportação CSV.
- Importação CSV com pré-visualização e detecção de duplicidade.
- Webhook de provedor **simulado** (sandbox) com assinatura HMAC e idempotência.

### Pós-MVP (R2+) — candidatos

- Parcelamentos (compras parceladas) — ver Q6.
- Fatura de cartão de crédito (fechamento/vencimento/pagamento da fatura).
- Multimoeda com taxas de câmbio.
- Orçamentos (budgets) por categoria.
- Anexos (comprovantes).
- Postgres Row-Level Security como defesa em profundidade.
- Fechamento de período (lock contábil de meses encerrados).

## 6. Linguagem ubíqua (glossário inicial)

| Termo (pt-BR) | Termo no código | Definição |
|---|---|---|
| Espaço financeiro | `Workspace` | Unidade de isolamento de dados (tenant). Todo dado financeiro pertence a exatamente um workspace. |
| Membro | `Membership` | Vínculo usuário ↔ workspace com um papel. |
| Conta | `FinancialAccount` | Onde o dinheiro está (banco, carteira, cartão). Mapeia 1:1 para uma conta do razão de natureza Ativo ou Passivo. |
| Categoria | `Category` | Classificação de receita ou despesa. Mapeia 1:1 para uma conta do razão de natureza Receita ou Despesa. |
| Conta do razão | `LedgerAccount` | Conta contábil interna (Ativo, Passivo, Patrimônio, Receita, Despesa). Não exposta diretamente na UI. |
| Movimentação | `Transaction` | Intenção de negócio do usuário (receita, despesa, transferência), com ciclo de vida. |
| Lançamento | `JournalEntry` | Registro **imutável** do efeito financeiro de um evento, composto de partidas que somam zero. |
| Partida | `Posting` | Linha de um lançamento: conta do razão + valor com sinal. |
| Liquidação / baixa | `Settlement` | Ato de efetivar uma movimentação prevista; gera o lançamento. |
| Estorno | `Reversal` | Lançamento compensatório (total ou parcial) que anula efeito de um lançamento anterior. |
| Ajuste | `Adjustment` | Correção de movimentação efetivada = estorno + novo lançamento, atômicos. |
| Data de competência | `competenceDate` | Data a que o fato econômico se refere (ex.: conta de luz de novembro). |
| Data de vencimento | `dueDate` | Data limite para pagamento/recebimento. Só faz sentido para previstas. |
| Data de liquidação | `settlementDate` | Data em que o dinheiro efetivamente entrou/saiu da conta. Define o regime de caixa. |
| Série recorrente | `RecurringSeries` | Regra que gera ocorrências previstas. |

## 7. Premissas (a validar)

| ID | Premissa |
|---|---|
| A01 | Volume por workspace no R1: até ~50 contas, ~500 categorias, ~100 mil movimentações, ~20 membros. |
| A02 | Moeda única BRL por workspace no R1; valores com 2 casas decimais. |
| A03 | Locale pt-BR e fuso padrão `America/Sao_Paulo`, configurável por workspace. |
| A04 | Uma única instância de backend no R1 (permite rate limiting e jobs em memória/tabela sem Redis). |
| A05 | Deploy de custo zero ou quase zero; aceitável cold start de alguns segundos em demo. |
| A06 | Repositório no GitHub; CI em GitHub Actions. |
| A07 | Sem envio de e-mail no R1: convites por link copiável; recuperação de senha via token exibido apenas em ambiente de desenvolvimento (ou provedor de e-mail gratuito a decidir). |
| A08 | Interface somente em pt-BR no R1, preparada para i18n. |
| A09 | Previstas (agendadas) **não** afetam o razão; aparecem apenas em projeções. |
| A10 | Nenhum registro financeiro é excluído fisicamente; cancelamento e arquivamento são lógicos. |

## 8. Riscos

| ID | Risco | Prob. | Impacto | Mitigação |
|---|---|---|---|---|
| R01 | Partidas dobradas aumentam complexidade e vazam para a UX | M | A | Ledger interno escondido atrás de `Transaction`; UI fala apenas em contas/categorias. |
| R02 | Imprecisão monetária (float em JS, serialização JSON) | A | A | Escalar `Decimal` serializado como **string**; proibição de `number` para dinheiro no front (lint + testes); `decimal` em C#; `numeric` no Postgres. |
| R03 | Bugs de fuso/data (virada de dia, fim de mês, DST histórico) | A | M | Datas de negócio como `date` sem hora; instantes em UTC; "hoje" calculado no fuso do workspace; testes com relógio injetável. |
| R04 | Divergência entre saldo armazenado e razão | M | A | Saldo é projeção atualizada na **mesma transação** dos lançamentos; job e teste de reconciliação; invariantes no banco. |
| R05 | Concorrência: lost update, deadlock em transferências | M | A | Concorrência otimista por versão; incremento atômico de saldo; travas em ordem determinística; testes concorrentes. |
| R06 | Recorrência: edição "esta e futuras", meses com 29–31 dias | A | M | Regras explícitas (SPEC-009), property-based tests de geração. |
| R07 | IDOR / vazamento entre workspaces | M | A | Filtro global por workspace + autorização por recurso + testes negativos sistemáticos. |
| R08 | Abuso de GraphQL (queries profundas/caras) | M | M | Cost analysis, profundidade, limites de página, trusted documents em produção. |
| R09 | Relatórios lentos (SUM sobre partidas) | M | M | Índices compostos; agregados mensais materializados somente se medições exigirem. |
| R10 | CSV brasileiro (`;`, vírgula decimal, Latin-1/UTF-8 BOM, datas dd/MM/yyyy) | A | M | Detecção de encoding/separador, mapeamento explícito, fixtures reais simuladas. |
| R11 | Limites de planos gratuitos (sleep, storage, expiração de banco) | A | M | Documentar em SPEC-019; escolher provedor de banco sem expiração. |
| R12 | Breaking changes em Hot Chocolate / .NET entre majors | M | M | Fixar versões; snapshot do schema; ADR de versão. |
| R13 | Escopo grande para entregas incrementais | A | A | Milestones verticais pequenos; MVP congelado após Fase B. |
| R14 | Testcontainers lentos/instáveis em Windows e CI | M | M | Container compartilhado por coleção, Respawn para limpeza, CI Linux. |

## 9. Dúvidas bloqueantes — RESOLVIDAS

> **Decisão (2026-12-15):** todas as recomendações abaixo (Q1–Q12) e os itens não bloqueantes foram **aprovados** pelo responsável do produto. Mudanças futuras serão registradas como revisão desta spec e, quando arquiteturais, em ADR.

| ID | Pergunta | Opções | Recomendação |
|---|---|---|---|
| **Q1** | Multiusuário no R1? | (a) só pessoal; (b) workspace com membros e papéis | **(b)** — isolamento por workspace desde o início é mais barato do que migrar depois. Papéis: Owner, Admin, Editor, Viewer. Convite por link. |
| **Q2** | Moedas | (a) BRL fixo; (b) uma moeda por workspace; (c) multimoeda por conta | **(b)** com BRL padrão; multimoeda fica para R2. Transferência entre moedas diferentes proibida no R1. |
| **Q3** | Estratégia do razão | (a) movimentações simples + saldo; (b) partidas dobradas com categorias como contas de resultado; (c) ledger só para transferências | **(b)** — ver `04-architecture/initial-architecture.md` §4. |
| **Q4** | Previstas afetam saldo? | (a) não, só projeção; (b) sim, com flag | **(a)** — saldo atual = só efetivadas; saldo projetado = efetivadas + previstas em aberto até a data. |
| **Q5** | Regime padrão dos relatórios | caixa (liquidação) / competência | **Caixa por padrão**, com alternância para competência em resultado e distribuição por categoria. |
| **Q6** | Parcelamentos e cartão de crédito | (a) cartão como passivo simples, sem parcelas; (b) parcelas no R1; (c) fatura completa | **(a)** no R1; parcelas no R2; fatura no R3. |
| **Q7** | Estorno parcial | permitido? Também para transferências? | **Sim para receita/despesa; somente total para transferências.** Soma de estornos ≤ valor original. |
| **Q8** | Autenticação | (a) ASP.NET Core Identity próprio; (b) IdP externo (Auth0, Entra, Keycloak) | **(a)** com cookie HttpOnly `SameSite` e API/front no mesmo site; sem dependência paga. |
| **Q9** | Destino de deploy | ex.: front em Cloudflare Pages; API em Fly.io/Render/Azure Container Apps; Postgres em Neon/Supabase | Proposta: **Cloudflare Pages + Azure Container Apps (ou Fly.io) + Neon**. Confirme preferência/conta disponível. |
| **Q10** | Repositório | público ou privado? nome da org/usuário GitHub? | Público (portfólio), se não houver restrição. |
| **Q11** | Exclusão de movimentações | (a) nunca excluir; (b) excluir prevista nunca liquidada | **(a)** — previstas são **canceladas** (lógico); efetivadas são **estornadas**. |
| **Q12** | Versões | .NET 10 LTS + Hot Chocolate (última estável) + EF Core 10 + PostgreSQL 17 | **Aceitar**, versões exatas fixadas em ADR na Fase E. |

Não bloqueantes (adotarei a recomendação salvo objeção): hierarquia de categorias com 2 níveis; biblioteca de UI acessível (Radix/shadcn); gráficos com Recharts; e-mail fora do R1.

## 10. Requisitos de alto nível (semente para a Fase B)

> Substituído pelo catálogo definitivo em `specs/02-functional-requirements/spec.md` (SPEC-002), que refinou e renumerou os IDs. Tabela mantida apenas como histórico.

| ID | Requisito | Spec destino |
|---|---|---|
| FR-IAM-01 | Cadastro, login, logout, perfil | SPEC-016 |
| FR-IAM-02 | Workspace, membros, papéis, convites | SPEC-016 |
| FR-ACC-01 | CRUD de contas com tipo e saldo inicial | SPEC-007 |
| FR-ACC-02 | Arquivar/reativar conta | SPEC-007 |
| FR-ACC-03 | Saldo atual, projetado e extrato por conta | SPEC-007 / SPEC-015 |
| FR-CAT-01 | Categorias de receita/despesa, hierarquia 2 níveis, arquivar | SPEC-008 |
| FR-TRX-01 | Receita e despesa (prevista/efetivada) | SPEC-009 |
| FR-TRX-02 | Liquidação | SPEC-009 |
| FR-TRX-03 | Cancelamento de prevista | SPEC-009 |
| FR-TRX-04 | Recorrências | SPEC-009 |
| FR-TRF-01 | Transferência atômica | SPEC-010 |
| FR-REV-01 | Estorno total/parcial | SPEC-010 |
| FR-REV-02 | Ajuste compensatório de efetivadas | SPEC-010 |
| FR-RPT-01..07 | Indicadores de dashboard e relatórios | SPEC-015 |
| FR-EXP-01 | Exportação CSV | SPEC-015 / SPEC-013 |
| FR-IMP-01..04 | Importação CSV, mapeamento, pré-visualização, duplicidade | SPEC-014 |
| FR-INT-01 | Webhook de provedor simulado | SPEC-013 |
| NFR-FIN-01..n | Invariantes financeiras | SPEC-011 |
| NFR-SEC-01..n | Segurança/isolamento | SPEC-016 |
| NFR-OBS-01..n | Observabilidade | SPEC-017 |
| NFR-PERF-01..n | Desempenho (p95, limites) | SPEC-003 |
