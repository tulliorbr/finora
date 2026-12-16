import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import { DataState, Money, PageHeader, StatusBadge } from '../components/ui';
import { DatePicker } from '../components/controls';
import { useWorkspace } from '../auth/session';
import { addDays, formatDate, monthStart, todayIn } from '../lib/dates';
import { downloadCsv } from '../lib/rest';
import { useToast } from '../components/toast';
import { TransactionForm } from '../features/TransactionForm';
import { t } from '../i18n/pt-BR';

const StatementQuery = graphql(`
  query AccountStatement($id: UUID!, $from: LocalDate!, $to: LocalDate!, $includePlanned: Boolean!, $after: String, $projectTo: LocalDate!) {
    account(id: $id) {
      id name type currency status currentBalance projectedBalance(date: $projectTo)
      statement(from: $from, to: $to, includePlanned: $includePlanned, first: 100, after: $after) {
        summary { openingBalance inflows outflows closingBalance }
        edges { cursor node { postingId transactionId amount runningBalance entryType effectiveDate description counterpartName } }
        pageInfo { hasNextPage endCursor }
        planned { id description amount type dueDate status isOverdue account { id } }
      }
    }
  }
`);

const ENTRY_LABEL: Record<string, string> = {
  OPENING: 'Saldo inicial', OPENING_ADJUSTMENT: 'Ajuste de saldo inicial', SETTLEMENT: '', REVERSAL: 'Estorno',
  ADJUSTMENT_REVERSAL: 'Ajuste (anulação)', ADJUSTMENT: 'Ajuste', RECLASSIFICATION: 'Reclassificação',
};

export default function AccountDetail() {
  const { id = '' } = useParams();
  const { workspace, canWrite } = useWorkspace();
  const toast = useToast();
  const today = todayIn(workspace.timeZone);
  const [from, setFrom] = useState(monthStart(today));
  const [to, setTo] = useState(today);
  const [includePlanned, setIncludePlanned] = useState(false);
  const [form, setForm] = useState(false);
  const { data, loading, error, refetch, fetchMore } = useQuery(StatementQuery, { variables: { id, from, to, includePlanned, projectTo: addDays(today, 30) } });
  const account = data?.account;
  const st = account?.statement;

  return (
    <>
      <p><Link to="/accounts">← Contas</Link></p>
      <PageHeader
        title={account?.name ?? 'Conta'}
        subtitle={account && <>{t.accountType[account.type]} · saldo atual <Money value={account.currentBalance} currency={account.currency} /> · em 30 dias (com previstas) <Money value={account.projectedBalance} currency={account.currency} /></>}
        actions={<>
          {canWrite && account?.status === 'ACTIVE' && <button type="button" onClick={() => setForm(true)}>+ Movimentação</button>}
          <button type="button" className="secondary" onClick={() => downloadCsv('/api/exports/statement.csv', { accountId: id, from, to }, workspace.workspaceId).catch((e: Error) => toast.show({ message: e.message, tone: 'error' }))}>Exportar CSV</button>
        </>}
      />
      <form className="filters" onSubmit={(e) => e.preventDefault()} aria-label="Período do extrato">
        <div className="filter"><label htmlFor="st-from">De</label><DatePicker id="st-from" value={from} max={to} onChange={(v) => v && setFrom(v)} clearable={false} /></div>
        <div className="filter"><label htmlFor="st-to">Até</label><DatePicker id="st-to" value={to} min={from} onChange={(v) => v && setTo(v)} clearable={false} /></div>
        <label className="checkbox"><input type="checkbox" checked={includePlanned} onChange={(e) => setIncludePlanned(e.target.checked)} /> Incluir previstas</label>
      </form>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()}>
        {st && account && (
          <>
            <p className="muted">Extrato de {formatDate(from)} a {formatDate(to)}</p>
            <dl className="summary">
              <div><dt>Saldo anterior</dt><dd><Money value={st.summary.openingBalance} currency={account.currency} /></dd></div>
              <div><dt>Entradas</dt><dd><Money value={st.summary.inflows} currency={account.currency} signed flow /></dd></div>
              <div><dt>Saídas</dt><dd><Money value={st.summary.outflows} currency={account.currency} signed flow /></dd></div>
              <div><dt>Saldo final</dt><dd><Money value={st.summary.closingBalance} currency={account.currency} /></dd></div>
            </dl>
            {st.edges.length === 0 ? <p className="state state--empty">Sem lançamentos no período.</p> : (
              <div className="table-wrap">
                <table className="table">
                  <caption className="sr-only">Lançamentos da conta {account.name}</caption>
                  <thead><tr><th scope="col">Data</th><th scope="col">Descrição</th><th scope="col">Contrapartida</th><th scope="col" className="num">Valor</th><th scope="col" className="num">Saldo</th></tr></thead>
                  <tbody>
                    {st.edges.map(({ node: l }) => (
                      <tr key={l.postingId}>
                        <td>{formatDate(l.effectiveDate)}</td>
                        <td>
                          {l.transactionId ? <Link to={`/transactions/${l.transactionId}`}>{l.description}</Link> : l.description}
                          {ENTRY_LABEL[l.entryType] && <span className="badge badge--entry"> {ENTRY_LABEL[l.entryType]}</span>}
                        </td>
                        <td className="muted">{l.counterpartName}</td>
                        <td className="num"><Money value={l.amount} currency={account.currency} signed flow /></td>
                        <td className="num"><Money value={l.runningBalance} currency={account.currency} /></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
            {st.pageInfo.hasNextPage && (
              <button type="button" className="secondary" onClick={() => void fetchMore({
                variables: { after: st.pageInfo.endCursor },
                updateQuery: (prev, { fetchMoreResult }) => !fetchMoreResult?.account || !prev.account ? prev : ({
                  account: { ...fetchMoreResult.account, statement: { ...fetchMoreResult.account.statement, edges: [...prev.account.statement.edges, ...fetchMoreResult.account.statement.edges] } },
                }),
              })}>Carregar mais</button>
            )}
            {includePlanned && st.planned.length > 0 && (
              <section className="card planned">
                <h2>Previstas no período</h2>
                <ul className="plain-list">
                  {st.planned.map((p) => (
                    <li key={p.id}>
                      <span>{formatDate(p.dueDate)}</span>
                      <Link to={`/transactions/${p.id}`}>{p.description}</Link>
                      <StatusBadge status={p.status} overdue={p.isOverdue} />
                      <Money value={p.type === 'INCOME' || (p.type === 'TRANSFER' && p.account.id !== id) ? p.amount : `-${p.amount}`} currency={account.currency} signed flow />
                    </li>
                  ))}
                </ul>
              </section>
            )}
          </>
        )}
      </DataState>
      <TransactionForm open={form} onClose={() => setForm(false)} defaultAccountId={id} />
    </>
  );
}
