/** Flattens a Relay connection into non-null nodes. */
export function nodesOf<T>(conn: { edges?: readonly { node?: T | null }[] | null } | null | undefined): T[] {
  return (conn?.edges ?? []).flatMap((e) => (e.node ? [e.node] : []));
}
