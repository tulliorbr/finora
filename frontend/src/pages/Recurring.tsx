import { useState } from 'react';
import { Link } from 'react-router';
import { useMutation, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import { DataState, Dialog, Field, Money, PageHeader } from '../components/ui';
import { DatePicker } from '../components/controls';
import { TransactionForm } from '../features/TransactionForm';
import { payloadErrorMessage, type PayloadError } from '../features/queries';
import { useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { formatDate, todayIn } from '../lib/dates';
import { signedAmount } from '../lib/money';
import { t } from '../i18n/pt-BR';

const SeriesQuery = graphql(`
  query RecurringSeriesList($includeEnded: Boolean!) {
    recurringSeries(includeEnded: $includeEnded) {
      id type description amount currency frequency interval startDate endType untilDate occurrenceCount status version
      account { id name } category { id name }
    }
  }
`);

const EndSeries = graphql(`
  mutation EndRecurringSeries($input: EndRecurringSeriesInput!) {
    endRecurringSeries(input: $input) { recurringSeries { id status version } errors { __typename ... on Error { code message } } }
  }
`);

const FREQ: Record<string, [string, string]> = { WEEKLY: ['Semanal', 'semanas'], MONTHLY: ['Mensal', 'meses'], YEARLY: ['Anual', 'anos'] };

export default function Recurring() {
  const { canWrite, workspace } = useWorkspace();
  const toast = useToast();
  const [includeEnded, setIncludeEnded] = useState(false);
  const [form, setForm] = useState(false);
  const [ending, setEnding] = useState<{ id: string; version: number; description: string } | null>(null);
  const [lastDate, setLastDate] = useState(todayIn(workspace.timeZone));
  const { data, loading, error, refetch } = useQuery(SeriesQuery, { variables: { includeEnded } });
  const [end, { loading: busy }] = useMutation(EndSeries, { refetchQueries: 'active' });
  const series = data?.recurringSeries ?? [];

  return (
    <>
      <PageHeader title={t.nav.recurring} subtitle="Contas fixas e receitas que se repetem. As ocorrências são geradas como previstas."
        actions={canWrite && <button type="button" onClick={() => setForm(true)}>+ Nova recorrência</button>} />
      <label className="checkbox"><input type="checkbox" checked={includeEnded} onChange={(e) => setIncludeEnded(e.target.checked)} /> Mostrar encerradas</label>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={series.length === 0} emptyText="Nenhuma recorrência cadastrada.">
        <div className="table-wrap">
          <table className="table">
            <caption className="sr-only">Recorrências</caption>
            <thead><tr><th scope="col">Descrição</th><th scope="col">Frequência</th><th scope="col">Início</th><th scope="col">Término</th><th scope="col">Conta / categoria</th><th scope="col" className="num">Valor</th><th scope="col"><span className="sr-only">Ações</span></th></tr></thead>
            <tbody>
              {series.map((s) => {
                const [label, unit] = FREQ[s.frequency] ?? ['', ''];
                return (
                  <tr key={s.id} className={s.status === 'ENDED' ? 'row--muted' : ''}>
                    <th scope="row"><Link to={`/transactions?series=${s.id}`}>{s.description}</Link>{s.status === 'ENDED' && <span className="badge"> Encerrada</span>}</th>
                    <td>{s.interval === 1 ? label : `A cada ${s.interval} ${unit}`}</td>
                    <td>{formatDate(s.startDate)}</td>
                    <td>{s.endType === 'NEVER' ? 'Sem término' : s.endType === 'UNTIL_DATE' ? `Até ${formatDate(s.untilDate)}` : `${s.occurrenceCount} ocorrências`}</td>
                    <td>{s.account.name} · {s.category.name}</td>
                    <td className="num"><Money value={signedAmount(s.type, s.amount)} currency={s.currency} signed flow /></td>
                    <td className="actions">
                      {canWrite && s.status === 'ACTIVE' && (
                        <button type="button" className="link-button" onClick={() => setEnding({ id: s.id, version: s.version, description: s.description })}>
                          Encerrar<span className="sr-only"> {s.description}</span>
                        </button>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </DataState>
      <TransactionForm open={form} onClose={() => setForm(false)} />
      <Dialog open={!!ending} onClose={() => setEnding(null)} title={`Encerrar "${ending?.description ?? ''}"`}>
        {ending && (
          <form className="form-grid" onSubmit={async (e) => {
            e.preventDefault();
            const r = await end({ variables: { input: { seriesId: ending.id, expectedVersion: ending.version, lastDate } } });
            const err = payloadErrorMessage(r.data?.endRecurringSeries.errors as PayloadError[] | null);
            toast.show(err ? { message: err, tone: 'error' } : { message: 'Recorrência encerrada. Ocorrências previstas após a data foram canceladas.' });
            if (!err) setEnding(null);
          }}>
            <Field label="Última data" htmlFor="end-date" hint="Ocorrências previstas depois desta data são canceladas; as efetivadas são mantidas.">
              <DatePicker id="end-date" value={lastDate} onChange={setLastDate} clearable={false} />
            </Field>
            <div className="form-actions span-2">
              <button type="button" className="secondary" onClick={() => setEnding(null)}>Voltar</button>
              <button type="submit" className="danger" disabled={busy}>Encerrar</button>
            </div>
          </form>
        )}
      </Dialog>
    </>
  );
}
