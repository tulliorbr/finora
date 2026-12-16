import { useEffect, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router';
import { useMutation, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import type { ImportDetailQuery, ImportRowClassification } from '../gql/graphql';
import { DataState, Field, Money, PageHeader } from '../components/ui';
import { CategoryOptionsQuery, payloadErrorMessage, type PayloadError } from '../features/queries';
import { CategorySelect } from '../features/CategorySelect';
import { useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { formatDate, formatDateTime } from '../lib/dates';
import { sign } from '../lib/money';
import { errorMessage } from '../apollo/client';
import { t } from '../i18n/pt-BR';

const ImportQuery = graphql(`
  query ImportDetail($id: UUID!, $classes: [ImportRowClassification!], $after: String) {
    import(id: $id) {
      id status fileName rowCount importedCount error version expiresAt completedAt
      account { id name currency }
      detected { encoding separator hasHeader header columnCount sample }
      mapping { dateColumn dateFormat amountColumn creditColumn debitColumn decimalSeparator thousandsSeparator descriptionColumns externalIdColumn invertSign skipRows hasHeader }
      summary { total new duplicates possibleDuplicates invalid included includedInflows includedOutflows imported }
      rows(classification: $classes, first: 100, after: $after) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes { id lineNumber date amount description classification include error categoryId matchedTransactionId }
      }
    }
  }
`);

const SetMapping = graphql(`mutation SetImportMapping($input: SetImportMappingInput!) { setImportMapping(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }`);
const UpdateRows = graphql(`mutation UpdateImportRows($input: UpdateImportRowsInput!) { updateImportRows(input: $input) { importBatch { id version } errors { __typename ... on Error { code message } } } }`);
const Confirm = graphql(`mutation ConfirmImport($input: ConfirmImportInput!) { confirmImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }`);
const CancelImport = graphql(`mutation CancelImport($input: CancelImportInput!) { cancelImport(input: $input) { importBatch { id status version } errors { __typename ... on Error { code message } } } }`);

const BUSY = new Set(['UPLOADED', 'VALIDATING', 'IMPORTING']);
const TABS: ImportRowClassification[] = ['NEW', 'POSSIBLE_DUPLICATE', 'DUPLICATE', 'INVALID'];
type Batch = NonNullable<ImportDetailQuery['import']>;

export default function ImportDetail() {
  const { id = '' } = useParams();
  const [tab, setTab] = useState<ImportRowClassification>('NEW');
  const { data, loading, error, refetch, startPolling, stopPolling } = useQuery(ImportQuery, { variables: { id, classes: [tab] }, fetchPolicy: 'cache-and-network' });
  const batch = data?.import;
  const busy = batch ? BUSY.has(batch.status) : false;

  // Jobs run in the background: poll while the batch is processing.
  useEffect(() => {
    if (busy) startPolling(1000); else stopPolling();
    return () => stopPolling();
  }, [busy, startPolling, stopPolling]);

  return (
    <>
      <p><Link to="/imports">← Importações</Link></p>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={!loading && !batch} emptyText="Importação não encontrada.">
        {batch && (
          <>
            <PageHeader title={batch.fileName} subtitle={<>{batch.account.name} · <strong>{t.importStatus[batch.status]}</strong></>} />
            {busy && <p className="state" role="status" aria-live="polite"><span className="spinner" aria-hidden="true" /> {batch.status === 'IMPORTING' ? 'Lançando as movimentações…' : 'Processando o arquivo…'}</p>}
            {batch.status === 'FAILED' && <p role="alert" className="alert alert--error">A importação falhou: {batch.error ?? 'erro desconhecido'}. Nenhuma movimentação foi lançada.</p>}
            {batch.status === 'EXPIRED' && <p className="alert alert--warn">Esta importação expirou sem confirmação. Envie o arquivo novamente.</p>}
            {batch.status === 'CANCELLED' && <p className="alert alert--info">Importação cancelada.</p>}
            {batch.status === 'COMPLETED' && (
              <p className="alert alert--success" role="status">
                Importação concluída: {batch.summary.imported} movimentações lançadas em {formatDateTime(batch.completedAt)}. <Link to={`/accounts/${batch.account.id}`}>Ver extrato</Link>
              </p>
            )}
            {batch.detected && (
              <p className="muted small">Detectado: codificação {batch.detected.encoding}, separador “{batch.detected.separator === '\t' ? 'tab' : batch.detected.separator}”, {batch.detected.columnCount} colunas{batch.detected.hasHeader ? ', com cabeçalho' : ''}.</p>
            )}
            {batch.status === 'PARSED' && <MappingForm batch={batch} />}
            {(batch.status === 'PREVIEW_READY' || batch.status === 'COMPLETED') && <Preview batch={batch} tab={tab} setTab={setTab} />}
          </>
        )}
      </DataState>
    </>
  );
}

const col = (v: string) => (v === '' ? null : Number(v));

function MappingForm({ batch }: { batch: Batch }) {
  const toast = useToast();
  const d = batch.detected!;
  const m = batch.mapping;
  const header = d.hasHeader ? d.header : d.header.map((_, i) => `Coluna ${i + 1}`);
  const columns = Array.from({ length: d.columnCount }, (_, i) => ({ i, label: header[i] || `Coluna ${i + 1}` }));
  const guess = (re: RegExp) => String(columns.find((c) => re.test(c.label.toLowerCase()))?.i ?? '');
  const [dateColumn, setDateColumn] = useState(String(m?.dateColumn ?? guess(/data|date/)));
  const [dateFormat, setDateFormat] = useState(m?.dateFormat ?? 'dd/MM/yyyy');
  const [mode, setMode] = useState<'single' | 'split'>(m?.creditColumn != null ? 'split' : 'single');
  const [amountColumn, setAmountColumn] = useState(String(m?.amountColumn ?? guess(/valor|amount|quantia/)));
  const [creditColumn, setCreditColumn] = useState(String(m?.creditColumn ?? guess(/cr[eé]dito|entrada/)));
  const [debitColumn, setDebitColumn] = useState(String(m?.debitColumn ?? guess(/d[eé]bito|sa[ií]da/)));
  const [descriptionColumn, setDescriptionColumn] = useState(String(m?.descriptionColumns[0] ?? guess(/descri|hist|memo/)));
  const [externalIdColumn, setExternalIdColumn] = useState(String(m?.externalIdColumn ?? ''));
  const [decimalSeparator, setDecimalSeparator] = useState(m?.decimalSeparator ?? ',');
  const [invertSign, setInvertSign] = useState(m?.invertSign ?? false);
  const [saveProfile, setSaveProfile] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [setMapping, { loading }] = useMutation(SetMapping, { refetchQueries: 'active' });

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    try {
      const r = await setMapping({ variables: { input: {
        importId: batch.id, expectedVersion: batch.version, saveProfile,
        mapping: {
          dateColumn: col(dateColumn) ?? 0, dateFormat,
          amountColumn: mode === 'single' ? col(amountColumn) : null,
          creditColumn: mode === 'split' ? col(creditColumn) : null,
          debitColumn: mode === 'split' ? col(debitColumn) : null,
          decimalSeparator, thousandsSeparator: decimalSeparator === ',' ? '.' : ',',
          descriptionColumns: descriptionColumn === '' ? [] : [Number(descriptionColumn)],
          externalIdColumn: col(externalIdColumn), invertSign,
        },
      } } });
      const err = payloadErrorMessage(r.data?.setImportMapping.errors as PayloadError[] | null);
      if (err) setError(err); else toast.show({ message: 'Mapeamento salvo. Validando as linhas…' });
    } catch (ex) {
      setError(errorMessage(ex));
    }
  };

  const select = (id: string, value: string, set: (v: string) => void, optional = false) => (
    <select id={id} value={value} onChange={(e) => set(e.target.value)}>
      {optional && <option value="">Nenhuma</option>}
      {!optional && value === '' && <option value="">Selecione…</option>}
      {columns.map((c) => <option key={c.i} value={c.i}>{c.label}</option>)}
    </select>
  );

  return (
    <section className="card">
      <h2>Mapeamento de colunas</h2>
      <div className="table-wrap">
        <table className="table table--compact">
          <caption>Amostra do arquivo</caption>
          <thead><tr>{columns.map((c) => <th key={c.i} scope="col">{c.label}</th>)}</tr></thead>
          <tbody>{d.sample.slice(0, 5).map((r, i) => <tr key={i}>{columns.map((c) => <td key={c.i}>{r[c.i] ?? ''}</td>)}</tr>)}</tbody>
        </table>
      </div>
      <form className="form-grid" onSubmit={submit} noValidate>
        {error && <p role="alert" className="alert alert--error span-2">{error}</p>}
        <Field label="Coluna da data" htmlFor="map-date">{select('map-date', dateColumn, setDateColumn)}</Field>
        <Field label="Formato da data" htmlFor="map-fmt">
          <select id="map-fmt" value={dateFormat} onChange={(e) => setDateFormat(e.target.value)}>
            <option value="dd/MM/yyyy">dd/MM/aaaa</option><option value="yyyy-MM-dd">aaaa-MM-dd</option><option value="dd/MM/yy">dd/MM/aa</option><option value="MM/dd/yyyy">MM/dd/aaaa</option>
          </select>
        </Field>
        <fieldset className="segmented span-2">
          <legend>Valores</legend>
          <label><input type="radio" checked={mode === 'single'} onChange={() => setMode('single')} /> Uma coluna com sinal</label>
          <label><input type="radio" checked={mode === 'split'} onChange={() => setMode('split')} /> Colunas separadas de crédito e débito</label>
        </fieldset>
        {mode === 'single'
          ? <Field label="Coluna do valor" htmlFor="map-amount">{select('map-amount', amountColumn, setAmountColumn)}</Field>
          : <>
            <Field label="Coluna de crédito (entradas)" htmlFor="map-credit">{select('map-credit', creditColumn, setCreditColumn)}</Field>
            <Field label="Coluna de débito (saídas)" htmlFor="map-debit">{select('map-debit', debitColumn, setDebitColumn)}</Field>
          </>}
        <Field label="Separador decimal" htmlFor="map-dec">
          <select id="map-dec" value={decimalSeparator} onChange={(e) => setDecimalSeparator(e.target.value)}><option value=",">Vírgula (1.234,56)</option><option value=".">Ponto (1,234.56)</option></select>
        </Field>
        <Field label="Coluna da descrição" htmlFor="map-desc">{select('map-desc', descriptionColumn, setDescriptionColumn)}</Field>
        <Field label="Identificador da transação (opcional)" htmlFor="map-ext" hint="Melhora a detecção de duplicadas.">{select('map-ext', externalIdColumn, setExternalIdColumn, true)}</Field>
        <label className="checkbox span-2"><input type="checkbox" checked={invertSign} onChange={(e) => setInvertSign(e.target.checked)} /> Inverter sinal (faturas de cartão que mostram compras como positivas)</label>
        <label className="checkbox span-2"><input type="checkbox" checked={saveProfile} onChange={(e) => setSaveProfile(e.target.checked)} /> Lembrar este mapeamento para arquivos com o mesmo layout</label>
        <div className="form-actions span-2"><button type="submit" disabled={loading}>Validar linhas</button></div>
      </form>
    </section>
  );
}

function Preview({ batch, tab, setTab }: { batch: Batch; tab: ImportRowClassification; setTab: (t: ImportRowClassification) => void }) {
  const toast = useToast();
  const { canWrite } = useWorkspace();
  const categories = useQuery(CategoryOptionsQuery);
  const [updateRows] = useMutation(UpdateRows, { refetchQueries: 'active' });
  const [confirm, { loading: confirming }] = useMutation(Confirm, { refetchQueries: 'active' });
  const [cancel] = useMutation(CancelImport, { refetchQueries: 'active' });
  const [confirmKey] = useState(() => crypto.randomUUID());
  const s = batch.summary;
  const editable = batch.status === 'PREVIEW_READY' && canWrite;
  const counts: Record<ImportRowClassification, number> = { NEW: s.new, POSSIBLE_DUPLICATE: s.possibleDuplicates, DUPLICATE: s.duplicates, INVALID: s.invalid };
  const cur = batch.account.currency;

  const change = async (rowId: string, patch: { include?: boolean; categoryId?: string }) => {
    try {
      const r = await updateRows({ variables: { input: { importId: batch.id, expectedVersion: batch.version, rows: [{ rowId, ...patch }] } } });
      const err = payloadErrorMessage(r.data?.updateImportRows.errors as PayloadError[] | null);
      if (err) toast.show({ message: err, tone: 'error' });
    } catch (e) {
      toast.show({ message: errorMessage(e), tone: 'error' });
    }
  };

  const doConfirm = async () => {
    const r = await confirm({ variables: { input: { importId: batch.id, expectedVersion: batch.version, idempotencyKey: confirmKey } } });
    const err = payloadErrorMessage(r.data?.confirmImport.errors as PayloadError[] | null);
    toast.show(err ? { message: err, tone: 'error' } : { message: 'Importação confirmada. Lançando…' });
  };

  return (
    <section>
      <dl className="summary">
        <div><dt>Linhas</dt><dd>{s.total}</dd></div>
        <div><dt>Selecionadas</dt><dd>{s.included}</dd></div>
        <div><dt>Entradas</dt><dd><Money value={s.includedInflows} currency={cur} signed flow /></dd></div>
        <div><dt>Saídas</dt><dd><Money value={s.includedOutflows} currency={cur} signed flow /></dd></div>
      </dl>
      <div className="tabs" role="tablist" aria-label="Classificação das linhas">
        {TABS.map((k) => (
          <button key={k} type="button" role="tab" aria-selected={tab === k} className={tab === k ? 'tab tab--active' : 'tab'} onClick={() => setTab(k)}>
            {t.importClass[k]} ({counts[k]})
          </button>
        ))}
      </div>
      <div className="table-wrap" role="tabpanel">
        <table className="table">
          <thead><tr><th scope="col">Incluir</th><th scope="col">Linha</th><th scope="col">Data</th><th scope="col">Descrição</th><th scope="col">Categoria</th><th scope="col" className="num">Valor</th></tr></thead>
          <tbody>
            {batch.rows.nodes.length === 0 && <tr><td colSpan={6} className="muted">Nenhuma linha nesta aba.</td></tr>}
            {batch.rows.nodes.map((r) => (
              <tr key={r.id} className={r.include ? '' : 'row--muted'}>
                <td>
                  <input type="checkbox" checked={r.include} disabled={!editable || r.classification === 'INVALID'} aria-label={`Incluir linha ${r.lineNumber}`}
                    onChange={(e) => void change(r.id, { include: e.target.checked })} />
                </td>
                <td>{r.lineNumber}</td>
                <td>{formatDate(r.date)}</td>
                <td>{r.description ?? '—'}{r.error && <span className="field__error small"> · {r.error}</span>}{r.matchedTransactionId && <> · <Link to={`/transactions/${r.matchedTransactionId}`}>ver existente</Link></>}</td>
                <td>
                  {r.amount && r.classification !== 'INVALID' ? (
                    <CategorySelect aria-label={`Categoria da linha ${r.lineNumber}`} disabled={!editable} categories={categories.data?.categories ?? []}
                      kind={sign(r.amount) > 0 ? 'INCOME' : 'EXPENSE'} value={r.categoryId ?? ''} onChange={(e) => void change(r.id, { categoryId: e.target.value })} />
                  ) : '—'}
                </td>
                <td className="num">{r.amount ? <Money value={r.amount} currency={cur} signed flow /> : '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {batch.rows.totalCount > batch.rows.nodes.length && <p className="muted small">Mostrando {batch.rows.nodes.length} de {batch.rows.totalCount} linhas.</p>}
      {editable && (
        <div className="form-actions">
          <button type="button" className="secondary" onClick={async () => {
            const r = await cancel({ variables: { input: { importId: batch.id, expectedVersion: batch.version } } });
            const err = payloadErrorMessage(r.data?.cancelImport.errors as PayloadError[] | null);
            toast.show(err ? { message: err, tone: 'error' } : { message: 'Importação cancelada.' });
          }}>Cancelar importação</button>
          <button type="button" disabled={confirming || s.included === 0} onClick={() => void doConfirm()}>Confirmar {s.included} movimentações</button>
        </div>
      )}
    </section>
  );
}
