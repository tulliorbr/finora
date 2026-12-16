import { useEffect, useMemo, useState } from 'react';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useMutation, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import { AccountOptionsQuery, CategoryOptionsQuery, payloadErrorMessage, type PayloadError } from './queries';
import { CategorySelect } from './CategorySelect';
import { Dialog, Field } from '../components/ui';
import { DatePicker, Select } from '../components/controls';
import { ChevronDown, ChevronRight } from 'lucide-react';
import { useToast } from '../components/toast';
import { useWorkspace } from '../auth/session';
import { parseMoneyInput, compare } from '../lib/money';
import { todayIn } from '../lib/dates';
import { errorMessage } from '../apollo/client';
import { nodesOf } from '../lib/graph';
import { t } from '../i18n/pt-BR';

const CreateTransactionMutation = graphql(`
  mutation CreateTransaction($input: CreateTransactionInput!) {
    createTransaction(input: $input) {
      transaction { id status amount version type }
      errors { __typename ... on Error { code message } ... on ValidationError { field } }
    }
  }
`);

const CreateTransferMutation = graphql(`
  mutation CreateTransfer($input: CreateTransferInput!) {
    createTransfer(input: $input) {
      transaction { id status amount version type }
      errors { __typename ... on Error { code message } ... on ValidationError { field } }
    }
  }
`);

const CreateSeriesMutation = graphql(`
  mutation CreateRecurringSeries($input: CreateRecurringSeriesInput!) {
    createRecurringSeries(input: $input) {
      recurringSeries { id }
      errors { __typename ... on Error { code message } ... on ValidationError { field } }
    }
  }
`);

export const UndoReverseMutation = graphql(`
  mutation UndoReverse($input: ReverseTransactionInput!) {
    reverseTransaction(input: $input) {
      transaction { id status reversedAmount version }
      errors { __typename ... on Error { code message } }
    }
  }
`);

const UndoCancelMutation = graphql(`
  mutation UndoCancel($input: CancelTransactionInput!) {
    cancelTransaction(input: $input) {
      transaction { id status version }
      errors { __typename ... on Error { code message } }
    }
  }
`);

const money = z.string().superRefine((v, ctx) => {
  const r = parseMoneyInput(v);
  if (!r.ok) ctx.addIssue({ code: 'custom', message: r.error });
});

const schema = z.object({
  type: z.enum(['EXPENSE', 'INCOME', 'TRANSFER']),
  status: z.enum(['SETTLED', 'PLANNED']),
  description: z.string().trim().max(200, 'Máximo de 200 caracteres.'),
  amount: money,
  accountId: z.string().min(1, 'Selecione a conta.'),
  destinationAccountId: z.string(),
  categoryId: z.string(),
  settlementDate: z.string(),
  dueDate: z.string(),
  competenceDate: z.string(),
  notes: z.string().max(1000),
  repeat: z.boolean(),
  frequency: z.enum(['WEEKLY', 'MONTHLY', 'YEARLY']),
  interval: z.coerce.number().int().min(1).max(12),
  endType: z.enum(['NEVER', 'UNTIL_DATE', 'COUNT']),
  untilDate: z.string(),
  occurrenceCount: z.coerce.number().int().min(1).max(120),
}).superRefine((v, ctx) => {
  if (v.type !== 'TRANSFER' && v.description.length === 0) ctx.addIssue({ code: 'custom', path: ['description'], message: 'Informe a descrição.' });
  if (v.type !== 'TRANSFER' && !v.categoryId) ctx.addIssue({ code: 'custom', path: ['categoryId'], message: 'Selecione a categoria.' });
  if (v.type === 'TRANSFER' && !v.destinationAccountId) ctx.addIssue({ code: 'custom', path: ['destinationAccountId'], message: 'Selecione a conta de destino.' });
  if (v.type === 'TRANSFER' && v.destinationAccountId === v.accountId) ctx.addIssue({ code: 'custom', path: ['destinationAccountId'], message: 'Origem e destino devem ser diferentes.' });
  if (v.status === 'SETTLED' && !v.settlementDate) ctx.addIssue({ code: 'custom', path: ['settlementDate'], message: 'Informe a data.' });
  if (v.status === 'PLANNED' && !v.dueDate) ctx.addIssue({ code: 'custom', path: ['dueDate'], message: 'Informe o vencimento.' });
  if (v.repeat && v.endType === 'UNTIL_DATE' && !v.untilDate) ctx.addIssue({ code: 'custom', path: ['untilDate'], message: 'Informe a data final.' });
});

