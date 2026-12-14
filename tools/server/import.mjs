// Перенос данных из Cloudflare KV: node import.mjs kv-export.json
// Формат: [{ name, value, expiration? }] — так отдаёт /admin/export у Cloudflare Worker.
import { readFileSync } from 'node:fs';
import { FileKV } from './kv.mjs';
const rows = JSON.parse(readFileSync(process.argv[2], 'utf8'));
const kv = new FileKV(process.env.KV_PATH || '/var/lib/roshiq/kv.json');
// уже записанное на этом сервере не трогаем: оно новее данных из Cloudflare
let n = 0, skipped = 0;
for (const r of (Array.isArray(rows) ? rows : rows.keys)) {
  if (r.value == null) continue;
  if ((await kv.get(r.name)) != null) { skipped++; continue; }
  await kv.put(r.name, r.value, r.expiration ? { expiration: r.expiration } : {});
  n++;
}
kv.flush();
console.log('imported', n, 'keys, kept', skipped, 'existing');
process.exit(0);
