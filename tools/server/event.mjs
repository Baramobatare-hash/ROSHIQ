import {teamStore} from './teams.mjs';
import {lobby} from './party.mjs';
import http from 'node:http';
import {randomBytes,createHash} from 'node:crypto';
import {readFileSync,writeFileSync,renameSync,existsSync} from 'node:fs';
const site='https://roshiq.ru', steam='https://steamcommunity.com/openid/login', ns='http://specs.openid.net/auth/2.0', base=76561197960265728n;
const start=1797336000,end=1800046800;
const ids='first_win wins_10 careful_5 deathless farmer butcher break_win safe_lane_5 bkb_5 rapier_loss'.split(' ');
const kv=process.env.EVENT_KV||'/var/lib/roshiq/kv.json', file=process.env.EVENT_USERS||'/var/lib/roshiq-event/public.json';
const users=new Map(existsSync(file)?Object.entries(JSON.parse(readFileSync(file,'utf8'))):[]);
const token=()=>randomBytes(32).toString('hex'),hash=k=>k?createHash('sha256').update(k).digest('hex'):'';
// Sessions live 30 days and survive restarts; only hashes of cookie tokens are stored on disk.
const DAY=86400000,TTL=30*DAY,sfile=file.replace(/[^/]*$/,'sessions.json');
const sessions=new Map();
try{for(const [k,v] of Object.entries(JSON.parse(readFileSync(sfile,'utf8'))))if(v&&v.id&&v.until>Date.now())sessions.set(k,{id:String(v.id),until:v.until})}catch{}
let saveTimer=null;
function saveSessions(){
 if(saveTimer)return;
 saveTimer=setTimeout(()=>{saveTimer=null;try{const o={};for(const [k,v] of sessions)if(v.id&&v.until>Date.now())o[k]={id:v.id,until:v.until};writeFileSync(sfile+'.tmp',JSON.stringify(o),{mode:0o600});renameSync(sfile+'.tmp',sfile)}catch(e){console.error('sessions-save',e.message)}},1000);
}
setInterval(()=>{let n=0;for(const [k,v] of sessions)if(v.until<Date.now()){sessions.delete(k);n++}if(n)saveSessions()},60000).unref();
function snapshot(account){
 const db=JSON.parse(readFileSync(kv,'utf8')),board=[];
 let count=0,complete=0,me=account?{visible:users.has(account),registered:false,done:[]}:null;
 for(const [key,value] of Object.entries(db)){
  if(!/^c:\d+$/.test(key)||value.exp&&value.exp*1000<=Date.now())continue;
  const id=key.slice(2),e=JSON.parse(value.v),current=e.checked>=start&&e.checked<end;
  const done=current?ids.flatMap((k,i)=>Object.hasOwn(e.proof||{},k)?[i]:[]):[];
  const qualified=current&&!!e.completed;
  count++;if(qualified)complete++;
  if(account===id)Object.assign(me,{registered:true,done,qualified,checked:current?e.checked:null});
  if(users.has(id)&&current)board.push({...users.get(id),score:qualified?10:done.length});
 }
 board.sort((a,b)=>b.score-a.score);
 return {count,complete,board:board.slice(0,50),me};
}
const cookie=(v,age)=>'__Host-roshiqEvent='+v+'; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age='+age;
async function profile(id){
 const r=await fetch('https://steamcommunity.com/profiles/'+(base+BigInt(id))+'/?xml=1',{redirect:'error',signal:AbortSignal.timeout(6500)});
 if(!r.ok)throw Error();
 const xml=await r.text(),name=xml.match(/<steamID>\s*<!\[CDATA\[([\s\S]*?)\]\]>/)?.[1]?.trim().slice(0,48);
 const avatar=xml.match(/<avatarMedium>\s*<!\[CDATA\[(https:\/\/avatars\.(?:steamstatic\.com|akamai\.steamstatic\.com|fastly\.steamstatic\.com)\/[a-f0-9]{40}_medium\.jpg)\]\]>/i)?.[1]||'';
 if(!name)throw Error();
 return {name,avatar};
}
function contestRequest(body){
 return new Promise((resolve,reject)=>{
  const req=http.request({socketPath:process.env.CONTEST_SOCKET||'/var/lib/roshiq/contest.sock',path:'/',method:'POST',timeout:45000},res=>{
   let raw='';res.on('data',c=>raw+=c);res.on('error',reject);
   res.on('end',()=>{try{resolve(JSON.parse(raw))}catch(e){reject(e)}})
  });
  req.on('timeout',()=>req.destroy(new Error('timeout')));req.on('error',reject);req.end(JSON.stringify(body))
 })
}

