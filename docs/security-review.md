# Revisão de segurança — T-122 (M12)

Escopo: SPEC-016 (NFR-SEC-01..12, AC-016-01..11) contra o código em `backend/`, `frontend/` e `docker-compose.yml`. A revisão foi feita pelo próprio implementador. **Não substitui** um pentest nem uma revisão independente.

Legenda: ✅ atendido e testado · ⚠️ atendido com ressalva · ❌ não atendido (desvio registrado)

## 1. Requisitos

| ID | Situação | Evidência / observação |
|---|---|---|
| NFR-SEC-01 HTTPS + HSTS | ✅ (corrigido nesta revisão) | Cookies `__Host-finora` com `Secure=Always` fora do ambiente Local. **Achado:** a API não emitia HSTS. Agora `UseHsts` (365 dias, includeSubDomains) roda fora de Development/Local. O TLS termina no proxy (`docs/deployment.md`) e `X-Forwarded-Proto` vem de redes confiáveis (`ForwardedHeaders:KnownNetworks`). O transporte inseguro só é aceito com `Security:AllowInsecureTransport`, que **derruba a aplicação** se for usado em Production. |
| NFR-SEC-02 Headers | ✅ | `frontend/nginx.conf`: CSP `default-src 'self'` (sem `unsafe-eval`; `style-src 'unsafe-inline'` por causa de estilos inline do React), `frame-ancestors 'none'`, `X-Frame-Options DENY`, `nosniff`, `Referrer-Policy no-referrer`. A API também envia headers (`SecurityHeadersMiddleware`). |
| NFR-SEC-03 Rate limiting | ✅ (corrigido nesta revisão) | `RateLimits` (login por IP e por e-mail, API por usuário, upload, webhooks), com 429 e `Retry-After`. **Achado:** o limite estrito de 10/min por IP valia para todo o `/api/auth`, inclusive `GET /me` e `GET /antiforgery`, chamados a cada carregamento do SPA. Vários usuários atrás de um mesmo NAT, ou um usuário recarregando páginas, levariam 429 sem tentar login nenhum. Agora o limite estrito vale só para `register`/`login`, e o restante usa o limite geral. AC-016-09 testado com os limites reais (`RateLimits:Scale=1`). A escala é configurável **apenas** para E2E e carga. |
| NFR-SEC-04 Limites GraphQL | ⚠️ (corrigido em parte) | Profundidade 10, custo 5.000, página máxima 100, introspecção desligada fora de Development (AC-016-10 testado: rejeição antes da execução, sem `data`). Observação: no Hot Chocolate 16, erros de validação do documento (profundidade, campo inexistente) **não passam pelo `IErrorFilter`**, então saem sem o código mapeado (`MAX_DEPTH`) e sem `extensions.traceId`. Eles trazem `allowedExecutionDepth` e a resposta traz o cabeçalho `Finora-Trace-Id`. **Achado:** o corpo de 256 KB não era aplicado (só o limite global de 10 MB do Kestrel, que existe para uploads). Agora há 413 por `Content-Length` e limite de leitura para corpos chunked (teste `Graphql_body_over_256_kb_is_rejected`). **Desvio mantido:** *trusted documents* não implementados (ver execution-log). |
| NFR-SEC-05 Validação | ✅ | Validação de domínio (`ValidationException` com `field`), escalares `Decimal`/`LocalDate`/`UUID` estritos, limites de texto. Property tests no domínio. |
| NFR-SEC-06 Segredos | ⚠️ | Nenhum segredo real no repositório. O segredo do webhook e as senhas do compose são **valores locais de desenvolvimento**, marcados como tal. A varredura de segredos no CI está planejada no workflow do M13 (gitleaks), sem execução remota. |
| NFR-SEC-07 Logs sem dados sensíveis | ✅ (teste criado nesta revisão) | **Achado:** o AC-016-11 não tinha teste. Agora `LogScanTests` captura **todas** as linhas de log do host (mensagem, estado, escopos e exceções) durante login com falha e com sucesso, mutation financeira, erro de domínio, importação (job) e exportação, e procura senha, senha errada, e-mail, cookies, descrição e valor (nos formatos `4321.87` e `4321,87`). Resultado: nenhuma ocorrência. O log de SQL lento (novo) registra só o texto parametrizado; o EF roda sem `EnableSensitiveDataLogging`. |
| NFR-SEC-08 Dependências | ✅ | `dotnet list package --vulnerable --include-transitive`: nenhum pacote vulnerável. `npm audit`: havia 3 alertas moderados (minimatch 10.2.6 via `graphql-config`, só em dev), resolvidos com `overrides` para minimatch ^11.0.8; codegen verificado. Resultado atual: 0. |
| NFR-SEC-09 Papel sem DDL | ✅ no compose (corrigido nesta revisão) | **Achado:** a API usava o superusuário. Agora `tools/postgres/02-app-role.sql` cria `finora_app` só com DML, e a API conecta com ele. As migrations usam `ConnectionStrings:FinoraMigrations` (papel dono). Verificado: `create table` falha com "permission denied for schema public" e `drop table postings` com "must be owner". O E2E passa 10/10 com o papel restrito. |
| NFR-SEC-10 Webhooks | ✅ | HMAC-SHA256 com `CryptographicOperations.FixedTimeEquals`, tolerância de 5 min, idempotência por id do evento e por `externalId` (teste `Webhook_validates_signature_timestamp_and_is_idempotent`). |
| NFR-SEC-11 Upload | ✅ | 5 MB verificados antes da leitura completa (413, AC-013-03), conteúdo só passa pelo parser CSV, neutralização de fórmulas no export (`'=`). |
| NFR-SEC-12 LGPD | ⚠️ | Dados pessoais mínimos (nome e e-mail). A exclusão de conta é R2, limitação documentada na spec. |

