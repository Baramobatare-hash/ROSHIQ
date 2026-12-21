import {mkdirSync,readFileSync,writeFileSync,renameSync} from 'node:fs';
import {dirname,join} from 'node:path';

const numeric=id=>typeof id==='string'&&/^[1-9]\d{0,11}$/.test(id);
const team=entry=>Array.isArray(entry)&&entry.length===2&&numeric(entry[0])&&
 typeof entry[1]==='string'&&entry[1].trim()&&entry[1].length<=160&&!/[\x00-\x1f\x7f]/.test(entry[1]);

export function teamStore(usersFile,site){
 const dir=join(dirname(usersFile),'followed-teams');
 function load(file){
  try{return new Map(JSON.parse(readFileSync(file,'utf8')))}
  catch(e){if(e.code==='ENOENT')return new Map();throw e}
 }
 return async function(req,id,active,send){
  if(!numeric(id)||!active())return req.method==='GET'?send(200,{id:null,teams:[]}):send(401,{});
  const file=join(dir,id+'.json');
  if(req.method==='GET')return send(200,{id,teams:[...load(file)]});
  if(req.method!=='POST'||req.headers.origin!==site||req.headers['x-event']!=='1'||
   req.headers['content-type']?.split(';')[0]!=='application/json')return send(403,{});
  let size=0;const chunks=[];
  for await(const part of req){
   size+=part.length;if(size>65536)return send(413,{});
   chunks.push(part)
  }
  let data;
  try{data=JSON.parse(Buffer.concat(chunks).toString())}catch{return send(400,{})}
  if(!active()||data?.owner!==id)return send(409,{});
  // Reload after the request body arrives. A single event worker commits each delta without awaiting I/O.
  const teams=load(file);
  if(data.action==='remove'&&numeric(data.team))teams.delete(data.team);
  else if(data.action==='add'&&Array.isArray(data.teams)&&data.teams.length>0&&data.teams.every(team)){
   for(const [key,name] of data.teams)teams.set(key,name.trim())
  }else return send(400,{});
  if(teams.size>500)return send(422,{});
  mkdirSync(dir,{recursive:true,mode:0o700});
  writeFileSync(file+'.tmp',JSON.stringify([...teams]),{mode:0o600,flush:true});
  renameSync(file+'.tmp',file);
  return send(200,{id,teams:[...teams]})
 }
}
