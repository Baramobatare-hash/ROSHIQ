// Простое хранилище «ключ → значение» на диске вместо Cloudflare KV.
// Тот же интерфейс, что у KV: get / put(..., { expirationTtl }) / delete / list({ prefix, cursor }).
import { readFileSync, writeFileSync, renameSync, existsSync, mkdirSync } from 'node:fs';
import { dirname } from 'node:path';

export class FileKV {
  constructor(path) {
    this.path = path;
    this.map = new Map();           // key -> { v, exp }  (exp — секунды Unix или 0)
    mkdirSync(dirname(path), { recursive: true });
    if (existsSync(path)) {
      const data = JSON.parse(readFileSync(path, 'utf8'));
      for (const [k, e] of Object.entries(data)) this.map.set(k, e);
    }
    this.timer = null;
    setInterval(() => this.sweep(), 3600 * 1000).unref();
  }
  now() { return Math.floor(Date.now() / 1000); }
  alive(e) { return e && (!e.exp || e.exp > this.now()); }
  async get(key) { const e = this.map.get(key); if (!this.alive(e)) { if (e) this.map.delete(key); return null; } return e.v; }
  async put(key, value, opts = {}) {
    const ttl = opts.expirationTtl ? Math.max(60, Number(opts.expirationTtl)) : 0;
    const exp = opts.expiration ? Number(opts.expiration) : (ttl ? this.now() + ttl : 0);
    this.map.set(key, { v: String(value), exp });
    this.save();
  }
  async delete(key) { this.map.delete(key); this.save(); }
  async list({ prefix = '', cursor, limit = 1000 } = {}) {
    const all = [...this.map.keys()].filter(k => k.startsWith(prefix) && this.alive(this.map.get(k))).sort();
    const start = cursor ? Number(cursor) : 0;
    const page = all.slice(start, start + limit);
    const done = start + limit >= all.length;
    return { keys: page.map(name => ({ name, expiration: this.map.get(name).exp || undefined })), list_complete: done, cursor: done ? undefined : String(start + limit) };
  }
  sweep() { let n = 0; for (const [k, e] of this.map) if (!this.alive(e)) { this.map.delete(k); n++; } if (n) this.save(); }
  save() {
    if (this.timer) return;
    this.timer = setTimeout(() => { this.timer = null; this.flush(); }, 500);
  }
  flush() {
    const tmp = this.path + '.tmp';
    writeFileSync(tmp, JSON.stringify(Object.fromEntries(this.map)));
    renameSync(tmp, this.path);
  }
}
