# SPEC-001 — Jornadas, Telas e Fluxos de Interface

| Campo | Valor |
|---|---|
| ID | SPEC-001 |
| Status | Em revisão |
| Depende de | SPEC-000, SPEC-007..010, SPEC-014..016 |

## 1. Mapa de telas

| Tela | Rota | Conteúdo | Specs |
|---|---|---|---|
| Entrar / Criar conta | `/login`, `/signup` | formulários de autenticação | 016 |
| Onboarding | `/welcome` | criar primeira conta com saldo inicial; revisar categorias | 007, 008 |
| Dashboard | `/` | cartões SPEC-015 §3.1, gráfico de evolução, top categorias, a pagar/receber | 015 |
| Contas | `/accounts` | lista com saldo atual, ativas/arquivadas, ações | 007 |
| Extrato da conta | `/accounts/:id` | resumo do período, linhas com saldo corrido, previstas opcionais, exportar | 007 |
| Movimentações | `/transactions` | lista filtrável/paginada; ações por linha (liquidar, cancelar, estornar, ajustar, reclassificar) | 009, 010 |
| Nova/editar movimentação | painel lateral | formulário receita/despesa/transferência, prevista/efetivada, recorrência | 009, 010 |
| Detalhe da movimentação | `/transactions/:id` | dados, datas, estado, histórico de lançamentos (partidas), auditoria | 009, 010 |
| Recorrências | `/recurring` | séries, próximas ocorrências, encerrar | 009 |
| Categorias | `/categories` | árvore de 2 níveis por tipo, arquivar | 008 |
| Relatórios | `/reports` | resultado, distribuição por categoria, fluxo de caixa, comparação de períodos, exportar | 015 |
| Importações | `/imports`, `/imports/:id` | upload, mapeamento, pré-visualização, confirmação | 014 |
| Workspace | `/settings/workspace` | nome, fuso, membros, convites | 016 |
| Perfil | `/settings/profile` | nome, senha | 016 |

Seletor de workspace no cabeçalho; seletor de período global em Dashboard/Relatórios.

## 2. Jornadas detalhadas

### J1 — Primeiro uso (F01)
1. Cadastro → workspace pessoal criado → `/welcome`.
2. Cria "Conta Corrente" (CHECKING), saldo inicial, data de abertura (padrão hoje).
3. Revisa categorias padrão (opcional) → Dashboard com saldo consolidado = saldo inicial e receitas = 0.

### J2 — Despesa paga hoje (F03)
1. "Nova movimentação" → tipo Despesa → status "Efetivada" (padrão quando data de liquidação ≤ hoje).
2. Valor, descrição, conta, categoria; data de liquidação (padrão hoje); competência (padrão = liquidação, campo "avançado").
3. Salvar → toast com "Desfazer" que executa **estorno total** (não exclusão), com texto explícito.

### J3 — Conta a pagar (F04)
1. Nova despesa "Prevista" com vencimento. Aparece em "A pagar" e na projeção.
2. No vencimento, ação "Liquidar" → confirma data e valor pagos (pode diferir) e conta → efetivada.

### J4 — Recorrência (F05)
1. Na criação de prevista, "Repetir" → frequência, intervalo, término.
2. Editar uma ocorrência → diálogo "Somente esta / Esta e as próximas / Todas as pendentes".

### J5 — Transferência (F06)
Tipo Transferência → origem, destino, valor, data → efetivada ou prevista. Alerta não bloqueante se a origem ficar negativa.

### J6 — Corrigir ou desfazer (F07, F08)
Ação "Corrigir" em movimentação efetivada abre diálogo que pergunta:
- "O dinheiro voltou / a compra foi cancelada?" → **Estorno** (valor parcial ou total, data do estorno, motivo).
- "Registrei errado (valor, conta ou data)?" → **Ajuste** (novos valores, motivo; aviso de que relatórios passados mudam).
- "Categoria errada?" → **Reclassificar**.
O detalhe da movimentação mostra a linha do tempo dos lançamentos.

### J7 — Relatórios (F10, F11)
Escolhe período, regime (Caixa/Competência), contas e categorias → abas Resultado, Por categoria, Fluxo de caixa, Comparar → Exportar CSV (formato Excel BR padrão).

### J8 — Importação (F12)
Upload → detecção exibida (encoding, separador) → mapeamento (com perfil sugerido) → aguarda validação → pré-visualização com abas Novas / Possíveis duplicadas / Duplicadas / Inválidas, totais e ajuste de categoria → Confirmar → resumo.

### J9 — Membros (F13)
Configurações → Membros → "Convidar" com papel → link exibido uma vez para copiar → convidado abre link, entra/cadastra e aceita.

## 3. Regras de apresentação

- **UI-01** Valores: `R$ 1.234,56`; entradas com "+" e ícone de seta para cima; saídas com "−" e seta para baixo; cor como reforço.
- **UI-02** Estados com rótulo e ícone: Prevista, Vencida, Efetivada, Parcialmente estornada, Estornada, Cancelada.
- **UI-03** Campos de valor aceitam `1.234,56` e `1234.56`, convertidos para string decimal sem `number`; mais de 2 casas → erro de validação no formulário (espelha BR-011-04).
- **UI-04** Datas exibidas `dd/MM/yyyy`; período mostrado no título de todo relatório.
- **UI-05** Mutations financeiras geram `idempotencyKey` ao **abrir** o formulário; reenvio após falha de rede reutiliza a chave.
- **UI-06** Conflito de versão → mensagem "Esta movimentação foi alterada por outra pessoa" com opção de recarregar.

## 4. Critérios de aceite (E2E)

- **AC-001-01** J1 completa e dashboard mostra saldo inicial.
- **AC-001-02** J2 + "Desfazer" gera estorno visível no detalhe.
- **AC-001-03** J3 liquidação com valor diferente.
- **AC-001-04** J5 transferência; saldos das duas contas corretos.
- **AC-001-05** J6 estorno parcial e ajuste.
- **AC-001-06** J7 relatório e download do CSV.
- **AC-001-07** J8 importação com fixture simulada.
- **AC-001-08** Duplo clique em "Salvar" cria uma única movimentação.
