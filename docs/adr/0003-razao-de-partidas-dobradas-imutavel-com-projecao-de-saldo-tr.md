# ADR-0003 — Razão de partidas dobradas imutável com projeção de saldo transacional

- Status: Aceito
- Data: 2026-12-15

## Contexto
Integridade de saldos, estornos com histórico e relatórios consistentes (SPEC-011).

## Decisão
Lançamentos/partidas append-only somando zero; contas e categorias como contas do razão; `account_balances` atualizado na mesma transação; triggers de balanceamento e imutabilidade; reconciliação.

## Consequências
Complexidade escondida atrás de `Transaction`; custo de trigger no commit.
