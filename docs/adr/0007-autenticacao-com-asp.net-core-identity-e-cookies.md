# ADR-0007 — Autenticação com ASP.NET Core Identity e cookies

- Status: Aceito
- Data: 2026-12-15

## Contexto
Sem dependência paga; SPA no mesmo site.

## Decisão
Identity com cookie `__Host-` HttpOnly/Secure/SameSite=Lax, antiforgery em REST, preflight obrigatório em GraphQL.

## Consequências
Sem SSO; recuperação de senha por e-mail fica para R2.
