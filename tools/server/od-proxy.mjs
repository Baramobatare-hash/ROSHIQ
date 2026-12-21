// ROSHIQ · кеш OpenDota (roshiq.ru/od/). Все посетители ходят к OpenDota с одного адреса сервера,
// поэтому одинаковые ответы держим в памяти: разбор открывается быстрее, а общий лимит запросов не кончается.
// Без журнала запросов, cookie и записи на диск. Если сервис лежит, site/net.js сам идёт в OpenDota напрямую.
import http from 'node:http';
import {gzip as gz,gunzip as gunz} from 'node:zlib';
import {promisify} from 'node:util';
const gzip=promisify(gz),gunzip=promisify(gunz);
const UP=process.env.OD_UPSTREAM||'https://api.opendota.com',MAX=(Number(process.env.OD_CACHE_MB)||64)*1048576;
const MIN=60000,HOUR=60*MIN,DAY=24*HOUR,STALE=3*DAY;
const allowed=/^\/api\/(?:matches\/\d{6,19}|players\/\d{1,10}(?:\/[a-zA-Z]{1,24})?|constants\/[a-z_]{1,40}|scenarios\/[a-zA-Z]{1,24}|benchmarks|heroStats|heroes(?:\/\d{1,4}\/[a-zA-Z]{1,24})?|search|proMatches|publicMatches|request\/\d{1,20})$/;
const cache=new Map(),flying=new Map();
let bytes=0,pause=0;

function ttl(path,data){
 if(path.startsWith('/api/matches/'))return data?.version&&data.players?.length?7*DAY:45000;
 if(path.startsWith('/api/constants/'))return DAY;
 if(/^\/api\/(?:scenarios|benchmarks|heroStats|heroes)/.test(path))return 12*HOUR;
 if(path==='/api/search')return 5*MIN;
 if(path.startsWith('/api/request/'))return 0;
 return MIN;
}
function store(key,entry){
 const old=cache.get(key);if(old){bytes-=old.body.length;cache.delete(key)}
 if(entry.body.length>MAX/8)return;
 cache.set(key,entry);bytes+=entry.body.length;
 for(const [k,v] of cache){if(bytes<=MAX)break;cache.delete(k);bytes-=v.body.length}
}
async function load(key,path){
 if(pause>Date.now())return {status:429};
 const r=await fetch(UP+key,{headers:{Accept:'application/json','User-Agent':'ROSHIQ (+https://roshiq.ru)'},signal:AbortSignal.timeout(25000)});
 if(r.status===429)pause=Date.now()+15000;
 if(r.status!==200){await r.body?.cancel();return {status:r.status}}
 const text=await r.text();
 const life=ttl(path,JSON.parse(text)),entry={status:200,body:await gzip(text),until:Date.now()+life,born:Date.now()};
 if(life)store(key,entry);
 return entry;
}
async function send(req,res,entry,mark){
 const zip=/\bgzip\b/.test(req.headers['accept-encoding']||'');
 const body=zip?entry.body:await gunzip(entry.body);
 res.writeHead(200,{'Content-Type':'application/json; charset=utf-8','Cache-Control':'no-cache',Vary:'Accept-Encoding','X-Cache':mark,'Content-Length':body.length,...(zip?{'Content-Encoding':'gzip'}:{})});
 res.end(body);
}
const fail=(res,code)=>{res.writeHead(code,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end('{}')};

http.createServer(async(req,res)=>{
 try{
  const u=new URL(req.url,'http://od'),path=u.pathname,key=path+u.search;
  if(key.length>900||!allowed.test(path))return fail(res,403);
  if(req.method==='POST'){
   req.resume();
   if(!/^\/api\/request\/\d{6,19}$/.test(path))return fail(res,403);
   const r=await fetch(UP+path,{method:'POST',signal:AbortSignal.timeout(20000)});
   const text=await r.text();
   res.writeHead(r.status,{'Content-Type':'application/json','Cache-Control':'no-store'});return res.end(text);
  }
  if(req.method!=='GET')return fail(res,405);
  const hit=cache.get(key);
  if(hit&&hit.until>Date.now()){cache.delete(key);cache.set(key,hit);return await send(req,res,hit,'HIT')}
  let job=flying.get(key);
  if(!job){job=load(key,path).finally(()=>flying.delete(key));flying.set(key,job)}
  let got;
  try{got=await job}catch{got={status:504}}
  if(got.status===200)return await send(req,res,got,'MISS');
  // OpenDota перегружена или недоступна: лучше недавняя копия, чем ошибка
  if(hit&&(got.status===429||got.status>=500)&&Date.now()-hit.born<STALE)return await send(req,res,hit,'STALE');
  fail(res,got.status);
 }catch(e){if(!res.headersSent)fail(res,502);else res.destroy()}
}).listen(Number(process.env.OD_PORT||8796),'127.0.0.1');