## 2. Critérios de aceite

| AC | Teste |
|---|---|
| AC-016-01 | `SecurityApiTests.Registration_creates_personal_workspace_owner_membership_and_default_categories` (**novo**) |
| AC-016-02 | `GraphQLApiTests.Login_failures_are_generic_and_lock_out_after_five_attempts` |
| AC-016-03 | `LedgerIntegrationTests.Resources_of_another_workspace_are_not_found`, `ImportTests.AC_014_10_…` |
| AC-016-04 | `LedgerIntegrationTests.Viewer_cannot_write_and_editor_cannot_manage_accounts` |
| AC-016-05 | `SecurityApiTests.Admin_cannot_promote_to_owner_and_last_owner_cannot_leave` (**novo**) |
| AC-016-06 | `SecurityApiTests.Invitation_cannot_be_used_twice` (**novo**; expiração coberta só pelo domínio, sem teste HTTP) |
| AC-016-07 | `SecurityApiTests.Removed_member_loses_access_on_the_next_request` (**novo**) |
| AC-016-08 | `GraphQLApiTests.Other_workspace_header_is_not_found_and_missing_header_requires_workspace` (trait corrigido: estava marcado como AC-016-07) |
| AC-016-09 | `SecurityApiTests.Eleventh_login_from_the_same_ip_in_a_minute_is_429` (**novo**) |
| AC-016-10 | `SecurityApiTests.Depth_and_cost_limits_reject_before_execution` (**novo**); *trusted documents* ❌ |
| AC-016-11 | `LogScanTests.Logs_contain_no_secrets_personal_data_or_amounts` (**novo**) |

**Achado lateral (bug funcional):** ao escrever o AC-016-01, a query `workspace` respondia **sempre** `WORKSPACE_REQUIRED`, o que deixava a página de **Configurações quebrada**. Causa: no Hot Chocolate 16, `[Service]` em resolver de *query* resolve um escopo por resolver, cujo `RequestContext` vem vazio. As mutations não são afetadas porque rodam em série no escopo da requisição. Corrigido em `Query.GetWorkspace`, e um E2E novo cobre a página (`a11y.spec.ts`, "settings shows the workspace…").

## 3. Outros pontos verificados

- **CSRF:** cookie de sessão `SameSite=Lax` + antiforgery em todas as mutações REST + cabeçalho `GraphQL-Preflight` obrigatório no `/graphql` (`GraphQLCsrfMiddleware`).
- **Multi-tenancy:** filtro global por `workspace_id` no EF + verificação de membership a cada requisição (AC-016-07: membro removido perde acesso na requisição seguinte).
- **Erros:** `IncludeExceptionDetails = false`; resolvers com erro inesperado viram `INTERNAL_ERROR` com `extensions.traceId`. Em toda resposta vai o cabeçalho `Finora-Trace-Id` (NFR-OBS-03).
- **Enumeração de usuários:** o cadastro devolve 202 genérico e o login dá a mesma mensagem para e-mail inexistente.

## 4. Riscos residuais

1. Sem *trusted documents*: qualquer documento GraphQL dentro dos limites de custo e profundidade é aceito em produção.
2. A chave de Data Protection fica no filesystem do container (aviso no log). Em produção, montar um volume persistente para `/home/app/.aspnet/DataProtection-Keys`; sem isso, sessões caem a cada deploy (`docs/deployment.md`).
3. A CSP permite `style-src 'unsafe-inline'`.
4. A revisão foi feita por quem implementou o código; vale uma revisão independente antes de dados reais.
