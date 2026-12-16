# Registro de execução

Execução autônoma das fases E–I (M0–M13), autorizada em 2026-12-15 ("rodar tudo que estiver disponível e planejado; validação ao final"). Cada desvio da spec ou do plano está registrado abaixo, com motivo e impacto. As decisões de produto ficam nas specs; este arquivo registra **o que foi feito diferente** e **o que ficou de fora**.

## 1. Linha do tempo (commits locais, sem push)

| Commit | Milestones | Conteúdo |
|---|---|---|
| `5b56440` | Fases A–D, M0–M1 | specs, ADRs, domínio financeiro com testes |
| `5781408` | M2 | aplicação, EF Core, ledger transacional (triggers, travas, idempotência, auditoria, reconciliação) |
| `3c3fb2c` | M4–M7 (consultas) | extrato com saldo corrido, keyset, relatórios RPT-01..12 |
| `86844ea` | M3–M7 (API) | GraphQL HC16, auth por cookie, exportação CSV, limites |
| `30dd5f0` | M8 | importação CSV com fila de jobs, deduplicação, webhook sandbox |
| `c1e3331` | M9–M10 | frontend |
| `bef7c3a` | M11 | E2E Playwright + Compose |
| `6eaec89` | M12 | desempenho, observabilidade, segurança |
| `1ccc41f` | M13 | README, deploy, CI, rastreabilidade |
| `6963580` | pós-entrega | conta de demonstração (`tools/demo/seed-demo.mjs`) |
| `b85f883` | pós-entrega | ajustes de vitrine vistos na revisão visual |
| `9bf9e1d` | pós-entrega | novo visual, página inicial pública, controles próprios (ADR-0013) e senha forte (D-17) |
| (este) | pós-entrega | ambiente de vitrine (2 workspaces, 24 meses, membros, importações) e capturas em `docs/screenshots/` |

## 2. Desvios da spec/plano

| # | Onde | Spec dizia | Foi feito | Motivo / impacto |
|---|---|---|---|---|
| D-01 | SPEC-012 paginação | cursor opaco sobre a ordenação | keyset com coluna sombra `seq` (bigint identity) como desempate | estabilidade sob inserções concorrentes (teste `Keyset_pagination_is_stable…`); o cursor continua opaco |
| D-02 | SPEC-012 identificação | interface Relay `Node` / IDs globais | IDs UUID simples, sem `node(id:)` | menos complexidade; o cliente não precisa de refetch genérico. Mudança compatível no futuro |
| D-03 | NFR-SEC-04 / ADR-0010 | apenas *trusted documents* em produção | **não implementado** | sem persisted operations no build do front nem store no servidor. Mitigação: profundidade, custo, página e corpo limitados, introspecção desligada. **Risco residual** registrado na revisão de segurança |
| D-04 | NFR-SEC (senhas) | rejeitar senhas comuns | lista local pequena | sem serviço externo (HIBP) por privacidade e custo |
| D-05 | SPEC-012 §5 | erros de profundidade/custo com códigos `MAX_DEPTH`/`COST_EXCEEDED` | erros de **validação de documento** do HC16 não passam pelo `IErrorFilter`: saem sem código mapeado e sem `extensions.traceId` (trazem `allowedExecutionDepth` etc.) | limitação do HC16. O trace vai no cabeçalho `Finora-Trace-Id`; erros de execução (página, domínio, internos) têm código e `traceId` |
| D-06 | SPEC-015 fluxo de caixa | — (ambíguo) | lançamento de abertura conta como entrada no fluxo de caixa do período em que ocorre | o saldo de abertura reconcilia com o extrato; o resultado (receita − despesa) não o inclui (AC-007-01) |
| D-07 | SPEC-016 cadastro | — | `POST /register` devolve **202 genérico** mesmo para e-mail existente | evita enumeração de usuários |
| D-08 | SPEC-019 ambientes | só Local/CI/Produção | ambiente "Local" do compose aceita HTTP (`Security:AllowInsecureTransport`, cookies sem `__Host-`) | o compose é servido em http://localhost. A flag derruba a aplicação em Production |
| D-09 | SPEC-016 convites | aceitar convite após cadastro | o cadastro iniciado a partir do link de convite **não preserva** o convite: o usuário precisa abrir o link de novo depois de logado | simplificação de UI; registrada como limitação |
| D-10 | SPEC-015 exportação | streaming até 100 mil linhas | primeiro bufferizado (50 mil); **corrigido** no M12 para streaming de 100 mil com pré-contagem e 422 antes do primeiro byte | — |
| D-11 | NFR-OBS-06 | tag com o nome da operação GraphQL em `http.server.request.duration` | nome da operação no **span** (HC `IncludeOperationNameInSpanName`), não na métrica HTTP | o nome vem do corpo (cardinalidade controlada pelo cliente) e marcá-lo exigiria internals do HC16 |
| D-12 | Plano M0 (T-005) | CI no M0 | `ci.yml` escrito no M13 | as suítes rodaram localmente em todos os milestones; o workflow nunca rodou num runner real (sem push) |
| D-13 | SPEC-019 papéis | `finora_migrator` + `finora_app` | compose: dono `finora` (migrations) + `finora_app` (runtime). Produção: `finora_migrator` + `finora_app` (`docs/deployment.md`) | os papéis só foram separados no M12, após a revisão de segurança |
| D-14 | SPEC-014 confirmação | 1 transação de banco | continua sendo 1 transação, mas a gravação é feita em blocos de 5.000 (`SaveChanges` + limpeza do tracker) | 20 mil linhas estouravam 512 MB. A atomicidade é mantida e testada com falha após um bloco já gravado |
| D-15 | Saldo numa data | Σ postings ≤ data | `BalanceReader`: projeção − Σ(postings > data) para datas de até 400 dias; soma direta para datas antigas | desempenho (NFR-PERF-03/05). Equivalência testada (`BalanceReaderTests`) |
| D-17 | BR-016-01 | senha sem regras de composição (NIST 800-63B) | maiúscula, minúscula, número e símbolo obrigatórios, confirmação no cadastro e checklist ao vivo | decisão do responsável após a entrega (2026-12-16). O comprimento mínimo de 12 e a lista de senhas comuns continuam valendo |
| D-16 | NFR-SEC-03 | auth 10 req/min por IP | o limite estrito vale para `register`/`login`; `me`, `antiforgery` e `logout` usam o limite geral | antes, recarregar o SPA consumia o limite de login (achado do M12) |

