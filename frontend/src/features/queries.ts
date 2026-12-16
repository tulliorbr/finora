import { graphql } from '../gql';

export const AccountOptionsQuery = graphql(`
  query AccountOptions {
    accounts(first: 100, filter: { statuses: [ACTIVE] }) {
      edges { node { id name type currency currentBalance version } }
    }
  }
`);

export const CategoryOptionsQuery = graphql(`
  query CategoryOptions {
    categories { id name kind parentId status }
  }
`);

export const PayloadErrorFields = `__typename ... on Error { code message } ... on ValidationError { field } ... on ConcurrencyConflictError { currentVersion }`;

export type PayloadError = { __typename: string; code?: string; message?: string; field?: string | null; currentVersion?: number };

/** Message for payload errors (SPEC-012 §5.1); conflicts use UI-06 wording. */
export function payloadErrorMessage(errors: readonly PayloadError[] | null | undefined): string | null {
  const e = errors?.[0];
  if (!e) return null;
  if (e.__typename === 'ConcurrencyConflictError') return 'Esta movimentação foi alterada por outra pessoa. Recarregue para ver a versão atual.';
  return e.message ?? 'Não foi possível concluir a operação.';
}
