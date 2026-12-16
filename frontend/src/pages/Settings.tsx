import { useState, type FormEvent } from 'react';
import { useMutation, useQuery } from '@apollo/client/react';
import { graphql } from '../gql';
import type { WorkspaceRole } from '../gql/graphql';
import { DataState, Field, PageHeader } from '../components/ui';
import { Select } from '../components/controls';
import { payloadErrorMessage, type PayloadError } from '../features/queries';
import { useAuth, useWorkspace } from '../auth/session';
import { useToast } from '../components/toast';
import { formatDateTime } from '../lib/dates';
import { errorMessage } from '../apollo/client';
import { t } from '../i18n/pt-BR';

const SettingsQuery = graphql(`
  query Settings {
    workspace { id name currency timeZone role version }
    members { membershipId userId displayName email role joinedAt }
  }
`);

const UpdateWorkspace = graphql(`mutation UpdateWorkspace($input: UpdateWorkspaceInput!) { updateWorkspace(input: $input) { workspaceView { id name timeZone } errors { __typename ... on Error { code message } } } }`);
const CreateInvitation = graphql(`mutation CreateInvitation($input: CreateInvitationInput!) { createInvitation(input: $input) { createdInvitationResult { invitationId token expiresAt } errors { __typename ... on Error { code message } } } }`);
const ChangeRole = graphql(`mutation ChangeMemberRole($input: ChangeMemberRoleInput!) { changeMemberRole(input: $input) { done { id } errors { __typename ... on Error { code message } } } }`);
const RemoveMember = graphql(`mutation RemoveMember($input: RemoveMemberInput!) { removeMember(input: $input) { done { id } errors { __typename ... on Error { code message } } } }`);

const ROLES: WorkspaceRole[] = ['ADMIN', 'EDITOR', 'VIEWER'];
const ZONES = ['America/Sao_Paulo', 'America/Manaus', 'America/Belem', 'America/Fortaleza', 'America/Recife', 'America/Cuiaba', 'America/Rio_Branco', 'America/Noronha', 'UTC'];

