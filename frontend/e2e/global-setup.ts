import { mkdirSync } from 'node:fs';
import { request, type FullConfig } from '@playwright/test';

/** Registers one simulated user and stores the session; each spec then creates its own workspace for isolation. */
export default async function globalSetup(config: FullConfig) {
  const baseURL = config.projects[0]!.use.baseURL!;
  const ctx = await request.newContext({ baseURL });
  const email = `e2e-${Date.now()}@exemplo.test`;
  const password = 'Senha-E2E-Simulada-123'; // BR-016-01: upper, lower, digit, symbol
  const csrf = async () => ((await (await ctx.get('/api/auth/antiforgery')).json()) as { token: string }).token;

  const reg = await ctx.post('/api/auth/register', { headers: { 'X-CSRF-TOKEN': await csrf() }, data: { displayName: 'Pessoa E2E', email, password } });
  if (reg.status() !== 202) throw new Error(`register failed: ${reg.status()} ${await reg.text()}`);
  const login = await ctx.post('/api/auth/login', { headers: { 'X-CSRF-TOKEN': await csrf() }, data: { email, password, rememberMe: true } });
  if (!login.ok()) throw new Error(`login failed: ${login.status()} ${await login.text()}`);

  mkdirSync('e2e/.auth', { recursive: true });
  await ctx.storageState({ path: 'e2e/.auth/user.json' });
  await ctx.dispose();
}
