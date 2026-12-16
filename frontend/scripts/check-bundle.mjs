// NFR-PERF-10: initial bundle (entry JS + CSS referenced by index.html) must stay < 250 KB gzip.
import { readFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { join } from 'node:path';

import { fileURLToPath } from 'node:url';
const dist = fileURLToPath(new URL('../dist/', import.meta.url));
const html = readFileSync(join(dist, 'index.html'), 'utf8');
const assets = [...html.matchAll(/(?:src|href)="\/(assets\/[^"]+\.(?:js|css))"/g)].map((m) => m[1]);
let total = 0;
for (const a of assets) {
  const size = gzipSync(readFileSync(join(dist, a))).length;
  total += size;
  console.log(`${a}: ${(size / 1024).toFixed(1)} KB gzip`);
}
const limit = 250 * 1024;
console.log(`initial total: ${(total / 1024).toFixed(1)} KB gzip (limit 250 KB)`);
if (total > limit) {
  console.error('Initial bundle exceeds NFR-PERF-10 budget.');
  process.exit(1);
}