const followedTeams=teamStore(file,site);
const party=lobby(file.replace(/[^/]*$/,'parties.json'),profile,site);
http.createServer(async(req,res)=>{
 res.setHeader('Cache-Control','private, no-store');res.setHeader('Referrer-Policy','no-referrer');
 res.setHeader('X-Content-Type-Options','nosniff');
 const send=(n,value)=>{res.writeHead(n,{'Content-Type':'application/json'});res.end(JSON.stringify(value))};
 const go=(url,c)=>{if(c)res.setHeader('Set-Cookie',c);res.writeHead(303,{Location:url});res.end()};
 let cabinet=false,partyLogin=false,yearLogin=false; const fail=reason=>{
  console.info('steam-auth',reason);
  const code=encodeURIComponent(reason);
  return go(yearLogin?'/year/?login=failed':partyLogin?'/party/?login=failed':cabinet?'/account.html?login=failed&reason='+code:'/contest.html?login=failed&reason='+code+'#list');
 };
 try{
 const u=new URL(req.url,site),path=u.pathname.slice('/event-api/'.length),q=u.searchParams;
 const key=hash(req.headers.cookie?.match(/(?:^|; *)__Host-roshiqEvent=([a-f0-9]{64})(?:;|$)/)?.[1]),raw=req.headers.cookie?.match(/(?:^|; *)__Host-roshiqEvent=([a-f0-9]{64})(?:;|$)/)?.[1];
 const s=key?sessions.get(key):undefined,id=s?.until>Date.now()?s.id:null;
 if(id&&s.until-Date.now()<TTL-DAY){s.until=Date.now()+TTL;res.setHeader('Set-Cookie',cookie(raw,TTL/1000));saveSessions()}
 if(path==='teams')return await followedTeams(req,id,()=>!!id&&sessions.get(key)===s&&s.until>Date.now(),send);
 if(path==='party')return await party(req,id,()=>!!id&&sessions.get(key)===s&&s.until>Date.now(),send);
 if(req.method==='GET'){
 if(path==='account'){
  if(!id)return send(401,{});
  return send(200,{id,until:s.until,contest:snapshot(id).me});
 }
 if(path==='summary')return send(200,snapshot(id));
 if(path==='login'){
  // Already signed in: never replace the session cookie (browsers may prefetch or preload this link).
  if(id)return go(q.get('next')==='year'?'/year/':q.get('next')==='party'?'/party/':q.get('next')==='account'?'/account.html':'/contest.html#list');
  if(/prefetch|prerender/i.test(String(req.headers['sec-purpose']||req.headers.purpose||'')))return send(204,{});
  if(sessions.size>10000)return send(429,{});
  const k=token(),state=token(),ret=site+'/event-api/return/'+state;
  sessions.set(hash(k),{until:Date.now()+600000,ret,year:q.get('next')==='year',party:q.get('next')==='party',cabinet:q.get('next')==='account'});
  const v=new URL(steam);
  for(const [field,val] of Object.entries({ns,mode:'checkid_setup',identity:ns+'/identifier_select',claimed_id:ns+'/identifier_select',return_to:ret,realm:site+'/'}))v.searchParams.set('openid.'+field,val);
  return go(v.href,cookie(k,600));
 }
 if(path==='return'||/^return\/[a-f0-9]{64}$/.test(path)){
  cabinet=!!s?.cabinet;partyLogin=!!s?.party;yearLogin=!!s?.year;
  const get=k=>q.get('openid.'+k),claim=get('claimed_id'),m=claim?.match(/^https:\/\/steamcommunity\.com\/openid\/id\/(7656\d{13})$/);
  if(!s?.ret||s.until<Date.now())return fail('session');
  if(get('mode')==='cancel')return fail('cancel');
  if(get('mode')==='error')return fail('provider');
  if(new Set(q.keys()).size!==q.size)return fail('duplicate');
  if(s.ret!==site+u.pathname)return fail('state');
  const returned=get('return_to');
  if(!returned)return fail('missing_return');
  if(returned!==s.ret){
   if(returned===s.ret+'/')return fail('slash');
   if(returned.startsWith(s.ret+'?'))return fail('suffix');
   if(returned.startsWith(s.ret+'&'))return fail('amp');
   if(returned===encodeURIComponent(s.ret))return fail('encoded');
   return fail('return');
  }
  if(get('ns')!==ns)return fail('namespace');
  if(get('op_endpoint')!==steam)return fail('endpoint');
  if(get('mode')!=='id_res')return fail('mode');
  if(!m||claim!==get('identity'))return fail('identity');
  for(const field of ['op_endpoint','return_to','identity','claimed_id','response_nonce']){
   if(!get('signed')?.split(',').includes(field))return fail('unsigned_'+field);
  }
  sessions.delete(key);
  const body=new URLSearchParams([...q].filter(([k])=>k.startsWith('openid.')));body.set('openid.mode','check_authentication');
  const r=await fetch(steam,{method:'POST',body,headers:{'Content-Type':'application/x-www-form-urlencoded','Accept':'text/plain'},redirect:'error',signal:AbortSignal.timeout(12000)});
  const acc=BigInt(m[1])-base;
  if(!r.ok)return fail('upstream_'+r.status);
  const answer=await r.text();
  if(!/^is_valid:true\s*$/m.test(answer))return fail(answer.includes('is_valid:false')?'signature':'format');
  if(acc<=0||acc>4294967295n)return fail('account');
  console.info('steam-auth','ok');
  const k=token();sessions.set(hash(k),{id:String(acc),until:Date.now()+TTL});saveSessions();
  return go(yearLogin?'/year/':partyLogin?'/party/':cabinet?'/account.html':'/contest.html#list',cookie(k,TTL/1000));
 }
 }
 if(req.method==='POST'&&req.headers.origin===site&&req.headers['x-event']==='1'&&id){
  if(path==='join'||path==='progress'){
   if(req.headers['content-type']?.split(';')[0]!=='application/json')return send(415,{});
   let raw='';for await(const chunk of req){raw+=chunk;if(raw.length>512)return send(413,{})}
   let body;try{body=JSON.parse(raw)}catch{return send(400,{})}
   if(!body||Object.keys(body).some(k=>k!=='contact'))return send(400,{});
   if(sessions.get(key)!==s||s.until<=Date.now())return send(403,{});
   const contact=typeof body.contact==='string'?'@'+body.contact.trim().replace(/^@/,''):'';
   const result=await contestRequest({id,action:path,contact});
   if(sessions.get(key)!==s||s.until<=Date.now())return send(403,{});
   return send(200,{...snapshot(id),result})
  }
  if(path==='logout'){sessions.delete(key);saveSessions();res.setHeader('Set-Cookie',cookie('',0));return send(200,{})}
  if(path==='show'||path==='hide'){
   if(path==='show'){
    if(!snapshot(id).me.checked)return send(409,{});
    const p=await profile(id);if(sessions.get(key)!==s)return send(403,{}); users.set(id,p);
   }else users.delete(id);
   writeFileSync(file+'.tmp',JSON.stringify(Object.fromEntries(users)),{mode:0o600});renameSync(file+'.tmp',file);
   return send(200,snapshot(id));
  }
 }
 send(403,{});
 }catch{if(req.url.startsWith('/event-api/return'))return fail('network');send(503,{})}
}).listen(Number(process.env.EVENT_PORT||8794),'127.0.0.1');
