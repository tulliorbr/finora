# SPEC-002 — Catálogo de Requisitos

| Campo | Valor |
|---|---|
| ID | SPEC-002 |
| Status | Em revisão |

Fonte única de IDs. O detalhamento, regras e critérios de aceite estão na spec indicada. Prioridade: **M** = MVP obrigatório; **D** = MVP desejável (pode deslizar para R2 se necessário).

## Funcionais

| ID | Requisito | Spec | Prio |
|---|---|---|---|
| FR-IAM-01 | Cadastro com criação de workspace pessoal | 016 | M |
| FR-IAM-02 | Login/logout/sessão | 016 | M |
| FR-IAM-03 | Perfil e troca de senha | 016 | M |
| FR-IAM-04 | Workspaces adicionais e configurações | 016 | D |
| FR-IAM-05 | Convites, papéis, remoção de membros | 016 | M |
| FR-IAM-06 | Alternar workspace ativo | 016 | M |
| FR-ACC-01 | Criar conta com saldo inicial | 007 | M |
| FR-ACC-02 | Editar conta | 007 | M |
| FR-ACC-03 | Arquivar/reativar conta | 007 | M |
| FR-ACC-04 | Saldo atual, em data e projetado | 007 | M |
| FR-ACC-05 | Extrato com saldo corrido | 007 | M |
| FR-CAT-01 | Criar categorias (2 níveis) | 008 | M |
| FR-CAT-02 | Editar categorias | 008 | M |
| FR-CAT-03 | Arquivar/reativar categorias | 008 | M |
| FR-CAT-04 | Categorias padrão | 008 | M |
| FR-TRX-01 | Receita/despesa efetivada | 009 | M |
| FR-TRX-02 | Receita/despesa prevista | 009 | M |
| FR-TRX-03 | Liquidação | 009 | M |
| FR-TRX-04 | Cancelamento de prevista | 009 | M |
| FR-TRX-05 | Edição conforme estado | 009 | M |
| FR-TRX-06 | Consulta com filtros/ordenação/paginação | 009 | M |
| FR-TRX-07 | Recorrências | 009 | M |
| FR-TRX-08 | Previstas vencidas | 009 | M |
| FR-TRF-01 | Transferência entre contas | 010 | M |
| FR-TRF-02 | Atomicidade da transferência | 010 | M |
| FR-REV-01 | Estorno total/parcial | 010 | M |
| FR-REV-02 | Ajuste compensatório | 010 | M |
| FR-REV-03 | Reclassificação | 010 | M |
| FR-RPT-01 | Saldo por conta e consolidado (RPT-01/02) | 015 | M |
| FR-RPT-02 | Receitas, despesas, resultado (RPT-03..05) | 015 | M |
| FR-RPT-03 | Evolução mensal (RPT-06) | 015 | M |
| FR-RPT-04 | Distribuição por categoria (RPT-07) | 015 | M |
| FR-RPT-05 | Fluxo de caixa realizado e projetado (RPT-08/09) | 015 | M |
| FR-RPT-06 | Comparação de períodos (RPT-10) | 015 | D |
| FR-RPT-07 | A pagar/receber e saldo projetado (RPT-11/12) | 015 | M |
| FR-RPT-08 | Filtros por conta, categoria, estado, período, regime | 015 | M |
| FR-RPT-09 | Dashboard | 015 | M |
| FR-EXP-01 | Exportação CSV | 015, 013 | M |
| FR-IMP-01 | Upload CSV | 014 | M |
| FR-IMP-02 | Mapeamento de colunas | 014 | M |
| FR-IMP-03 | Pré-visualização e duplicidades | 014 | M |
| FR-IMP-04 | Confirmação atômica/idempotente | 014 | M |
| FR-IMP-05 | Perfis de mapeamento | 014 | D |
| FR-INT-01 | Webhook de provedor simulado (assinatura + idempotência) | 013 | D |

## Não funcionais

| Grupo | Spec |
|---|---|
| NFR-FIN-01..14 | 011 |
| NFR-SEC-01..12 | 016 |
| NFR-PERF-01..10, NFR-UX-01..08, NFR-OPS-01..06, NFR-MNT-01..06 | 003 |
| NFR-OBS-* | 017 (Fase C) |
