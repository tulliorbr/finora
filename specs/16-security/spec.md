# SPEC-016 — Identidade, Workspaces, Autorização e Segurança

| Campo | Valor |
|---|---|
| ID | SPEC-016 |
| Status | Em revisão (regras de negócio — Fase B); detalhes técnicos complementados na Fase C |
| Requisitos cobertos | FR-IAM-01 … FR-IAM-06, NFR-SEC-01 … NFR-SEC-12 |
| Depende de | SPEC-000 (Q1, Q8) |

## 1. Objetivo

Autenticar usuários, isolar dados por workspace e autorizar cada operação por papel e por recurso.

## 2. Requisitos funcionais

| ID | Requisito |
|---|---|
| FR-IAM-01 | Cadastro com nome, e-mail e senha; cria workspace pessoal com o usuário como Owner. |
| FR-IAM-02 | Login, logout, sessão persistente opcional ("manter conectado"). |
| FR-IAM-03 | Perfil: nome, fuso preferido de exibição, troca de senha. |
| FR-IAM-04 | Criar workspaces adicionais; renomear; definir fuso e moeda (moeda imutável após 1º lançamento). |
| FR-IAM-05 | Convidar membros por link com papel; alterar papel; remover membro; sair do workspace. |
| FR-IAM-06 | Alternar workspace ativo. |

## 3. Regras de autenticação

- **BR-016-01** ASP.NET Core Identity; e-mail normalizado é único. Senha: 12–128 caracteres com pelo menos uma letra maiúscula, uma minúscula, um número e um símbolo (espaço não conta como símbolo); rejeitada se estiver numa lista local de senhas comuns ou contiver a parte local do e-mail. O cadastro exige confirmação da senha (verificada no cliente) e mostra os requisitos atendidos em tempo real. *Revisado em 2026-12-16 a pedido do responsável: a versão anterior seguia o NIST 800-63B (sem regras de composição); ver D-17.*
- **BR-016-02** Bloqueio após 5 falhas consecutivas por 15 min; mensagens de erro genéricas ("e-mail ou senha inválidos") — sem enumeração de usuários, inclusive no cadastro (resposta idêntica para e-mail já existente, com tempo constante aproximado).
- **BR-016-03** Sessão por cookie `HttpOnly`, `Secure`, `SameSite=Lax`, nome com prefixo `__Host-`; expiração deslizante 8 h; "manter conectado" = 14 dias absoluto. Logout invalida a sessão (security stamp).
- **BR-016-04** Proteção CSRF: endpoints REST que mudam estado exigem token antiforgery; `/graphql` aceita apenas `POST` com `Content-Type: application/json` e cabeçalho `GraphQL-Preflight`/`X-Requested-With` (força preflight CORS); CORS com origem explícita do frontend e `credentials`.
- **BR-016-05** Sem envio de e-mail no R1: confirmação de e-mail desativada; redefinição de senha por token disponível somente em ambiente de desenvolvimento (limitação documentada; R2 adiciona provedor de e-mail).

## 4. Workspaces e papéis

| Permissão | Owner | Admin | Editor | Viewer |
|---|---|---|---|---|
| Ler tudo do workspace, relatórios, exportar CSV | ✔ | ✔ | ✔ | ✔ |
| Movimentações, transferências, estornos, ajustes, séries, importações | ✔ | ✔ | ✔ | ✘ |
| Categorias | ✔ | ✔ | ✔ | ✘ |
| Contas | ✔ | ✔ | ✘ | ✘ |
| Convidar/remover/alterar papel de Editor e Viewer | ✔ | ✔ | ✘ | ✘ |
| Convidar/remover/alterar Admin e Owner | ✔ | ✘ | ✘ | ✘ |
| Configurações do workspace (nome, fuso), reconciliação sob demanda | ✔ | ✔ | ✘ | ✘ |
| Ver e-mail de membros | ✔ | ✔ | ✘ | ✘ |

- **BR-016-10** Todo workspace tem ≥ 1 Owner; o último Owner não pode sair, ser removido nem rebaixado (`LAST_OWNER`).
- **BR-016-11** Convite: token aleatório de 256 bits, armazenado como hash, uso único, expira em 7 dias, papel definido no convite, revogável. Aceitar exige estar autenticado; usuário já membro → `ALREADY_MEMBER`.
- **BR-016-12** Máximo 20 membros e 10 workspaces por usuário no R1.
- **BR-016-13** Remoção de membro: perde acesso imediatamente (próxima requisição); autoria histórica preservada.
- **BR-016-14** Fuso do workspace alterável: afeta `hoje` e classificações de vencidas daí em diante; não altera datas gravadas.

## 5. Isolamento e autorização por recurso

- **BR-016-20** Workspace ativo informado pelo cliente no cabeçalho `Finora-Workspace-Id`; o servidor valida a membership **a cada requisição** e cria o contexto `(userId, workspaceId, role)`.
- **BR-016-21** Defesa dupla: (a) filtro global do EF Core por `workspace_id` em toda entidade de tenant; (b) checagem explícita no caso de uso de que o recurso referenciado pertence ao workspace do contexto.
- **BR-016-22** Recurso de outro workspace (ou inexistente) → `NOT_FOUND` (sem distinguir). Recurso do workspace com papel insuficiente → `FORBIDDEN`.
- **BR-016-23** IDs globais Relay são opacos mas **não** são controle de acesso.
- **BR-016-24** Testes negativos sistemáticos: para cada query/mutation, um teste com recurso de outro workspace e um com papel insuficiente (gerados a partir do schema — ver SPEC-018).

