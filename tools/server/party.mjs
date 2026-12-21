import {randomUUID} from 'node:crypto';
import {readFileSync,existsSync,writeFileSync,renameSync} from 'node:fs';
export function lobby(file,profile,site){
 let rooms=existsSync(file)?JSON.parse(readFileSync(file,'utf8')):[];
 const online=new Map();
 const recent=new Map(),active=new Set();
 function commit(next){
  writeFileSync(file+'.tmp',JSON.stringify(next),{mode:0o600});renameSync(file+'.tmp',file);rooms=next;
 }
 function prune(){
  for(const [k,until] of online)if(until<=Date.now())online.delete(k);
  const live=rooms.filter(r=>r.end>Date.now());
  if(live.length!==rooms.length)commit(live);
  for(const [k,v] of recent)if(v<Date.now())recent.delete(k)
 }
 setInterval(()=>{try{prune()}catch{console.error('party cleanup failed')}},30000).unref();
 async function member(id){
  const [p,rank]=await Promise.all([profile(id).catch(()=>null),
   fetch('https://api.opendota.com/api/players/'+id,{signal:AbortSignal.timeout(4200)}).then(r=>r.ok?r.json():null).then(p=>p?.rank_tier).catch(()=>null)]);
  return {id,name:p?.name||'Dota '+id,avatar:p?.avatar||'',rank:Number.isInteger(rank)?rank:null}
 }
 return async(req,id,valid,send)=>{
  prune();
  if(id&&valid()&&req.headers['x-party-view']==='1')online.set(id,Date.now()+45000);
  const view=()=>send(200,{me:id,rooms,online:online.size,now:Date.now()});
  if(req.method==='GET')return view();
  if(!id||!valid())return send(401,{});
  if(req.method!=='POST'||req.headers.origin!==site||req.headers['x-event']!=='1'||req.headers['content-type']!=='application/json')return send(403,{});
  let raw='';for await(const part of req){raw+=part;if(raw.length>512)return send(413,{})}
  let data;try{data=JSON.parse(raw)}catch{return send(400,{})}
  const {action,key,level,goal,mode='carnival',mic=false,role=0,comment=''}=data||{};
  const classic=mode!=='carnival';
  if(!['carnival','ranked','normal','turbo'].includes(mode)||typeof mic!=='boolean'||typeof comment!=='string'||comment.length>120||/[\x00-\x1f\u202a-\u202e\u2066-\u2069]/u.test(comment)||![0,1,2,3,4,5].includes(role))return send(400,{});
  if(!['create','join','leave'].includes(action))return send(400,{});
  if(action==='create'&&!classic&&(![1,2,3,4,5].includes(level)||!['clear','learn','farm','achieve'].includes(goal)))return send(400,{});
  if(active.has(id)||recent.get(id)>Date.now()&&action!=='leave')return send(429,{});
  active.add(id);
  try{
   const mine=()=>rooms.find(r=>r.members.some(p=>p.id===id));
   const available=()=>rooms.find(r=>r.key===key&&r.members.length<((r.mode||'carnival')==='carnival'?4:5)&&
    ((r.mode||'carnival')==='carnival'||role&&!r.members.some(m=>m.role===role)));
   if(action==='leave'){
    if(!valid()||!mine()||mine().key!==key)return send(409,{});
    commit(rooms.flatMap(r=>r.key!==key?[r]:r.members[0].id===id?[]:[{...r,members:r.members.filter(m=>m.id!==id)}]));
    return view()
   }
   if(action==='create'&&classic&&!role)return send(400,{});
   if(mine()||action==='join'&&!available()||rooms.length>=250&&action==='create')return send(409,{});
   recent.set(id,Date.now()+5000);
   const player={...await member(id),role:action==='create'&&!classic?0:role};prune();
   if(!valid())return send(401,{});
   if(mine())return send(409,{});
   if(action==='create'){
    if(rooms.length>=250)return send(409,{});
    commit([{key:randomUUID(),mode,mic,comment:comment.trim(),level:classic?null:level,goal:classic?null:goal,end:Date.now()+1800000,members:[player]},...rooms])
   }else{
    if(!available())return send(409,{});
    commit(rooms.map(r=>r.key===key?{...r,members:[...r.members,player]}:r))
   }
   return view()
  }finally{active.delete(id)}
 }
}
