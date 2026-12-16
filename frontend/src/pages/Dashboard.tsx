import { useState } from 'react';
import { Link } from 'react-router';
import { useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import { DataState, Money, PageHeader } from '../components/ui';
import { BarList, GroupedColumns, StatTile } from '../components/charts';
import { TransactionForm } from '../features/TransactionForm';
import { useWorkspace } from '../auth/session';
import { formatDate, monthLabel } from '../lib/dates';
import { t } from '../i18n/pt-BR';

const DashboardQuery = graphql(`
  query Dashboard {
    dashboardSummary {
      today monthStart monthEnd currency projectedMonthEndBalance
      balance { total assets liabilities accounts { accountId name type balance } }
      month { income expenses result }
      openUntilMonthEnd { payableTotal overduePayableTotal receivableTotal overdueReceivableTotal payableCount overduePayableCount receivableCount overdueReceivableCount }
      topExpenseCategories { categoryId name amount percentage }
      lastSixMonths { year month income expenses result partial }
    }
  }
`);

export default function Dashboard() {
  const { workspace, canWrite } = useWorkspace();
  const { data, loading, error, refetch } = useQuery(DashboardQuery);
  const [form, setForm] = useState(false);
  const d = data?.dashboardSummary;
  const noAccounts = d && d.balance.accounts.length === 0;

  return (
    <>
      <PageHeader
        title={t.nav.dashboard}
        subtitle={d ? `${formatDate(d.monthStart)} a ${formatDate(d.monthEnd)} · regime de caixa · ${workspace.workspaceName}` : undefined}
        actions={canWrite && !noAccounts && <button type="button" onClick={() => setForm(true)}>+ Nova movimentação</button>}
      />
      <DataState loading={loading && !d} error={error} onRetry={() => void refetch()} empty={!!noAccounts}
        emptyText="Crie sua primeira conta para começar." emptyAction={<Link className="button" to="/accounts?new=1">Criar conta</Link>}>
        {d && (
          <>
            <section className="tiles" aria-label="Indicadores do mês">
              <StatTile label="Saldo consolidado" value={d.balance.total} currency={d.currency}
                hint="Soma dos saldos efetivados de todas as contas ativas" />
              <StatTile label="Receitas do mês" value={d.month.income} currency={d.currency} hint="Receitas efetivadas no mês (caixa)" />
              <StatTile label="Despesas do mês" value={d.month.expenses} currency={d.currency} hint="Despesas efetivadas no mês (caixa)" />
              <StatTile label="Resultado do mês" value={d.month.result} currency={d.currency} flow hint="Receitas − Despesas" />
            </section>
            <p className="muted small">Saldo projetado para {formatDate(d.monthEnd)}: <ProjectedValue value={d.projectedMonthEndBalance} currency={d.currency} /> (saldo atual + previstas até o fim do mês).</p>

            <section className="tiles" aria-label="Contas a pagar e a receber">
              <StatTile label={`A pagar até ${formatDate(d.monthEnd)}`} value={d.openUntilMonthEnd.payableTotal} currency={d.currency}
                context={<Link to="/transactions?status=PLANNED&type=EXPENSE">{d.openUntilMonthEnd.payableCount} previstas{d.openUntilMonthEnd.overduePayableCount > 0 && <strong className="overdue"> · ! {d.openUntilMonthEnd.overduePayableCount} vencidas</strong>}</Link>} />
              <StatTile label={`A receber até ${formatDate(d.monthEnd)}`} value={d.openUntilMonthEnd.receivableTotal} currency={d.currency}
                context={<Link to="/transactions?status=PLANNED&type=INCOME">{d.openUntilMonthEnd.receivableCount} previstas{d.openUntilMonthEnd.overdueReceivableCount > 0 && <strong className="overdue"> · ! {d.openUntilMonthEnd.overdueReceivableCount} vencidas</strong>}</Link>} />
            </section>

            <div className="grid-2">
              <GroupedColumns
                title="Receitas e despesas · últimos 6 meses"
                currency={d.currency}
                series={[{ key: 'income', label: 'Receitas', color: 'series-1' }, { key: 'expenses', label: 'Despesas', color: 'series-2' }]}
                groups={d.lastSixMonths.map((m) => ({ label: monthLabel(m.year, m.month), note: m.partial ? '*' : undefined, values: { income: m.income, expenses: m.expenses } }))}
              />
              <BarList title="Maiores despesas do mês" currency={d.currency}
                items={d.topExpenseCategories.map((c) => ({ key: c.categoryId, label: c.name, amount: c.amount, percentage: c.percentage }))} />
            </div>
            <p className="muted small">* mês em andamento.</p>

            <section className="card">
              <h2>Saldos por conta</h2>
              <ul className="account-list">
                {d.balance.accounts.map((a) => (
                  <li key={a.accountId}>
                    <Link to={`/accounts/${a.accountId}`}>{a.name}</Link>
                    <span className="muted small">{t.accountType[a.type]}</span>
                    <ProjectedValue value={a.balance} currency={d.currency} />
                  </li>
                ))}
              </ul>
            </section>
          </>
        )}
      </DataState>
      <TransactionForm open={form} onClose={() => setForm(false)} />
    </>
  );
}

function ProjectedValue({ value, currency }: { value: string; currency: string }) {
  return <Money value={value} currency={currency} />;
}
