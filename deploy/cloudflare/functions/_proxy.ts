// Same-origin proxy (SPEC-019 §2): the SPA on Cloudflare Pages calls /graphql and /api/* on its own origin, and this
// Pages Function forwards them to the API. Cookies stay first-party (__Host- prefix) and no CORS is needed.
// Copied into frontend/functions at deploy time (deploy.yml); API_ORIGIN is a Pages environment variable.
export interface Env {
  API_ORIGIN: string; // e.g. https://finora-api.fly.dev
}

export async function proxy(request: Request, env: Env): Promise<Response> {
  const url = new URL(request.url);
  const target = new URL(url.pathname + url.search, env.API_ORIGIN);
  const headers = new Headers(request.headers);
  // The API resolves the client IP from X-Forwarded-For (rate limiting, NFR-SEC-03): send the real client IP.
  headers.set('X-Forwarded-For', request.headers.get('CF-Connecting-IP') ?? '');
  headers.set('X-Forwarded-Proto', 'https');
  headers.delete('Host');
  return fetch(target, { method: request.method, headers, body: request.body, redirect: 'manual' });
}