export default function Settings() {
  const { me } = useAuth();
  const { canManage, refetch: refetchViewer } = useWorkspace();
  const toast = useToast();
  const { data, loading, error, refetch } = useQuery(SettingsQuery);
  const [update, { loading: saving }] = useMutation(UpdateWorkspace, { refetchQueries: 'active' });
  const [invite, { loading: inviting }] = useMutation(CreateInvitation);
  const [changeRole] = useMutation(ChangeRole, { refetchQueries: 'active' });
  const [remove] = useMutation(RemoveMember, { refetchQueries: 'active' });
  const [name, setName] = useState<string | null>(null);
  const [zone, setZone] = useState<string | null>(null);
  const [inviteRole, setInviteRole] = useState<WorkspaceRole>('EDITOR');
  const [link, setLink] = useState<string | null>(null);
  const ws = data?.workspace;

  const report = (errors: unknown, ok: string) => {
    const err = payloadErrorMessage(errors as PayloadError[] | null);
    toast.show(err ? { message: err, tone: 'error' } : { message: ok });
    return !err;
  };

  const saveWorkspace = async (e: FormEvent) => {
    e.preventDefault();
    if (!ws) return;
    try {
      const r = await update({ variables: { input: { expectedVersion: ws.version, name: name ?? ws.name, timeZone: zone ?? ws.timeZone } } });
      if (report(r.data?.updateWorkspace.errors, 'Workspace atualizado.')) void refetchViewer();
    } catch (ex) {
      toast.show({ message: errorMessage(ex), tone: 'error' });
    }
  };

  const createInvite = async () => {
    const r = await invite({ variables: { input: { role: inviteRole } } });
    const created = r.data?.createInvitation.createdInvitationResult;
    if (report(r.data?.createInvitation.errors, 'Convite criado.') && created) {
      setLink(`${location.origin}/invite/${encodeURIComponent(created.token)}`);
    }
  };

  return (
    <>
      <PageHeader title="Configurações" />
      <DataState loading={loading && !data} error={error} onRetry={() => void refetch()}>
        {ws && (
          <>
            <section className="card">
              <h2>Workspace</h2>
              <form className="form-grid" onSubmit={saveWorkspace}>
                <Field label="Nome" htmlFor="ws-name"><input id="ws-name" disabled={!canManage} value={name ?? ws.name} onChange={(e) => setName(e.target.value)} /></Field>
                <Field label="Fuso horário" htmlFor="ws-zone" hint="Define o que é “hoje” para vencimentos e liquidações.">
                  <Select id="ws-zone" disabled={!canManage} value={zone ?? ws.timeZone} onChange={setZone}
                    options={[...new Set([ws.timeZone, ...ZONES])].map((z) => ({ value: z, label: z.replaceAll('_', ' ') }))} />
                </Field>
                <p className="muted small span-2">Moeda: {ws.currency} (definida na criação do workspace).</p>
                {canManage && <div className="form-actions span-2"><button type="submit" disabled={saving}>Salvar</button></div>}
              </form>
            </section>

            <section className="card">
              <h2>Membros</h2>
              <div className="table-wrap">
                <table className="table">
                  <thead><tr><th scope="col">Nome</th><th scope="col">E-mail</th><th scope="col">Papel</th><th scope="col">Desde</th><th scope="col"><span className="sr-only">Ações</span></th></tr></thead>
                  <tbody>
                    {data.members.map((m) => {
                      const editable = canManage && m.role !== 'OWNER' && m.userId !== me?.id;
                      return (
                        <tr key={m.membershipId}>
                          <th scope="row">{m.displayName}{m.userId === me?.id && ' (você)'}</th>
                          <td>{m.email ?? '—'}</td>
                          <td>
                            {editable ? (
                              <Select ariaLabel={`Papel de ${m.displayName}`} value={m.role} onChange={async (v) => {
                                const r = await changeRole({ variables: { input: { membershipId: m.membershipId, role: v as WorkspaceRole } } });
                                report(r.data?.changeMemberRole.errors, 'Papel alterado.');
                              }} options={ROLES.map((r) => ({ value: r, label: t.role[r] }))} />
                            ) : t.role[m.role]}
                          </td>
                          <td>{formatDateTime(m.joinedAt)}</td>
                          <td className="actions">
                            {editable && (
                              <button type="button" className="link-button danger-text" onClick={async () => {
                                if (!window.confirm(`Remover ${m.displayName} do workspace?`)) return;
                                const r = await remove({ variables: { input: { membershipId: m.membershipId } } });
                                report(r.data?.removeMember.errors, 'Membro removido.');
                              }}>Remover<span className="sr-only"> {m.displayName}</span></button>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
              {canManage && (
                <div className="invite">
                  <h3>Convidar</h3>
                  <div className="filters">
                    <div className="filter"><label htmlFor="inv-role">Papel</label>
                      <Select id="inv-role" value={inviteRole} onChange={(v) => setInviteRole(v as WorkspaceRole)} options={ROLES.map((r) => ({ value: r, label: t.role[r] }))} />
                    </div>
                    <button type="button" onClick={() => void createInvite()} disabled={inviting}>Gerar link de convite</button>
                  </div>
                  {link && (
                    <div className="alert alert--info" role="status">
                      <p>Copie o link agora: ele não será exibido de novo e expira em 7 dias.</p>
                      <input readOnly value={link} aria-label="Link do convite" onFocus={(e) => e.target.select()} />
                      <button type="button" className="secondary" onClick={() => void navigator.clipboard?.writeText(link).then(() => toast.show({ message: 'Link copiado.' }))}>Copiar</button>
                    </div>
                  )}
                </div>
              )}
            </section>
          </>
        )}
      </DataState>
    </>
  );
}