## 3. Bugs encontrados nas fases de teste e qualidade (e corrigidos)

| Fase | Bug | Como foi achado |
|---|---|---|
| M8 | `min(uuid)` inexistente no Postgres (job de manutenção) | teste de integração |
| M10 | fragmentos `... on Error` descartados pelo Apollo (faltava `possibleTypes`) | teste de componente |
| M11 | antiforgery com `Secure` em HTTP derrubava o compose (500) | E2E |
| M11 | ajuste após estorno parcial era oferecido na UI (proibido pela BR-010-20) | E2E AC-001-05 |
| M12 | export acima do limite cortava a conexão em vez de 422 (BOM gravado no dispose do writer) | medição de NFR-PERF-07 |
| M12 | importação de 20 mil linhas: `OutOfMemoryException` com 512 MB | medição de NFR-PERF-06 |
| M12 | query `workspace` sempre `WORKSPACE_REQUIRED`, deixando a **página Configurações quebrada** (`[Service]` em resolver de query fora do escopo da requisição, no HC16) | teste novo de AC-016-01 |
| M12 | rate limit de login contava `/me` e `/antiforgery` | teste novo de AC-016-09 |
| M12 | corpo GraphQL sem o limite de 256 KB; HSTS ausente; API usando superusuário do banco | revisão de segurança |
| M13 | edição `THIS_AND_FUTURE` de série recriava ocorrências já cobertas por ocorrências preservadas (liquidadas/exceções) da série original, gerando duas obrigações no mesmo mês | teste novo de AC-009-13 (`AcceptanceGapTests`) |
| M13 | OpenAPI (`/openapi/v1.json`, SPEC-013) referenciado mas nunca exposto | auditoria de rastreabilidade |
| pós-entrega | filtro De/Até de Movimentações usava a data de **liquidação**, escondendo todas as previstas, embora a lista mostre e ordene por liquidação-ou-vencimento. Novo `dateField: DATE` (mesma expressão do índice da lista), usado pela tela e pelo export | revisão visual com a conta de demonstração |
| pós-entrega | lista de Movimentações abria em ocorrências recorrentes 12 meses à frente; agora abre até o fim do mês seguinte, com o limite visível e um atalho para ver o resto | revisão visual |
| pós-entrega | totais de receitas/despesas e valores de transferência em verde (cor de "entrada"); magnitudes agora ficam neutras (`<Money neutral>`) | revisão visual |
| pós-entrega | cards "Saídas" do extrato da conta e da revisão de importação mostravam a saída como "▲ +R$" em verde: a API devolve magnitudes positivas e a tela as tratava como valor com sinal (o mock do teste usava saída negativa e escondia o erro). Agora neutros | capturas de tela com o ambiente de vitrine |
| pós-entrega | campo de arquivo da importação ainda era o nativo ("Choose File", em inglês); virou área própria de clique/arrastar | capturas de tela |

## 4. Limitações conhecidas (não corrigidas)

1. **Desempenho:** `dashboardSummary` oscilou entre 406 e 898 ms de p95 sob carga mista com 1 vCPU (meta 800 ms) e passou em 2 de 3 execuções. Uma categoria "quente" serializa escritas (BR-011-61). LCP (NFR-PERF-10) não foi medido. Ver `docs/performance.md`.
2. **Segurança:** sem *trusted documents* (D-03); CSP com `style-src 'unsafe-inline'`; exclusão de conta de usuário prevista para R2 (LGPD, NFR-SEC-12); revisão feita pelo próprio implementador.
3. **Escala:** uma réplica (rate limit em memória).
4. **Testes:** 122 de 132 critérios de aceite com teste automatizado verde. Os demais estão marcados em `specs/traceability.md`: Parcial (AC-003-01, AC-007-07, AC-011-05), Manual (AC-003-04, AC-015-12, AC-017-01) e Sem teste (AC-007-12, AC-012-06, AC-015-08, **AC-008-08**).
5. **Funcionalidade ausente:** AC-008-08 pressupõe mudar o `kind` de uma categoria (e recusar se houver movimentações), mas `updateCategory` não aceita `kind`. O código `CATEGORY_KIND_CHANGE_NOT_ALLOWED` existe e nunca é lançado. Hoje a troca de natureza é impossível em qualquer caso; a regra de recusa é cumprida de forma trivial, mas a funcionalidade não existe.
6. A correção de AC-009-13 mapeia as ocorrências pelo índice; não há teste do caso em que a edição também muda a data-âncora da série.
7. **Deploy:** nunca executado; CI nunca rodou num runner real.
