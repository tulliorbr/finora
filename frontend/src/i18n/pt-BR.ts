/** Externalized pt-BR labels (NFR-UX-07). Pages import from here so a future locale is a new file. */
export const t = {
  app: { name: 'Finora', skip: 'Pular para o conteúdo' },
  nav: {
    dashboard: 'Visão geral', accounts: 'Contas', transactions: 'Movimentações', recurring: 'Recorrências',
    categories: 'Categorias', reports: 'Relatórios', imports: 'Importações', settings: 'Configurações',
  },
  status: {
    PLANNED: 'Prevista', OVERDUE: 'Vencida', SETTLED: 'Efetivada', PARTIALLY_REVERSED: 'Parcialmente estornada',
    REVERSED: 'Estornada', CANCELLED: 'Cancelada',
  },
  type: { INCOME: 'Receita', EXPENSE: 'Despesa', TRANSFER: 'Transferência' },
  accountType: { CHECKING: 'Conta corrente', SAVINGS: 'Poupança', CASH: 'Dinheiro', INVESTMENT: 'Investimento', CREDIT_CARD: 'Cartão de crédito', OTHER: 'Outra' },
  role: { OWNER: 'Proprietário', ADMIN: 'Administrador', EDITOR: 'Editor', VIEWER: 'Leitor' },
  importStatus: {
    UPLOADED: 'Enviado', PARSED: 'Aguardando mapeamento', VALIDATING: 'Validando', PREVIEW_READY: 'Pronto para revisão',
    IMPORTING: 'Importando', COMPLETED: 'Concluído', FAILED: 'Falhou', EXPIRED: 'Expirado', CANCELLED: 'Cancelado',
  },
  importClass: { NEW: 'Novas', POSSIBLE_DUPLICATE: 'Possíveis duplicadas', DUPLICATE: 'Duplicadas', INVALID: 'Inválidas' },
  common: {
    loading: 'Carregando…', retry: 'Tentar novamente', save: 'Salvar', cancel: 'Cancelar', close: 'Fechar',
    empty: 'Nada por aqui ainda.', inflow: 'entrada', outflow: 'saída', conflict: 'Este registro foi alterado por outra pessoa. Recarregue para ver a versão atual.',
  },
} as const;

export type StatusKey = keyof typeof t.status;
