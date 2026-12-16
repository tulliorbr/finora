import { useState, type FormEvent } from 'react';
import { useMutation, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import type { CategoryKind } from '../gql/graphql';
import { DataState, Dialog, Field, PageHeader } from '../components/ui';
import { payloadErrorMessage, type PayloadError } from '../features/queries';
import { useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { errorMessage } from '../apollo/client';

const CategoriesQuery = graphql(`
  query CategoriesPage($includeArchived: Boolean!) {
    categories(includeArchived: $includeArchived) { id name kind parentId status isSystemDefault version }
  }
`);

const CreateCategory = graphql(`mutation CreateCategory($input: CreateCategoryInput!) { createCategory(input: $input) { category { id } errors { __typename ... on Error { code message } } } }`);
const UpdateCategory = graphql(`mutation UpdateCategory($input: UpdateCategoryInput!) { updateCategory(input: $input) { category { id name version } errors { __typename ... on Error { code message } } } }`);
const ArchiveCategory = graphql(`mutation ArchiveCategory($input: ArchiveCategoryInput!) { archiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }`);
const UnarchiveCategory = graphql(`mutation UnarchiveCategory($input: UnarchiveCategoryInput!) { unarchiveCategory(input: $input) { category { id status version } errors { __typename ... on Error { code message } } } }`);

type Cat = { id: string; name: string; kind: CategoryKind; parentId?: string | null; status: string; version: number };
type Editing = { mode: 'create'; kind: CategoryKind; parentId: string | null } | { mode: 'rename'; category: Cat };

export default function Categories() {
  const { canManage } = useWorkspace();
  const toast = useToast();
  const [kind, setKind] = useState<CategoryKind>('EXPENSE');
  const [includeArchived, setIncludeArchived] = useState(false);
  const [editing, setEditing] = useState<Editing | null>(null);
  const { data, loading, error, refetch } = useQuery(CategoriesQuery, { variables: { includeArchived } });
  const [archive] = useMutation(ArchiveCategory, { refetchQueries: 'active' });
  const [unarchive] = useMutation(UnarchiveCategory, { refetchQueries: 'active' });
  const all = (data?.categories ?? []).filter((c) => c.kind === kind);
  const roots = all.filter((c) => !c.parentId).sort((a, b) => a.name.localeCompare(b.name, 'pt-BR'));

  const toggle = async (c: Cat) => {
    const input = { categoryId: c.id, expectedVersion: c.version };
    const errors = c.status === 'ACTIVE'
      ? (await archive({ variables: { input } })).data?.archiveCategory.errors
      : (await unarchive({ variables: { input } })).data?.unarchiveCategory.errors;
    const err = payloadErrorMessage(errors as PayloadError[] | null);
    toast.show(err ? { message: err, tone: 'error' } : { message: c.status === 'ACTIVE' ? `"${c.name}" arquivada. O histórico continua nos relatórios.` : `"${c.name}" reativada.` });
  };

  const row = (c: Cat, child = false) => (
    <li key={c.id} className={`${child ? 'tree__child' : 'tree__root'} ${c.status === 'ARCHIVED' ? 'row--muted' : ''}`}>
      <span>{c.name}{c.status === 'ARCHIVED' && <span className="badge"> Arquivada</span>}</span>
      {canManage && (
        <span className="actions">
          {!child && c.status === 'ACTIVE' && <button type="button" className="link-button" onClick={() => setEditing({ mode: 'create', kind, parentId: c.id })}>+ Subcategoria<span className="sr-only"> de {c.name}</span></button>}
          <button type="button" className="link-button" onClick={() => setEditing({ mode: 'rename', category: c })}>Renomear<span className="sr-only"> {c.name}</span></button>
          <button type="button" className="link-button" onClick={() => void toggle(c)}>{c.status === 'ACTIVE' ? 'Arquivar' : 'Reativar'}<span className="sr-only"> {c.name}</span></button>
        </span>
      )}
    </li>
  );

  return (
    <>
      <PageHeader title="Categorias" actions={canManage && <button type="button" onClick={() => setEditing({ mode: 'create', kind, parentId: null })}>+ Nova categoria</button>} />
      <div className="tabs" role="tablist" aria-label="Tipo de categoria">
        {(['EXPENSE', 'INCOME'] as const).map((k) => (
          <button key={k} type="button" role="tab" aria-selected={kind === k} className={kind === k ? 'tab tab--active' : 'tab'} onClick={() => setKind(k)}>
            {k === 'EXPENSE' ? 'Despesas' : 'Receitas'}
          </button>
        ))}
      </div>
      <label className="checkbox"><input type="checkbox" checked={includeArchived} onChange={(e) => setIncludeArchived(e.target.checked)} /> Mostrar arquivadas</label>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={roots.length === 0}>
        <ul className="tree" role="tabpanel">
          {roots.map((r) => (
            <li key={r.id}>
              <ul className="plain-list">
                {row(r)}
                {all.filter((c) => c.parentId === r.id).sort((a, b) => a.name.localeCompare(b.name, 'pt-BR')).map((c) => row(c, true))}
              </ul>
            </li>
          ))}
        </ul>
      </DataState>
      <Dialog open={!!editing} onClose={() => setEditing(null)} title={editing?.mode === 'rename' ? 'Renomear categoria' : 'Nova categoria'}>
        {editing && <CategoryForm editing={editing} onDone={() => setEditing(null)} />}
      </Dialog>
    </>
  );
}

function CategoryForm({ editing, onDone }: { editing: Editing; onDone: () => void }) {
  const toast = useToast();
  const [create] = useMutation(CreateCategory, { refetchQueries: 'active' });
  const [update] = useMutation(UpdateCategory, { refetchQueries: 'active' });
  const [name, setName] = useState(editing.mode === 'rename' ? editing.category.name : '');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return setError('Informe o nome.');
    setBusy(true);
    try {
      const errors = editing.mode === 'rename'
        ? (await update({ variables: { input: { categoryId: editing.category.id, expectedVersion: editing.category.version, name: name.trim() } } })).data?.updateCategory.errors
        : (await create({ variables: { input: { kind: editing.kind, name: name.trim(), parentId: editing.parentId } } })).data?.createCategory.errors;
      const err = payloadErrorMessage(errors as PayloadError[] | null);
      if (err) setError(err);
      else { toast.show({ message: 'Categoria salva.' }); onDone(); }
    } catch (ex) {
      setError(errorMessage(ex));
    } finally {
      setBusy(false);
    }
  };
  return (
    <form className="form-grid" noValidate onSubmit={submit}>
      {error && <p role="alert" className="alert alert--error span-2">{error}</p>}
      <Field label="Nome" htmlFor="cat-name"><input id="cat-name" value={name} maxLength={60} onChange={(e) => setName(e.target.value)} /></Field>
      <div className="form-actions span-2">
        <button type="button" className="secondary" onClick={onDone}>Cancelar</button>
        <button type="submit" disabled={busy}>Salvar</button>
      </div>
    </form>
  );
}
