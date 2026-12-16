import { useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import type { TransactionStatus, TransactionType } from '../gql/graphql';
import { DataState, Money, PageHeader, StatusBadge } from '../components/ui';
import { DatePicker, Select } from '../components/controls';
import { Search } from 'lucide-react';
import { TransactionForm } from '../features/TransactionForm';
import { AccountOptionsQuery } from '../features/queries';
import { useWorkspace } from '../auth/session';
import { downloadCsv } from '../lib/rest';
import { addMonths, formatDate, monthEnd, todayIn } from '../lib/dates';
import { nodesOf } from '../lib/graph';
import { signedAmount } from '../lib/money';
import { useToast } from '../components/toast';
import { t } from '../i18n/pt-BR';

const TransactionsQuery = graphql(`
  query Transactions($filter: TransactionFilterInput, $after: String) {
    transactions(filter: $filter, first: 50, after: $after, orderBy: { field: DATE, descending: true }) {
      edges { node {
        id type status description amount netAmount dueDate settlementDate competenceDate isOverdue origin currency
        account { id name } destinationAccount { id name } category { id name }
      } }
      pageInfo { hasNextPage endCursor }
    }
  }
`);

const ORIGIN: Record<string, string> = { IMPORT: 'importada', RECURRENCE: 'recorrente', INTEGRATION: 'integração' };

export default function Transactions() {
  const { workspace, canWrite } = useWorkspace();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const [form, setForm] = useState(false);
  const accounts = useQuery(AccountOptionsQuery);
  const search = params.get('q') ?? '';
  const type = params.get('type') as TransactionType | null;
  const status = params.get('status') as TransactionStatus | null;
  const accountId = params.get('account');
  const from = params.get('from') ?? '';
  // Recurring series materialize up to 12 months ahead; by default the list stops at the end of next month
  // so it opens on what is happening now. "to=all" removes the limit.
  // A series' own list ("ver ocorrências") shows every occurrence.
  const defaultTo = monthEnd(addMonths(todayIn(workspace.timeZone), 1));
  const rawTo = params.get('to');
  const usesDefaultTo = rawTo === null && !params.get('series');
  const to = usesDefaultTo ? defaultTo : rawTo === 'all' ? '' : (rawTo ?? '');
  const overdue = params.get('overdue') === '1';
  const seriesId = params.get('series');

  const filter = useMemo(() => ({
    search: search || null,
    types: type ? [type] : null,
    statuses: status ? [status] : null,
    accountIds: accountId ? [accountId] : null,
    // The list shows and sorts by settlement-or-due date; filtering on the same date keeps planned items in.
    dateField: from || to ? ('DATE' as const) : null,
    from: from || null,
    to: to || null,
    overdue: overdue || null,
    seriesId: seriesId || null,
  }), [search, type, status, accountId, from, to, overdue, seriesId]);
  const { data, loading, error, refetch, fetchMore } = useQuery(TransactionsQuery, { variables: { filter } });
  const rows = nodesOf(data?.transactions);
  const set = (key: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    setParams(next, { replace: true });
  };
  const exportCsv = () => downloadCsv('/api/exports/transactions.csv', {
    search: search || undefined, types: type ?? undefined, statuses: status ?? undefined, accountIds: accountId ?? undefined, from: from || undefined, to: to || undefined, dateField: from || to ? 'DATE' : undefined,
  }, workspace.workspaceId).catch((e: Error) => toast.show({ message: e.message, tone: 'error' }));

  return (
    <>
      <PageHeader title={t.nav.transactions} actions={<>
        {canWrite && <button type="button" onClick={() => setForm(true)}>+ Nova movimentação</button>}
        <button type="button" className="secondary" onClick={() => void exportCsv()}>Exportar CSV</button>
      </>} />
      <form className="filters" role="search" onSubmit={(e) => e.preventDefault()} aria-label="Filtros de movimentações">
        <div className="filter filter--search"><label htmlFor="tx-q">Buscar</label>
          <div className="input-icon"><Search size={16} aria-hidden="true" /><input id="tx-q" type="search" defaultValue={search} onChange={(e) => set('q', e.target.value)} placeholder="Descrição ou observação" /></div>
        </div>
        <div className="filter"><label htmlFor="tx-type">Tipo</label>
          <Select id="tx-type" value={type ?? ''} onChange={(v) => set('type', v)} options={[{ value: '', label: 'Todos' }, ...(['INCOME', 'EXPENSE', 'TRANSFER'] as const).map((k) => ({ value: k, label: t.type[k] }))]} />
        </div>
        <div className="filter"><label htmlFor="tx-status">Situação</label>
          <Select id="tx-status" value={status ?? ''} onChange={(v) => set('status', v)} options={[{ value: '', label: 'Todas' }, ...(['PLANNED', 'SETTLED', 'PARTIALLY_REVERSED', 'REVERSED', 'CANCELLED'] as const).map((k) => ({ value: k, label: t.status[k] }))]} />
        </div>
        <div className="filter"><label htmlFor="tx-acc">Conta</label>
          <Select id="tx-acc" value={accountId ?? ''} onChange={(v) => set('account', v)} options={[{ value: '', label: 'Todas' }, ...nodesOf(accounts.data?.accounts).map((a) => ({ value: a.id, label: a.name }))]} />
        </div>
        <div className="filter"><label htmlFor="tx-from">De</label><DatePicker id="tx-from" value={from} onChange={(v) => set('from', v)} /></div>
        <div className="filter"><label htmlFor="tx-to">Até</label><DatePicker id="tx-to" value={to} onChange={(v) => set('to', v || 'all')} /></div>
        <label className="checkbox"><input type="checkbox" checked={overdue} onChange={(e) => set('overdue', e.target.checked ? '1' : '')} /> Só vencidas</label>
      </form>
      {usesDefaultTo && (
        <p className="muted small">
          Mostrando até {formatDate(defaultTo)}.{' '}
          <button type="button" className="link-button" onClick={() => set('to', 'all')}>Ver também as previstas depois disso</button>
        </p>
      )}
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={rows.length === 0} emptyText="Nenhuma movimentação encontrada.">
        <div className="table-wrap">
          <table className="table">
            <caption className="sr-only">Movimentações</caption>
            <thead><tr><th scope="col">Data</th><th scope="col">Descrição</th><th scope="col">Conta</th><th scope="col">Categoria</th><th scope="col">Situação</th><th scope="col" className="num">Valor</th></tr></thead>
            <tbody>
              {rows.map((x) => (
                <tr key={x.id} className={x.status === 'PLANNED' ? 'row--planned' : x.status === 'CANCELLED' ? 'row--muted' : ''}>
                  <td>{formatDate(x.settlementDate ?? x.dueDate)}</td>
                  <td><Link to={`/transactions/${x.id}`}>{x.description}</Link>{ORIGIN[x.origin] && <span className="muted small"> · {ORIGIN[x.origin]}</span>}</td>
                  <td>{x.account.name}{x.destinationAccount && <> → {x.destinationAccount.name}</>}</td>
                  <td>{x.category?.name ?? (x.type === 'TRANSFER' ? 'Transferência' : '—')}</td>
                  <td><StatusBadge status={x.status} overdue={x.isOverdue} /></td>
                  <td className="num">
                    {x.type === 'TRANSFER'
                      ? <Money value={x.amount} currency={x.currency} neutral />
                      : <Money value={signedAmount(x.type, x.netAmount)} currency={x.currency} signed flow />}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {data?.transactions?.pageInfo.hasNextPage && (
          <button type="button" className="secondary" onClick={() => void fetchMore({ variables: { after: data.transactions!.pageInfo.endCursor } })}>Carregar mais</button>
        )}
      </DataState>
      <TransactionForm open={form} onClose={() => setForm(false)} defaultType={type === 'INCOME' || type === 'TRANSFER' ? type : 'EXPENSE'} />
    </>
  );
}
