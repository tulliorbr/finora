import { useRef, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router';
import { useQuery } from '@apollo/client/react';
import { FileText, CloudUpload } from 'lucide-react';
import { graphql } from '../gql';
import { DataState, Field, PageHeader } from '../components/ui';
import { Select } from '../components/controls';
import { AccountOptionsQuery } from '../features/queries';
import { useWorkspace } from '../auth/session';
import { uploadImport, ApiError } from '../lib/rest';
import { formatDateTime } from '../lib/dates';
import { nodesOf } from '../lib/graph';
import { t } from '../i18n/pt-BR';

const ImportsQuery = graphql(`
  query ImportsList {
    imports(first: 50) { edges { node { id status fileName rowCount importedCount createdAt account { id name } } } }
  }
`);

const MAX_BYTES = 5 * 1024 * 1024;

export default function Imports() {
  const { workspace, canWrite } = useWorkspace();
  const navigate = useNavigate();
  const accounts = useQuery(AccountOptionsQuery);
  const { data, loading, error, refetch } = useQuery(ImportsQuery);
  const fileRef = useRef<HTMLInputElement>(null);
  const [accountId, setAccountId] = useState('');
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [fileName, setFileName] = useState('');
  const imports = nodesOf(data?.imports);
  const accountList = nodesOf(accounts.data?.accounts);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    const file = fileRef.current?.files?.[0];
    const account = accountId || accountList[0]?.id;
    if (!file) return setUploadError('Selecione um arquivo CSV.');
    if (!account) return setUploadError('Selecione a conta.');
    if (file.size > MAX_BYTES) return setUploadError('O arquivo excede 5 MB.');
    setBusy(true);
    setUploadError(null);
    try {
      const id = await uploadImport(file, account, workspace.workspaceId);
      navigate(`/imports/${id}`);
    } catch (ex) {
      setUploadError(ex instanceof ApiError ? (ex.status === 413 ? 'O arquivo excede 5 MB.' : ex.message) : 'Falha no envio.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <PageHeader title={t.nav.imports} subtitle="Importe o extrato do banco em CSV. Nada é lançado antes da sua confirmação." />
      {canWrite && (
        <form className="card form-grid" onSubmit={submit} noValidate aria-label="Enviar arquivo">
          {uploadError && <p role="alert" className="alert alert--error span-2">{uploadError}</p>}
          <Field label="Arquivo CSV (até 5 MB)" htmlFor="imp-file">
            <div className={fileName ? 'filepick filepick--chosen' : 'filepick'}>
              {/* The real input covers the whole area: click or drop a file onto it. */}
              <input id="imp-file" ref={fileRef} type="file" accept=".csv,text/csv" className="filepick__input" aria-describedby="imp-file-hint"
                onChange={(e) => setFileName(e.target.files?.[0]?.name ?? '')} />
              {fileName ? <FileText aria-hidden size={22} /> : <CloudUpload aria-hidden size={22} />}
              <span id="imp-file-hint" className="filepick__text">
                {fileName ? <><strong>{fileName}</strong> · clique para trocar</> : <><strong>Escolha um arquivo</strong> ou arraste aqui</>}
              </span>
            </div>
          </Field>
          <Field label="Conta" htmlFor="imp-account">
            <Select id="imp-account" value={accountId} onChange={setAccountId} options={accountList.map((a) => ({ value: a.id, label: a.name }))} />
          </Field>
          <div className="form-actions span-2"><button type="submit" disabled={busy}>{busy ? 'Enviando…' : 'Enviar'}</button></div>
        </form>
      )}
      <h2>Importações recentes</h2>
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()} empty={imports.length === 0} emptyText="Nenhuma importação ainda.">
        <div className="table-wrap">
          <table className="table">
            <thead><tr><th scope="col">Arquivo</th><th scope="col">Conta</th><th scope="col">Situação</th><th scope="col" className="num">Linhas</th><th scope="col">Enviado em</th></tr></thead>
            <tbody>
              {imports.map((i) => (
                <tr key={i.id}>
                  <th scope="row"><Link to={`/imports/${i.id}`}>{i.fileName}</Link></th>
                  <td>{i.account.name}</td>
                  <td>{t.importStatus[i.status]}</td>
                  <td className="num">{i.status === 'COMPLETED' ? `${i.importedCount} de ${i.rowCount}` : i.rowCount}</td>
                  <td>{formatDateTime(i.createdAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </DataState>
    </>
  );
}