type FormInput = z.input<typeof schema>;
type FormValues = z.output<typeof schema>;

export function TransactionForm({ open, onClose, defaultType = 'EXPENSE', defaultAccountId }: {
  open: boolean; onClose: () => void; defaultType?: 'EXPENSE' | 'INCOME' | 'TRANSFER'; defaultAccountId?: string;
}) {
  return (
    <Dialog open={open} onClose={onClose} title="Nova movimentação" wide>
      {open && <TransactionFormBody onDone={onClose} defaultType={defaultType} defaultAccountId={defaultAccountId} />}
    </Dialog>
  );
}

function TransactionFormBody({ onDone, defaultType, defaultAccountId }: { onDone: () => void; defaultType: FormValues['type']; defaultAccountId?: string }) {
  const { workspace } = useWorkspace();
  const toast = useToast();
  const today = todayIn(workspace.timeZone);
  // UI-05: the idempotency key is created when the form opens and reused on resubmission after a network failure.
  const [idempotencyKey] = useState(() => crypto.randomUUID());
  const [serverError, setServerError] = useState<string | null>(null);
  const [advanced, setAdvanced] = useState(false);
  const accounts = useQuery(AccountOptionsQuery);
  const categories = useQuery(CategoryOptionsQuery);
  const accountList = useMemo(() => nodesOf(accounts.data?.accounts), [accounts.data]);
  const [createTx] = useMutation(CreateTransactionMutation, { refetchQueries: 'active', awaitRefetchQueries: false });
  const [createTransfer] = useMutation(CreateTransferMutation, { refetchQueries: 'active' });
  const [createSeries] = useMutation(CreateSeriesMutation, { refetchQueries: 'active' });
  const [reverse] = useMutation(UndoReverseMutation, { refetchQueries: 'active' });
  const [cancel] = useMutation(UndoCancelMutation, { refetchQueries: 'active' });

  const form = useForm<FormInput, unknown, FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      type: defaultType, status: 'SETTLED', description: '', amount: '', accountId: defaultAccountId ?? '', destinationAccountId: '', categoryId: '',
      settlementDate: today, dueDate: today, competenceDate: '', notes: '', repeat: false, frequency: 'MONTHLY', interval: 1, endType: 'NEVER', untilDate: '', occurrenceCount: 12,
    },
  });
  const { register, handleSubmit, formState: { errors, isSubmitting }, setValue, control } = form;
  const [type, status, repeat, endType, accountId, amountText] = useWatch({ control, name: ['type', 'status', 'repeat', 'endType', 'accountId', 'amount'] });

  useEffect(() => {
    if (!accountId && accountList.length === 1) setValue('accountId', accountList[0]!.id);
  }, [accountId, accountList, setValue]);
  useEffect(() => {
    if (type === 'TRANSFER') setValue('repeat', false);
    setValue('categoryId', '');
  }, [type, setValue]);

  // J5: non-blocking warning when the source would go negative.
  const source = accountList.find((a) => a.id === accountId);
  const parsedAmount = parseMoneyInput(amountText ?? '');
  const goesNegative = type !== 'INCOME' && status === 'SETTLED' && source && parsedAmount.ok && source.type !== 'CREDIT_CARD' && compare(source.currentBalance, parsedAmount.value) < 0;

  const onSubmit = handleSubmit(async (v) => {
    setServerError(null);
    const amount = (parseMoneyInput(v.amount) as { value: string }).value;
    const settled = v.status === 'SETTLED';
    try {
      let created: { id: string; status: string; version: number; type: string } | null | undefined;
      let errs: readonly PayloadError[] | null | undefined;
      if (v.repeat && v.type !== 'TRANSFER') {
        const r = await createSeries({ variables: { input: {
          idempotencyKey, type: v.type, description: v.description, notes: v.notes || null, amount, accountId: v.accountId, categoryId: v.categoryId,
          frequency: v.frequency, interval: v.interval, startDate: v.dueDate, endType: v.endType,
          untilDate: v.endType === 'UNTIL_DATE' ? v.untilDate : null, occurrenceCount: v.endType === 'COUNT' ? v.occurrenceCount : null,
        } } });
        errs = r.data?.createRecurringSeries.errors as PayloadError[] | null;
        if (!errs?.length) {
          toast.show({ message: 'Recorrência criada. As ocorrências aparecem como previstas.' });
          onDone();
          return;
        }
      } else if (v.type === 'TRANSFER') {
        const r = await createTransfer({ variables: { input: {
          idempotencyKey, status: v.status, fromAccountId: v.accountId, toAccountId: v.destinationAccountId, amount,
          description: v.description || null, notes: v.notes || null, competenceDate: v.competenceDate || null,
          dueDate: settled ? null : v.dueDate, settlementDate: settled ? v.settlementDate : null,
        } } });
        created = r.data?.createTransfer.transaction;
        errs = r.data?.createTransfer.errors as PayloadError[] | null;
      } else {
        const r = await createTx({ variables: { input: {
          idempotencyKey, type: v.type, status: v.status, description: v.description, notes: v.notes || null, amount,
          accountId: v.accountId, categoryId: v.categoryId, competenceDate: v.competenceDate || null,
          dueDate: settled ? null : v.dueDate, settlementDate: settled ? v.settlementDate : null,
        } } });
        created = r.data?.createTransaction.transaction;
        errs = r.data?.createTransaction.errors as PayloadError[] | null;
      }
      const message = payloadErrorMessage(errs);
      if (message || !created) {
        setServerError(message ?? 'Não foi possível salvar.');
        return;
      }
      const tx = created;
      onDone();
      toast.show({
        message: `${t.type[tx.type as keyof typeof t.type]} ${tx.status === 'SETTLED' ? 'registrada' : 'prevista registrada'}.`,
        action: {
          // J2: "Desfazer" is a full reversal (never a deletion) for settled; cancellation for planned.
          label: tx.status === 'SETTLED' ? 'Desfazer (estornar)' : 'Desfazer (cancelar)',
          run: async () => {
            const undoKey = crypto.randomUUID();
            const result = tx.status === 'SETTLED'
              ? (await reverse({ variables: { input: { idempotencyKey: undoKey, transactionId: tx.id, expectedVersion: tx.version, reason: 'Desfeito pelo usuário logo após o registro' } } })).data?.reverseTransaction.errors
              : (await cancel({ variables: { input: { idempotencyKey: undoKey, transactionId: tx.id, expectedVersion: tx.version, reason: 'Desfeito pelo usuário' } } })).data?.cancelTransaction.errors;
            const err = payloadErrorMessage(result as PayloadError[] | null);
            toast.show(err ? { message: err, tone: 'error' } : { message: tx.status === 'SETTLED' ? 'Estorno registrado. O lançamento original continua no histórico.' : 'Movimentação cancelada.' });
          },
        },
      });
    } catch (e) {
      setServerError(errorMessage(e)); // same idempotency key on retry (UI-05)
    }
  });

  const categoryKind = type === 'INCOME' ? 'INCOME' : 'EXPENSE';
  return (
    <form onSubmit={onSubmit} noValidate className="form-grid">
      {serverError && <p role="alert" className="alert alert--error span-2">{serverError}</p>}
      <fieldset className="segmented segmented--type span-2">
        <legend>Tipo</legend>
        {(['EXPENSE', 'INCOME', 'TRANSFER'] as const).map((k) => (
          <label key={k}><input type="radio" value={k} {...register('type')} /> {t.type[k]}</label>
        ))}
      </fieldset>
      <fieldset className="segmented span-2">
        <legend>Situação</legend>
        <label><input type="radio" value="SETTLED" {...register('status')} /> Efetivada (já aconteceu)</label>
        <label><input type="radio" value="PLANNED" {...register('status')} /> Prevista (a pagar/receber)</label>
      </fieldset>
      <Field label="Valor" htmlFor="tx-amount" error={errors.amount?.message} hint="Ex.: 1.234,56">
        <input id="tx-amount" inputMode="decimal" autoComplete="off" {...register('amount')} aria-invalid={!!errors.amount} />
      </Field>
      <Field label={type === 'TRANSFER' ? 'Descrição (opcional)' : 'Descrição'} htmlFor="tx-desc" error={errors.description?.message}>
        <input id="tx-desc" {...register('description')} aria-invalid={!!errors.description} />
      </Field>
      <Field label={type === 'TRANSFER' ? 'Conta de origem' : 'Conta'} htmlFor="tx-account" error={errors.accountId?.message}>
        <Controller control={control} name="accountId" render={({ field }) => (
          <Select id="tx-account" value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.accountId}
            options={accountList.map((a) => ({ value: a.id, label: a.name }))} />
        )} />
      </Field>
      {type === 'TRANSFER' ? (
        <Field label="Conta de destino" htmlFor="tx-dest" error={errors.destinationAccountId?.message}>
          <Controller control={control} name="destinationAccountId" render={({ field }) => (
            <Select id="tx-dest" value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.destinationAccountId}
              options={accountList.filter((a) => a.id !== accountId).map((a) => ({ value: a.id, label: a.name }))} />
          )} />
        </Field>
      ) : (
        <Field label="Categoria" htmlFor="tx-category" error={errors.categoryId?.message}>
          <Controller control={control} name="categoryId" render={({ field }) => (
            <CategorySelect id="tx-category" categories={categories.data?.categories ?? []} kind={categoryKind} value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.categoryId} />
          )} />
        </Field>
      )}
      {status === 'SETTLED' ? (
        <Field label={type === 'INCOME' ? 'Data do recebimento' : type === 'TRANSFER' ? 'Data da transferência' : 'Data do pagamento'} htmlFor="tx-settle" error={errors.settlementDate?.message}>
          <Controller control={control} name="settlementDate" render={({ field }) => (
            <DatePicker id="tx-settle" max={today} value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.settlementDate} clearable={false} />
          )} />
        </Field>
      ) : (
        <Field label="Vencimento" htmlFor="tx-due" error={errors.dueDate?.message}>
          <Controller control={control} name="dueDate" render={({ field }) => (
            <DatePicker id="tx-due" value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.dueDate} clearable={false} />
          )} />
        </Field>
      )}
      {goesNegative && <p className="alert alert--warn span-2" role="status">Atenção: o saldo da conta de origem ficará negativo.</p>}

      {status === 'PLANNED' && type !== 'TRANSFER' && (
        <div className="span-2">
          <label className="checkbox"><input type="checkbox" {...register('repeat')} /> Repetir</label>
          {repeat && (
            <div className="form-grid nested">
              <Field label="Frequência" htmlFor="tx-freq">
                <Controller control={control} name="frequency" render={({ field }) => (
                  <Select id="tx-freq" value={field.value} onChange={field.onChange}
                    options={[{ value: 'WEEKLY', label: 'Semanal' }, { value: 'MONTHLY', label: 'Mensal' }, { value: 'YEARLY', label: 'Anual' }]} />
                )} />
              </Field>
              <Field label="A cada" htmlFor="tx-interval"><input id="tx-interval" type="number" min={1} max={12} {...register('interval')} /></Field>
              <Field label="Término" htmlFor="tx-end">
                <Controller control={control} name="endType" render={({ field }) => (
                  <Select id="tx-end" value={field.value} onChange={field.onChange}
                    options={[{ value: 'NEVER', label: 'Sem término' }, { value: 'UNTIL_DATE', label: 'Até uma data' }, { value: 'COUNT', label: 'Após N ocorrências' }]} />
                )} />
              </Field>
              {endType === 'UNTIL_DATE' && <Field label="Até" htmlFor="tx-until" error={errors.untilDate?.message}><Controller control={control} name="untilDate" render={({ field }) => <DatePicker id="tx-until" value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} invalid={!!errors.untilDate} />} /></Field>}
              {endType === 'COUNT' && <Field label="Ocorrências" htmlFor="tx-count"><input id="tx-count" type="number" min={1} max={120} {...register('occurrenceCount')} /></Field>}
            </div>
          )}
        </div>
      )}

      <button type="button" className="link-button span-2 left" aria-expanded={advanced} onClick={() => setAdvanced((x) => !x)}>
        {advanced ? <ChevronDown size={16} aria-hidden="true" /> : <ChevronRight size={16} aria-hidden="true" />} Opções avançadas
      </button>
      {advanced && (
        <>
          <Field label="Competência" htmlFor="tx-comp" hint="Mês a que o fato pertence (padrão: a data acima).">
            <Controller control={control} name="competenceDate" render={({ field }) => <DatePicker id="tx-comp" value={field.value ?? ''} onChange={field.onChange} onBlur={field.onBlur} />} />
          </Field>
          <Field label="Observações" htmlFor="tx-notes"><textarea id="tx-notes" rows={2} {...register('notes')} /></Field>
        </>
      )}
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={onDone}>{t.common.cancel}</button>
        {/* AC-001-08: disabled while submitting + idempotency key → one transaction even on double click. */}
        <button type="submit" disabled={isSubmitting}>{isSubmitting ? 'Salvando…' : t.common.save}</button>
      </div>
    </form>
  );
}
