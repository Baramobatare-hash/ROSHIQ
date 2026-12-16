// Сервер ROSHIQ (api.roshiq.ru): тот же worker.js, что на Cloudflare, но на своём сервере.
// Конкурс, счётчик и статистика работают здесь и хранят данные в /var/lib/roshiq/kv.json.
// /explain (ИИ-разбор) пересылается в Cloudflare Worker: нейросеть Workers AI есть только там.
import http from 'node:http';
import { FileKV } from './kv.mjs';
import worker from './worker.mjs';

const PORT = Number(process.env.PORT || 8787);
const AI_UPSTREAM = process.env.AI_UPSTREAM || 'https://roshiq-ai.baramobatare.workers.dev';
const KV_PATH = process.env.KV_PATH || '/var/lib/roshiq/kv.json';
const MAX_BODY = 200_000;

const kv = new FileKV(KV_PATH);
const env = { STATS: kv, CONTEST_KEY: process.env.CONTEST_KEY || '', STATS_KEY: process.env.STATS_KEY || '' };

// Cloudflare-кэш (caches.default) — в памяти, с ограничением по количеству
const store = new Map();
globalThis.caches = {
  default: {
    async match(req) { const e = store.get(req.url); if (!e || e.exp < Date.now()) return undefined; return new Response(e.body, { headers: e.headers }); },
    async put(req, res) {
      const body = await res.text(); store.set(req.url, { body, headers: Object.fromEntries(res.headers), exp: Date.now() + 7 * 86400e3 });
      if (store.size > 2000) store.delete(store.keys().next().value);
    },
  },
};

async function readBody(req) {
  const chunks = []; let size = 0;
  for await (const c of req) { size += c.length; if (size > MAX_BODY) throw Object.assign(new Error('too big'), { status: 413 }); chunks.push(c); }
  return Buffer.concat(chunks);
}

const PASS = ['content-type', 'origin', 'x-roshiq-client', 'user-agent'];

http.createServer(async (req, res) => {
  const started = Date.now();
  try {
    const url = new URL(req.url, `https://${req.headers.host || 'api.roshiq.ru'}`);
    const body = ['GET', 'HEAD', 'OPTIONS'].includes(req.method) ? undefined : await readBody(req);
    let out;
    if (url.pathname === '/explain') {
      const headers = {}; for (const h of PASS) if (req.headers[h]) headers[h] = req.headers[h];
      out = await fetch(AI_UPSTREAM + '/explain', { method: req.method, headers, body });
    } else if (url.pathname === '/server') {
      out = Response.json({ ok: true, host: 'roshiq-api', keys: kv.map.size, uptime: Math.round(process.uptime()) });
    } else {
      const headers = new Headers(); for (const [k, v] of Object.entries(req.headers)) if (typeof v === 'string') headers.set(k, v);
      const request = new Request(url, { method: req.method, headers, body });
      const pending = [];
      out = await worker.fetch(request, env, { waitUntil: p => pending.push(p), passThroughOnException() {} });
      Promise.allSettled(pending);
    }
    const buf = Buffer.from(await out.arrayBuffer());
    const h = {}; out.headers.forEach((v, k) => { if (!['content-encoding', 'content-length', 'transfer-encoding', 'connection'].includes(k)) h[k] = v; });
    res.writeHead(out.status, h); res.end(buf);
    console.log(req.method, url.pathname, out.status, Date.now() - started + 'ms');
  } catch (e) {
    const status = e.status || 500;
    res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' });
    res.end(JSON.stringify({ error: status === 413 ? 'Слишком большой запрос' : 'Ошибка сервера' }));
    console.error(req.method, req.url, status, e && e.stack || e);
  }
}).listen(PORT, '127.0.0.1', () => console.log('ROSHIQ api on 127.0.0.1:' + PORT));

for (const sig of ['SIGTERM', 'SIGINT']) process.on(sig, () => { kv.flush(); process.exit(0); });

import {chmodSync,rmSync} from 'node:fs';
import {webContest} from './worker.mjs';
const local=process.env.CONTEST_SOCKET||'/var/lib/roshiq/contest.sock';
rmSync(local,{force:true});
http.createServer(async(req,res)=>{
 const reply=(v)=>res.end(JSON.stringify(v));
 try{
  if(req.method!=='POST'||req.url!=='/')return reply({error:'invalid'});
  const input=JSON.parse((await readBody(req)).toString());
  const result=await webContest(env,input);
  if(!result.error)kv.flush();
  reply(result);
 }catch{reply({error:'service'})}
}).listen(local,()=>chmodSync(local,0o600));
