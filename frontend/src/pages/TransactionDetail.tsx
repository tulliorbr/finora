import { useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router';
import { useMutation, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import type { TransactionDetailQuery } from '../gql/graphql';
import { DataState, Dialog, Field, Money, PageHeader, StatusBadge } from '../components/ui';
import { useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { AccountOptionsQuery, CategoryOptionsQuery, payloadErrorMessage, type PayloadError } from '../features/queries';
import { CategorySelect } from '../features/CategorySelect';
import { formatDate, formatDateTime, todayIn } from '../lib/dates';
import { parseMoneyInput, sign, signedAmount, toInputValue } from '../lib/money';
import { nodesOf } from '../lib/graph';
import { errorMessage } from '../apollo/client';
import { t } from '../i18n/pt-BR';

const TransactionQuery = graphql(`
  query TransactionDetail($id: UUID!) {
    transaction(id: $id) {
      id type status description notes amount reversedAmount netAmount currency competenceDate dueDate settlementDate cancelReason
      origin version isOverdue createdAt occurrenceIndex isSeriesException
      account { id name } destinationAccount { id name } category { id name kind } series { id description frequency }
      createdBy { displayName }
      entries { id type effectiveDate competenceDate reason createdAt postings { target amount } }
    }
  }
`);

const Settle = graphql(`mutation SettleTransaction($input: SettleTransactionInput!) { settleTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }`);
const Cancel = graphql(`mutation CancelTransaction($input: CancelTransactionInput!) { cancelTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }`);
const Reverse = graphql(`mutation ReverseTransaction($input: ReverseTransactionInput!) { reverseTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }`);
const Adjust = graphql(`mutation AdjustTransaction($input: AdjustTransactionInput!) { adjustTransaction(input: $input) { transaction { id status version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }`);
const Reclassify = graphql(`mutation ReclassifyTransaction($input: ReclassifyTransactionInput!) { reclassifyTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }`);
const Update = graphql(`mutation UpdateTransaction($input: UpdateTransactionInput!) { updateTransaction(input: $input) { transaction { id version } errors { __typename ... on Error { code message } ... on ConcurrencyConflictError { currentVersion } } } }`);

const ENTRY: Record<string, string> = {
  OPENING: 'Abertura', OPENING_ADJUSTMENT: 'Ajuste de abertura', SETTLEMENT: 'Liquidação', REVERSAL: 'Estorno',
  ADJUSTMENT_REVERSAL: 'Anulação para ajuste', ADJUSTMENT: 'Ajuste', RECLASSIFICATION: 'Reclassificação',
};

type Tx = NonNullable<TransactionDetailQuery['transaction']>;
type Action = 'settle' | 'cancel' | 'correct' | 'edit' | null;

export default function TransactionDetail() {
  const { id = '' } = useParams();
  const { canWrite } = useWorkspace();
  const [action, setAction] = useState<Action>(null);
  const { data, loading, error, refetch } = useQuery(TransactionQuery, { variables: { id } });
  const tx = data?.transaction;
  const settledLike = tx && (tx.status === 'SETTLED' || tx.status === 'PARTIALLY_REVERSED');

  return (
    <>
      <p><Link to="/transactions">← Movimentações</Link></p>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={!loading && !tx} emptyText="Movimentação não encontrada.">
        {tx && (
          <>
            <PageHeader title={tx.description} subtitle={<><StatusBadge status={tx.status} overdue={tx.isOverdue} /> · {t.type[tx.type]}</>}
              actions={canWrite && <>
                {tx.status === 'PLANNED' && <button type="button" onClick={() => setAction('settle')}>Liquidar</button>}
                {tx.status === 'PLANNED' && <button type="button" className="secondary" onClick={() => setAction('edit')}>Editar</button>}
                {tx.status === 'PLANNED' && <button type="button" className="secondary" onClick={() => setAction('cancel')}>Cancelar</button>}
                {settledLike && <button type="button" onClick={() => setAction('correct')}>Corrigir</button>}
                {tx.status !== 'PLANNED' && tx.status !== 'CANCELLED' && <button type="button" className="secondary" onClick={() => setAction('edit')}>Editar descrição</button>}
              </>} />
            <dl className="details">
              <div><dt>Valor</dt><dd>{tx.type === 'TRANSFER' ? <Money value={tx.amount} currency={tx.currency} /> : <Money value={signedAmount(tx.type, tx.amount)} currency={tx.currency} signed flow />}</dd></div>
              {sign(tx.reversedAmount) !== 0 && <div><dt>Estornado</dt><dd><Money value={tx.reversedAmount} currency={tx.currency} neutral /> · líquido <Money value={tx.netAmount} currency={tx.currency} /></dd></div>}
              <div><dt>{tx.type === 'TRANSFER' ? 'Origem → destino' : 'Conta'}</dt><dd>{tx.account.name}{tx.destinationAccount && <> → {tx.destinationAccount.name}</>}</dd></div>
              {tx.category && <div><dt>Categoria</dt><dd>{tx.category.name}</dd></div>}
              <div><dt>Competência</dt><dd>{formatDate(tx.competenceDate)}</dd></div>
              <div><dt>Vencimento</dt><dd>{formatDate(tx.dueDate)}</dd></div>
              <div><dt>Liquidação</dt><dd>{formatDate(tx.settlementDate)}</dd></div>
              {tx.series && <div><dt>Recorrência</dt><dd>{tx.series.description} · ocorrência {tx.occurrenceIndex}{tx.isSeriesException && ' (alterada)'}</dd></div>}
              {tx.notes && <div><dt>Observações</dt><dd>{tx.notes}</dd></div>}
              {tx.cancelReason && <div><dt>Motivo do cancelamento</dt><dd>{tx.cancelReason}</dd></div>}
              <div><dt>Criada</dt><dd>{formatDateTime(tx.createdAt)} por {tx.createdBy.displayName}</dd></div>
            </dl>
            <section className="card" aria-labelledby="timeline">
              <h2 id="timeline">Histórico de lançamentos</h2>
              <p className="muted small">Lançamentos são imutáveis: correções aparecem como novos lançamentos compensatórios.</p>
              {tx.entries.length === 0 ? <p className="muted">Nenhum lançamento: movimentações previstas ainda não afetam saldos.</p> : (
                <ol className="timeline">
                  {tx.entries.map((e) => (
                    <li key={e.id}>
                      <strong>{ENTRY[e.type]}</strong> · {formatDate(e.effectiveDate)}{' '}
                      <span className="muted small">(competência {formatDate(e.competenceDate)}; registrado {formatDateTime(e.createdAt)})</span>
                      {e.reason && <p className="small">Motivo: {e.reason}</p>}
                      <ul className="postings">
                        {e.postings.map((p, i) => (
                          <li key={i}>
                            <span>{p.target}</span>
                            <span className="muted small">{sign(p.amount) < 0 ? 'crédito' : 'débito'}</span>
                            <Money value={p.amount} currency={tx.currency} signed />
                          </li>
                        ))}
                      </ul>
                    </li>
                  ))}
                </ol>
              )}
            </section>
            <ActionDialog action={action} onClose={() => setAction(null)} tx={tx} />
          </>
        )}
      </DataState>
    </>
  );
}

const TITLES: Record<Exclude<Action, null>, string> = {
  settle: 'Liquidar movimentação', cancel: 'Cancelar movimentação', correct: 'Corrigir movimentação', edit: 'Editar movimentação',
};

function ActionDialog({ action, onClose, tx }: { action: Action; onClose: () => void; tx: Tx }) {
  return (
    <Dialog open={!!action} onClose={onClose} title={action ? TITLES[action] : ''} wide={action === 'correct'}>
      {action === 'settle' && <SettleForm tx={tx} onDone={onClose} />}
      {action === 'cancel' && <CancelForm tx={tx} onDone={onClose} />}
      {action === 'correct' && <CorrectForm tx={tx} onDone={onClose} />}
      {action === 'edit' && <EditForm tx={tx} onDone={onClose} />}
    </Dialog>
  );
}

/** Idempotency key fixed per dialog (UI-05); payload errors and conflicts surfaced (UI-06); double submit blocked. */
function useSubmit(onDone: () => void, success: string) {
  const toast = useToast();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [key] = useState(() => crypto.randomUUID());
  const run = async (fn: (key: string) => Promise<readonly PayloadError[] | null | undefined>) => {
    if (busy) return;
    setBusy(true);
    setError(null);
    try {
      const msg = payloadErrorMessage(await fn(key));
      if (msg) setError(msg);
      else { toast.show({ message: success }); onDone(); }
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  };
  return { error, busy, run };
}

const invalid = (message: string): PayloadError[] => [{ __typename: 'ValidationError', message }];

function SettleForm({ tx, onDone }: { tx: Tx; onDone: () => void }) {
  const { workspace } = useWorkspace();
  const today = todayIn(workspace.timeZone);
  const accounts = useQuery(AccountOptionsQuery);
  const [settle] = useMutation(Settle, { refetchQueries: 'active' });
  const [date, setDate] = useState(today);
  const [amount, setAmount] = useState(toInputValue(tx.amount));
  const [accountId, setAccountId] = useState(tx.account.id);
  const { error, busy, run } = useSubmit(onDone, 'Movimentação liquidada.');
  const parsed = parseMoneyInput(amount);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    void run(async (k) => {
      if (!parsed.ok) return invalid(parsed.error);
      const r = await settle({ variables: { input: { idempotencyKey: k, transactionId: tx.id, expectedVersion: tx.version, settlementDate: date, amount: parsed.value, accountId: tx.type === 'TRANSFER' ? null : accountId } } });
      return r.data?.settleTransaction.errors as PayloadError[];
    });
  };
  return (
    <form className="form-grid" noValidate onSubmit={submit}>
      {error && <p role="alert" className="alert alert--error span-2">{error}</p>}
      <Field label="Data do pagamento" htmlFor="st-date"><input id="st-date" type="date" max={today} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
      <Field label="Valor pago" htmlFor="st-amount" error={parsed.ok ? undefined : parsed.error} hint="Pode ser diferente do previsto (juros, desconto).">
        <input id="st-amount" inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />
      </Field>
      {tx.type !== 'TRANSFER' && (
        <Field label="Conta" htmlFor="st-account">
          <select id="st-account" value={accountId} onChange={(e) => setAccountId(e.target.value)}>
            {nodesOf(accounts.data?.accounts).map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
          </select>
        </Field>
      )}
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={onDone}>Voltar</button>
        <button type="submit" disabled={busy}>Confirmar liquidação</button>
      </div>
    </form>
  );
}

function CancelForm({ tx, onDone }: { tx: Tx; onDone: () => void }) {
  const [cancel] = useMutation(Cancel, { refetchQueries: 'active' });
  const [reason, setReason] = useState('');
  const { error, busy, run } = useSubmit(onDone, 'Movimentação cancelada.');
  const submit = (e: FormEvent) => {
    e.preventDefault();
    void run(async (k) => (await cancel({ variables: { input: { idempotencyKey: k, transactionId: tx.id, expectedVersion: tx.version, reason: reason || null } } })).data?.cancelTransaction.errors as PayloadError[]);
  };
  return (
    <form className="form-grid" noValidate onSubmit={submit}>
      {error && <p role="alert" className="alert alert--error span-2">{error}</p>}
      <p className="span-2">A movimentação prevista deixa de contar nas projeções e continua visível no histórico como cancelada.</p>
      <Field label="Motivo (opcional)" htmlFor="cn-reason"><input id="cn-reason" value={reason} onChange={(e) => setReason(e.target.value)} /></Field>
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={onDone}>Voltar</button>
        <button type="submit" className="danger" disabled={busy}>Cancelar movimentação</button>
      </div>
    </form>
  );
}

/** J6: asks what happened and picks reversal, adjustment or reclassification. */
function CorrectForm({ tx, onDone }: { tx: Tx; onDone: () => void }) {
  const { workspace } = useWorkspace();
  const today = todayIn(workspace.timeZone);
  const accounts = useQuery(AccountOptionsQuery);
  const categories = useQuery(CategoryOptionsQuery);
  const [kind, setKind] = useState<'reverse' | 'adjust' | 'reclassify' | null>(null);
  const [reverse] = useMutation(Reverse, { refetchQueries: 'active' });
  const [adjust] = useMutation(Adjust, { refetchQueries: 'active' });
  const [reclassify] = useMutation(Reclassify, { refetchQueries: 'active' });
  const [amount, setAmount] = useState(toInputValue(tx.netAmount));
  const [date, setDate] = useState(today);
  const [reason, setReason] = useState('');
  const [accountId, setAccountId] = useState(tx.account.id);
  const [categoryId, setCategoryId] = useState(tx.category?.id ?? '');
  const success = kind === 'reverse' ? 'Estorno registrado.' : kind === 'adjust' ? 'Ajuste registrado.' : 'Categoria corrigida.';
  const { error, busy, run } = useSubmit(onDone, success);
  const parsed = parseMoneyInput(amount);

  if (!kind) {
    return (
      <div className="choices">
        <p>O que aconteceu?</p>
        <button type="button" className="choice" onClick={() => setKind('reverse')}>
          <strong>O dinheiro voltou / a compra foi cancelada</strong>
          <span>Registra um estorno (total ou parcial). O lançamento original é mantido.</span>
        </button>
        {/* BR-010-20: adjustment only while nothing was reversed. */}
        {tx.status === 'SETTLED' ? (
          <button type="button" className="choice" onClick={() => setKind('adjust')}>
            <strong>Registrei errado (valor, conta ou data)</strong>
            <span>Anula o lançamento e registra o correto. Relatórios de períodos passados podem mudar.</span>
          </button>
        ) : (
          <p className="muted small">Movimentações com estorno não podem ser ajustadas. Para corrigir, estorne o saldo restante e registre uma nova movimentação.</p>
        )}
        {tx.type !== 'TRANSFER' && (
          <button type="button" className="choice" onClick={() => setKind('reclassify')}>
            <strong>A categoria está errada</strong>
            <span>Move o valor para outra categoria sem alterar o saldo das contas.</span>
          </button>
        )}
      </div>
    );
  }

  const submit = (e: FormEvent) => {
    e.preventDefault();
    void run(async (k) => {
      const base = { idempotencyKey: k, transactionId: tx.id, expectedVersion: tx.version };
      if (kind === 'reclassify') {
        return (await reclassify({ variables: { input: { ...base, categoryId, reason: reason || null } } })).data?.reclassifyTransaction.errors as PayloadError[];
      }
      if (!parsed.ok) return invalid(parsed.error);
      if (kind === 'reverse') {
        return (await reverse({ variables: { input: { ...base, amount: parsed.value, reversalDate: date, reason } } })).data?.reverseTransaction.errors as PayloadError[];
      }
      return (await adjust({ variables: { input: { ...base, amount: parsed.value, accountId, settlementDate: date, reason } } })).data?.adjustTransaction.errors as PayloadError[];
    });
  };

  return (
    <form className="form-grid" noValidate onSubmit={submit}>
      {error && <p role="alert" className="alert alert--error span-2">{error}</p>}
      {kind === 'reverse' && <>
        <Field label="Valor a estornar" htmlFor="rv-amount" error={parsed.ok ? undefined : parsed.error} hint={`Máximo: ${toInputValue(tx.netAmount)}`}>
          <input id="rv-amount" inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />
        </Field>
        <Field label="Data do estorno" htmlFor="rv-date"><input id="rv-date" type="date" max={today} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
      </>}
      {kind === 'adjust' && <>
        <p className="alert alert--warn span-2">Se a data mudar, o ajuste altera relatórios de períodos já fechados.</p>
        <Field label="Valor correto" htmlFor="aj-amount" error={parsed.ok ? undefined : parsed.error}>
          <input id="aj-amount" inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />
        </Field>
        <Field label="Data correta" htmlFor="aj-date"><input id="aj-date" type="date" max={today} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
        <Field label="Conta correta" htmlFor="aj-account">
          <select id="aj-account" value={accountId} onChange={(e) => setAccountId(e.target.value)}>
            {nodesOf(accounts.data?.accounts).map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
          </select>
        </Field>
      </>}
      {kind === 'reclassify' && (
        <Field label="Nova categoria" htmlFor="rc-cat">
          <CategorySelect id="rc-cat" categories={categories.data?.categories ?? []} kind={tx.category?.kind ?? 'EXPENSE'} value={categoryId} onChange={(e) => setCategoryId(e.target.value)} />
        </Field>
      )}
      <Field label={kind === 'reclassify' ? 'Motivo (opcional)' : 'Motivo'} htmlFor="cr-reason">
        <input id="cr-reason" value={reason} onChange={(e) => setReason(e.target.value)} aria-required={kind !== 'reclassify'} />
      </Field>
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={() => setKind(null)}>Voltar</button>
        <button type="submit" disabled={busy || (kind !== 'reclassify' && reason.trim() === '')}>
          {kind === 'reverse' ? 'Registrar estorno' : kind === 'adjust' ? 'Registrar ajuste' : 'Reclassificar'}
        </button>
      </div>
    </form>
  );
}

function EditForm({ tx, onDone }: { tx: Tx; onDone: () => void }) {
  const categories = useQuery(CategoryOptionsQuery);
  const [update] = useMutation(Update, { refetchQueries: 'active' });
  const planned = tx.status === 'PLANNED';
  const [description, setDescription] = useState(tx.description);
  const [notes, setNotes] = useState(tx.notes ?? '');
  const [amount, setAmount] = useState(toInputValue(tx.amount));
  const [dueDate, setDueDate] = useState(tx.dueDate ?? '');
  const [categoryId, setCategoryId] = useState(tx.category?.id ?? '');
  const [scope, setScope] = useState<'THIS' | 'THIS_AND_FUTURE' | 'ALL'>('THIS');
  const { error, busy, run } = useSubmit(onDone, 'Alterações salvas.');
  const parsed = parseMoneyInput(amount);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    void run(async () => {
      if (planned && !parsed.ok) return invalid(parsed.error);
      const extra = planned && parsed.ok
        ? { amount: parsed.value, dueDate: dueDate || null, categoryId: categoryId || null, scope: tx.series ? scope : null }
        : {};
      const r = await update({ variables: { input: { transactionId: tx.id, expectedVersion: tx.version, description, notes, ...extra } } });
      return r.data?.updateTransaction.errors as PayloadError[];
    });
  };
  return (
    <form className="form-grid" noValidate onSubmit={submit}>
      {error && <p role="alert" className="alert alert--error span-2">{error}</p>}
      {!planned && <p className="muted span-2">Em movimentações efetivadas só a descrição e as observações podem ser editadas. Para valores, use "Corrigir".</p>}
      <Field label="Descrição" htmlFor="ed-desc"><input id="ed-desc" value={description} onChange={(e) => setDescription(e.target.value)} /></Field>
      <Field label="Observações" htmlFor="ed-notes"><input id="ed-notes" value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>
      {planned && <>
        <Field label="Valor" htmlFor="ed-amount" error={parsed.ok ? undefined : parsed.error}>
          <input id="ed-amount" inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />
        </Field>
        <Field label="Vencimento" htmlFor="ed-due"><input id="ed-due" type="date" value={dueDate} onChange={(e) => setDueDate(e.target.value)} /></Field>
        {tx.type !== 'TRANSFER' && (
          <Field label="Categoria" htmlFor="ed-cat">
            <CategorySelect id="ed-cat" categories={categories.data?.categories ?? []} kind={tx.category?.kind ?? 'EXPENSE'} value={categoryId} onChange={(e) => setCategoryId(e.target.value)} />
          </Field>
        )}
        {tx.series && (
          <fieldset className="span-2">
            <legend>Aplicar a</legend>
            <label className="checkbox"><input type="radio" name="scope" checked={scope === 'THIS'} onChange={() => setScope('THIS')} /> Somente esta</label>
            <label className="checkbox"><input type="radio" name="scope" checked={scope === 'THIS_AND_FUTURE'} onChange={() => setScope('THIS_AND_FUTURE')} /> Esta e as próximas</label>
            <label className="checkbox"><input type="radio" name="scope" checked={scope === 'ALL'} onChange={() => setScope('ALL')} /> Todas as pendentes</label>
          </fieldset>
        )}
      </>}
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={onDone}>Voltar</button>
        <button type="submit" disabled={busy}>Salvar</button>
      </div>
    </form>
  );
}
