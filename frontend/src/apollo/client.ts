import { ApolloClient, ApolloLink, HttpLink, InMemoryCache } from '@apollo/client';
import { SetContextLink } from '@apollo/client/link/context';
import { ErrorLink } from '@apollo/client/link/error';
import { CombinedGraphQLErrors, ServerError } from '@apollo/client/errors';
import possibleTypes from '../gql/possibleTypes';

let currentWorkspace: string | null = null;
let onUnauthenticated: () => void = () => {};

export function setActiveWorkspace(id: string | null) {
  currentWorkspace = id;
}

export function setUnauthenticatedHandler(handler: () => void) {
  onUnauthenticated = handler;
}

const http = new HttpLink({ uri: '/graphql', credentials: 'same-origin' });

// BR-016-04: the preflight header forces CORS preflight; the workspace header selects the tenant (BR-016-20).
const headers = new SetContextLink((prev) => ({
  headers: {
    ...(prev.headers as Record<string, string> | undefined),
    'GraphQL-Preflight': '1',
    ...(currentWorkspace ? { 'Finora-Workspace-Id': currentWorkspace } : {}),
  },
}));

const errors = new ErrorLink(({ error }) => {
  const unauthenticated =
    (ServerError.is(error) && error.statusCode === 401) ||
    (CombinedGraphQLErrors.is(error) && error.errors.some((e) => e.extensions?.code === 'AUTH_NOT_AUTHENTICATED'));
  if (unauthenticated) onUnauthenticated();
});

export const apolloClient = new ApolloClient({
  link: ApolloLink.from([errors, headers, http]),
  cache: new InMemoryCache({
    possibleTypes: possibleTypes.possibleTypes,
    typePolicies: {
      // Report/summary objects have no id; keep them embedded in their parent.
      FinancialReport: { keyFields: false },
      DashboardSummary: { keyFields: false },
      CashFlowReport: { keyFields: false },
    },
  }),
  defaultOptions: {
    watchQuery: { fetchPolicy: 'cache-and-network' },
  },
});

/** Extracts the stable code of a GraphQL error (SPEC-012 §5.2). */
export function errorCode(error: unknown): string | undefined {
  if (CombinedGraphQLErrors.is(error)) return error.errors[0]?.extensions?.code as string | undefined;
  return undefined;
}

export function errorMessage(error: unknown): string {
  if (CombinedGraphQLErrors.is(error)) return error.errors[0]?.message ?? 'Erro inesperado.';
  if (ServerError.is(error) && error.statusCode === 429) return 'Muitas requisições. Aguarde um instante.';
  return 'Não foi possível falar com o servidor. Verifique sua conexão e tente novamente.';
}
