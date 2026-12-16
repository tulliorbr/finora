/** REST helpers for auth, upload and exports (SPEC-013). Antiforgery token sent in X-CSRF-TOKEN (BR-016-04). */
let csrfToken: string | null = null;

export class ApiError extends Error {
  constructor(public readonly status: number, public readonly code: string | undefined, message: string) {
    super(message);
  }
}

export async function refreshCsrf(): Promise<string> {
  const res = await fetch('/api/auth/antiforgery', { credentials: 'same-origin' });
  if (!res.ok) throw new ApiError(res.status, undefined, 'Falha ao iniciar sessão segura.');
  const body = (await res.json()) as { token: string };
  csrfToken = body.token;
  return csrfToken;
}

async function problem(res: Response): Promise<ApiError> {
  try {
    const body = (await res.json()) as { title?: string; code?: string; errors?: Record<string, string[]> };
    const detail = body.errors ? Object.values(body.errors).flat().join(' ') : undefined;
    return new ApiError(res.status, body.code, detail || body.title || 'Erro inesperado.');
  } catch {
    return new ApiError(res.status, undefined, res.status === 429 ? 'Muitas requisições. Aguarde um instante.' : 'Erro inesperado.');
  }
}

export async function postJson<T>(url: string, body: unknown): Promise<T> {
  const token = csrfToken ?? (await refreshCsrf());
  const res = await fetch(url, {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token },
    body: JSON.stringify(body),
  });
  if (!res.ok) throw await problem(res);
  return (res.status === 204 ? undefined : await res.json()) as T;
}

export async function getJson<T>(url: string): Promise<T | null> {
  const res = await fetch(url, { credentials: 'same-origin' });
  if (res.status === 401) return null;
  if (!res.ok) throw await problem(res);
  return (await res.json()) as T;
}

export async function uploadImport(file: File, accountId: string, workspaceId: string): Promise<string> {
  const token = await refreshCsrf();
  const form = new FormData();
  form.append('accountId', accountId);
  form.append('file', file);
  const res = await fetch('/api/imports', {
    method: 'POST',
    credentials: 'same-origin',
    headers: { 'X-CSRF-TOKEN': token, 'Finora-Workspace-Id': workspaceId },
    body: form,
  });
  if (!res.ok) throw await problem(res);
  return ((await res.json()) as { importId: string }).importId;
}

/** Downloads a CSV export (Content-Disposition) via blob, keeping the workspace header. */
export async function downloadCsv(path: string, params: Record<string, string | undefined>, workspaceId: string): Promise<void> {
  const qs = new URLSearchParams(Object.entries(params).filter((e): e is [string, string] => !!e[1]));
  const res = await fetch(`${path}?${qs}`, { credentials: 'same-origin', headers: { 'Finora-Workspace-Id': workspaceId } });
  if (!res.ok) throw await problem(res);
  const blob = await res.blob();
  const name = /filename="?([^";]+)"?/.exec(res.headers.get('Content-Disposition') ?? '')?.[1] ?? 'finora.csv';
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}
