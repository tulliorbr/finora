import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useMutation, useQuery } from '@apollo/client/react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { graphql } from '../gql';
import { DataState, Dialog, Field, Money, PageHeader } from '../components/ui';
import { DatePicker, Select } from '../components/controls';
import { useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { parseMoneyInput } from '../lib/money';
import { todayIn } from '../lib/dates';
import { payloadErrorMessage, type PayloadError } from '../features/queries';
import { errorMessage } from '../apollo/client';
import { nodesOf } from '../lib/graph';
import { t } from '../i18n/pt-BR';

const AccountsQuery = graphql(`
  query Accounts($statuses: [ResourceStatus!]) {
    accounts(first: 100, filter: { statuses: $statuses }) {
      edges { node { id name type currency status currentBalance version openingDate } }
    }
  }
`);

const CreateAccountMutation = graphql(`
  mutation CreateAccount($input: CreateAccountInput!) {
    createAccount(input: $input) {
      financialAccount { id name }
      errors { __typename ... on Error { code message } ... on ValidationError { field } }
    }
  }
`);

const ArchiveAccountMutation = graphql(`
  mutation ArchiveAccount($input: ArchiveAccountInput!) {
    archiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }
  }
`);

const UnarchiveAccountMutation = graphql(`
  mutation UnarchiveAccount($input: UnarchiveAccountInput!) {
    unarchiveAccount(input: $input) { financialAccount { id status version } errors { __typename ... on Error { code message } } }
  }
`);

const ACCOUNT_TYPES = ['CHECKING', 'SAVINGS', 'CASH', 'INVESTMENT', 'CREDIT_CARD', 'OTHER'] as const;

export default function Accounts() {
  const { canWrite, canManage } = useWorkspace();
  const toast = useToast();
  const [params, setParams] = useSearchParams();
  const [showArchived, setShowArchived] = useState(false);
  const { data, loading, error, refetch } = useQuery(AccountsQuery, { variables: { statuses: showArchived ? ['ACTIVE', 'ARCHIVED'] : ['ACTIVE'] } });
  const [archive] = useMutation(ArchiveAccountMutation, { refetchQueries: 'active' });
  const [unarchive] = useMutation(UnarchiveAccountMutation, { refetchQueries: 'active' });
  const accounts = nodesOf(data?.accounts);
  const creating = params.get('new') === '1' || params.get('welcome') === '1';
  const closeForm = () => setParams({});

  return (
    <>
      <PageHeader title={t.nav.accounts} actions={canWrite && <button type="button" onClick={() => setParams({ new: '1' })}>+ Nova conta</button>} />
      {params.get('welcome') === '1' && (
        <p className="alert alert--info">Bem-vindo! Comece cadastrando sua conta principal com o saldo de hoje.</p>
      )}
      <label className="checkbox"><input type="checkbox" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} /> Mostrar arquivadas</label>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={accounts.length === 0} emptyText="Nenhuma conta cadastrada.">
        <div className="table-wrap">
          <table className="table">
            <caption className="sr-only">Contas financeiras</caption>
            <thead><tr><th scope="col">Conta</th><th scope="col">Tipo</th><th scope="col" className="num">Saldo atual</th><th scope="col"><span className="sr-only">Ações</span></th></tr></thead>
            <tbody>
              {accounts.map((a) => (
                <tr key={a.id} className={a.status === 'ARCHIVED' ? 'row--muted' : ''}>
                  <th scope="row"><Link to={`/accounts/${a.id}`}>{a.name}</Link>{a.status === 'ARCHIVED' && <span className="badge"> Arquivada</span>}</th>
                  <td>{t.accountType[a.type]}</td>
                  <td className="num"><Money value={a.currentBalance} currency={a.currency} /></td>
                  <td className="actions">
                    {canManage && a.status === 'ACTIVE' && (
                      <button type="button" className="link-button" onClick={async () => {
                        const r = await archive({ variables: { input: { accountId: a.id, expectedVersion: a.version } } });
                        const err = payloadErrorMessage(r.data?.archiveAccount.errors as PayloadError[] | null);
                        toast.show(err ? { message: err, tone: 'error' } : { message: `Conta "${a.name}" arquivada.` });
                      }}>Arquivar<span className="sr-only"> {a.name}</span></button>
                    )}
                    {canManage && a.status === 'ARCHIVED' && (
                      <button type="button" className="link-button" onClick={async () => {
                        const r = await unarchive({ variables: { input: { accountId: a.id, expectedVersion: a.version } } });
                        const err = payloadErrorMessage(r.data?.unarchiveAccount.errors as PayloadError[] | null);
                        toast.show(err ? { message: err, tone: 'error' } : { message: `Conta "${a.name}" reativada.` });
                      }}>Reativar<span className="sr-only"> {a.name}</span></button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </DataState>
      <Dialog open={creating} onClose={closeForm} title="Nova conta">
        {creating && <AccountForm onDone={closeForm} />}
      </Dialog>
    </>
  );
}

const accountSchema = z.object({
  name: z.string().trim().min(1, 'Informe o nome.').max(80, 'Máximo de 80 caracteres.'),
  type: z.enum(ACCOUNT_TYPES),
  initialBalance: z.string().superRefine((v, ctx) => {
    const r = parseMoneyInput(v === '' ? '0' : v, { allowNegative: true, allowZero: true });
    if (!r.ok) ctx.addIssue({ code: 'custom', message: r.error });
  }),
  openingDate: z.string().min(1, 'Informe a data.'),
});

function AccountForm({ onDone }: { onDone: () => void }) {
  const { workspace } = useWorkspace();
  const toast = useToast();
  const [idempotencyKey] = useState(() => crypto.randomUUID());
  const [serverError, setServerError] = useState<string | null>(null);
  const [create] = useMutation(CreateAccountMutation, { refetchQueries: 'active' });
  const today = todayIn(workspace.timeZone);
  const { register, handleSubmit, control, formState: { errors, isSubmitting } } = useForm({
    resolver: zodResolver(accountSchema),
    defaultValues: { name: '', type: 'CHECKING' as const, initialBalance: '', openingDate: today },
  });
  const onSubmit = handleSubmit(async (v) => {
    setServerError(null);
    const balance = parseMoneyInput(v.initialBalance === '' ? '0' : v.initialBalance, { allowNegative: true, allowZero: true });
    try {
      const r = await create({ variables: { input: { idempotencyKey, name: v.name, type: v.type, initialBalance: balance.ok ? balance.value : '0', openingDate: v.openingDate } } });
      const err = payloadErrorMessage(r.data?.createAccount.errors as PayloadError[] | null);
      if (err) return setServerError(err);
      toast.show({ message: `Conta "${v.name}" criada.` });
      onDone();
    } catch (e) {
      setServerError(errorMessage(e));
    }
  });
  return (
    <form onSubmit={onSubmit} noValidate className="form-grid">
      {serverError && <p role="alert" className="alert alert--error span-2">{serverError}</p>}
      <Field label="Nome" htmlFor="acc-name" error={errors.name?.message}><input id="acc-name" {...register('name')} placeholder="Conta Corrente" /></Field>
      <Field label="Tipo" htmlFor="acc-type">
        <Controller control={control} name="type" render={({ field }) => (
          <Select id="acc-type" value={field.value} onChange={field.onChange} options={ACCOUNT_TYPES.map((k) => ({ value: k, label: t.accountType[k] }))} />
        )} />
      </Field>
      <Field label="Saldo inicial" htmlFor="acc-balance" error={errors.initialBalance?.message} hint="Saldo na data de abertura. Cartão: use valor negativo para fatura em aberto.">
        <input id="acc-balance" inputMode="decimal" {...register('initialBalance')} placeholder="0,00" />
      </Field>
      <Field label="Data de abertura" htmlFor="acc-date" error={errors.openingDate?.message}><Controller control={control} name="openingDate" render={({ field }) => (
        <DatePicker id="acc-date" max={today} value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.openingDate} />
      )} /></Field>
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={onDone}>{t.common.cancel}</button>
        <button type="submit" disabled={isSubmitting}>{isSubmitting ? 'Salvando…' : 'Criar conta'}</button>
      </div>
    </form>
  );
}
