import { type Env, proxy } from '../_proxy';

export const onRequest = ({ request, env }: { request: Request; env: Env }) => proxy(request, env);