## 6. Requisitos não funcionais de segurança

| ID | Requisito |
|---|---|
| NFR-SEC-01 | HTTPS obrigatório fora do ambiente local; HSTS. |
| NFR-SEC-02 | Headers: CSP restritiva no frontend, `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors 'none'`. |
| NFR-SEC-03 | Rate limiting: auth 10 req/min por IP e 5 tentativas/min por e-mail; GraphQL 300 req/min por usuário; upload 10/h por usuário; webhooks 120/min por provedor. Excesso → 429 com `Retry-After`. |
| NFR-SEC-04 | Limites GraphQL: profundidade 10, custo máximo por operação (definido na SPEC-012), página máx. 100, tamanho do corpo 256 KB, introspecção desabilitada em produção, apenas trusted documents em produção. |
| NFR-SEC-05 | Validação de payloads: tamanhos, formatos, enums e faixas em todos os inputs. |
| NFR-SEC-06 | Segredos via variáveis de ambiente/secret store; nada no repositório; varredura de segredos no CI. |
| NFR-SEC-07 | Logs sem senhas, tokens, cookies, valores monetários, descrições ou e-mails; IDs e códigos de erro são permitidos. |
| NFR-SEC-08 | Dependências verificadas no CI (`dotnet list package --vulnerable`, `npm audit`, Dependabot). |
| NFR-SEC-09 | Papel de banco da aplicação sem privilégio de DDL em runtime; migrations executadas por papel separado. |
| NFR-SEC-10 | Webhooks: HMAC-SHA256, tolerância de timestamp 5 min, comparação em tempo constante, idempotência por id do evento (SPEC-013). |
| NFR-SEC-11 | Upload: validação de tamanho antes da leitura completa, sem execução nem interpretação do conteúdo além do parser CSV. |
| NFR-SEC-12 | LGPD: dados pessoais mínimos (nome, e-mail); exclusão de conta de usuário planejada para R2 (limitação documentada). |

## 7. Contratos (rascunho)

REST (SPEC-013): `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me`, `GET /api/auth/antiforgery`.

```graphql
enum WorkspaceRole { OWNER ADMIN EDITOR VIEWER }
type Viewer { user: User!  workspaces: [WorkspaceMembership!]! }
type Query { viewer: Viewer!  workspace: Workspace! }   # workspace ativo
type Mutation {
  createWorkspace(input: CreateWorkspaceInput!): CreateWorkspacePayload!
  updateWorkspace(input: UpdateWorkspaceInput!): UpdateWorkspacePayload!
  createInvitation(input: CreateInvitationInput!): CreateInvitationPayload!   # retorna link uma única vez
  revokeInvitation(input: RevokeInvitationInput!): RevokeInvitationPayload!
  acceptInvitation(input: AcceptInvitationInput!): AcceptInvitationPayload!
  changeMemberRole(input: ChangeMemberRoleInput!): ChangeMemberRolePayload!
  removeMember(input: RemoveMemberInput!): RemoveMemberPayload!
  leaveWorkspace(input: LeaveWorkspaceInput!): LeaveWorkspacePayload!
  updateProfile(input: UpdateProfileInput!): UpdateProfilePayload!
}
```

## 8. Critérios de aceite

- **AC-016-01** Cadastro cria usuário, workspace pessoal (BRL, America/Sao_Paulo), membership Owner e categorias padrão, atomicamente.
- **AC-016-02** 6ª tentativa de login errada → bloqueio; mensagem idêntica para e-mail inexistente.
- **AC-016-03** Para cada query/mutation de recurso: acesso com ID de outro workspace → `NOT_FOUND` e nenhum dado vazado (teste gerado para 100% das operações).
- **AC-016-04** Viewer executando qualquer mutation financeira → `FORBIDDEN`; Editor criando conta → `FORBIDDEN`.
- **AC-016-05** Admin tentando promover alguém a Owner → `FORBIDDEN`; último Owner saindo → `LAST_OWNER`.
- **AC-016-06** Convite usado duas vezes → segunda falha `INVITATION_INVALID`; expirado → `INVITATION_INVALID`.
- **AC-016-07** Membro removido: requisição seguinte com o mesmo cookie e `Finora-Workspace-Id` → `NOT_FOUND`/sem acesso.
- **AC-016-08** Cabeçalho `Finora-Workspace-Id` de workspace sem membership → `NOT_FOUND`.
- **AC-016-09** 11ª requisição de login no mesmo minuto pelo mesmo IP → 429.
- **AC-016-10** Query com profundidade 11 ou custo acima do limite → erro antes da execução; operação não persistida em produção → rejeitada.
- **AC-016-11** Nenhum log da suíte de integração contém senha, cookie, valor monetário de teste conhecido ou e-mail (teste de varredura de logs capturados).
- **AC-016-12** `POST /graphql` sem cabeçalho de preflight ou com `Content-Type: text/plain` → rejeitado (CSRF).
- **AC-016-13** Cadastro com senha sem maiúscula, minúscula, número ou símbolo → 400 com a lista do que falta; a tela de cadastro bloqueia o envio enquanto algum requisito não for atendido ou a confirmação não coincidir.

## 9. Testes

Integração (Identity, cookies, lockout), GraphQL (matriz de autorização gerada), segurança (CSRF, CORS, rate limit, limites), varredura de logs, E2E (cadastro/login/convite).

## 10. Riscos

- Sem e-mail, recuperação de senha em produção fica indisponível no R1 (documentado; mitigação R2).
- Cabeçalho de workspace exige disciplina no cliente: Apollo link central injeta o cabeçalho.
