import { useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { useMutation } from '@apollo/client/react';
import { graphql } from '../gql';
import { useWorkspace } from '../auth/session';
import { payloadErrorMessage, type PayloadError } from '../features/queries';
import { errorMessage } from '../apollo/client';

const Accept = graphql(`mutation AcceptInvitation($input: AcceptInvitationInput!) { acceptInvitation(input: $input) { acceptedInvitation { workspaceId } errors { __typename ... on Error { code message } } } }`);

export default function AcceptInvite() {
  const { token = '' } = useParams();
  const navigate = useNavigate();
  const { refetch, select } = useWorkspace();
  const [accept, { loading }] = useMutation(Accept);
  const [error, setError] = useState<string | null>(null);

  const run = async () => {
    setError(null);
    try {
      const r = await accept({ variables: { input: { token } } });
      const err = payloadErrorMessage(r.data?.acceptInvitation.errors as PayloadError[] | null);
      const ws = r.data?.acceptInvitation.acceptedInvitation;
      if (err || !ws) return setError(err ?? 'Convite inválido.');
      await refetch();
      select(ws.workspaceId);
      navigate('/', { replace: true });
    } catch (e) {
      setError(errorMessage(e));
    }
  };

  return (
    <main className="auth" id="main">
      <div className="card auth__card">
        <h1>Convite para workspace</h1>
        <p>Você foi convidado para participar de um workspace no Finora.</p>
        {error && <p role="alert" className="alert alert--error">{error}</p>}
        <button type="button" onClick={() => void run()} disabled={loading}>Aceitar convite</button>
        <button type="button" className="secondary" onClick={() => navigate('/')}>Agora não</button>
      </div>
    </main>
  );
}
