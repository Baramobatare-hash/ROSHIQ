(()=>{
'use strict';
const key='rq-teams-v1',tick='rq-teams-change',url='/event-api/teams';
const t=(ru,en)=>document.documentElement.lang==='en'?en:ru;
let owner=null,list=new Map(),busy=false,ready=false,error='',repeat=false,last='';
const waiting=[];
function guest(){
 try{return new Map(JSON.parse(localStorage.getItem(key)||'[]').filter(x=>Array.isArray(x)&&/^[1-9]\d{0,11}$/.test(x[0])&&typeof x[1]==='string'))}
 catch{return new Map()}
}
function notify(){
 try{localStorage.setItem(tick,String(Date.now()))}catch{}
}
function render(force=false){
 const fingerprint=JSON.stringify([owner,[...list],error,ready]);
 if(!force&&last===fingerprint)return;
 last=fingerprint;
 document.dispatchEvent(new Event('rqteams'));
 account()
}
async function api(data){
 const r=await fetch(url,{cache:'no-store',signal:AbortSignal.timeout(9000),...(data?{method:'POST',headers:{'Content-Type':'application/json','X-Event':'1'},body:JSON.stringify(data)}:{})});
 if(r.status===401&&!data)return {id:null,teams:[]};
 if(!r.ok)throw Error(String(r.status));
 const result=await r.json();
 if(!Array.isArray(result.teams)||!(result.id===null||/^[1-9]\d+$/.test(result.id)))throw Error('invalid');
 return result
}
function accept(data){owner=data.id;list=owner?new Map(data.teams):guest();ready=true;error=''}
function failed(e){
 error=e.message==='422'?'limit':'failed';
 if(['401','409'].includes(e.message)){owner=null;list=new Map();ready=false;repeat=true}
}
function done(){
 busy=false;render();
 while(waiting.length){
  const next=waiting.shift();
  if(next.owner===owner&&ready){change(next.id,next.name,next.add);return}
 }
 if(repeat){repeat=false;refresh()}
}
async function refresh(){
 if(busy){repeat=true;return}
 busy=true;
 try{
  const data=await api();
  accept(data);
  if(owner){
   const saved=guest();
   if(saved.size){
    const missing=[...saved].filter(([id])=>!list.has(id));
    if(missing.length)accept(await api({owner,action:'add',teams:missing}));
    try{if(JSON.stringify([...guest()])===JSON.stringify([...saved]))localStorage.removeItem(key)}catch{}
    notify()
   }
  }
 }catch(e){failed(e)}
 finally{done()}
}
async function change(id,name,add){
 if(!ready)return;
 if(busy){waiting.push({id,name,add,owner});return}
 busy=true;
 try{
  if(owner){
   accept(await api(add?{owner,action:'add',teams:[[id,name]]}:{owner,action:'remove',team:id}));
   notify()
  }else{
   const next=guest();if(add)next.set(id,name);else next.delete(id);
   if(next.size>500)throw Error('422');
   localStorage.setItem(key,JSON.stringify([...next]));list=next;error=''
  }
 }catch(e){failed(e)}
 finally{done()}
}
function status(){
 if(error==='limit')return t('Лимит — 500 команд. Убери лишние и повтори синхронизацию.','Limit of 500 teams. Remove some and retry.');
 if(error)return t('Не удалось синхронизировать команды.','Could not sync teams.');
 if(!ready)return t('Загружаем команды…','Loading teams…');
 return t('Только на этом устройстве. Войди через Steam для синхронизации.','On this device only. Sign in with Steam to sync.')
}
function label(){return owner&&!error?t('Сохранено в кабинете ROSHIQ · доступно на других устройствах','Saved to your ROSHIQ profile · synced across devices'):status()}
const panel=document.getElementById('accountTeams'),member=document.getElementById('member');
function make(tag,value){const el=document.createElement(tag);el.textContent=value;return el}
function account(){
 if(!panel)return;
 panel.hidden=member.hidden||(!owner&&!error);
 panel.replaceChildren();if(panel.hidden)return;
 const row=make('div',''),link=make('a',list.size?t('Мои матчи →','My fixtures →'):t('Выбрать команды →','Choose teams →'));
 link.href=list.size?'/matches/?mine=1&tier=all':'/matches/?tier=all';
 row.append(make('b','★ '+t('Мои команды','My teams')+' · '+list.size),link);
 const chips=make('div','');chips.className='teamChips';
 for(const [id,name] of list){
  const btn=make('button',name+' ×');btn.type='button';btn.title=t('Убрать из избранного','Unfollow')+' · '+name;btn.setAttribute('aria-label',btn.title);
  btn.onclick=()=>change(id,name,false);chips.append(btn)
 }
 if(error){const retry=make('button',t('Повторить','Retry'));retry.onclick=refresh;chips.append(retry)}
 panel.append(row,chips,make('small',list.size||error?label():t('Отметь команды звёздочкой в «Матчах». Расписание появится на главной.','Star teams in Matches to see their schedule on the home page.')))
}
window.rqTeams={get list(){return new Map(list)},get ready(){return ready},get error(){return error},get owner(){return owner},change,refresh,label};
if(panel){
 new MutationObserver(account).observe(member,{attributes:true,attributeFilter:['hidden']});
 document.getElementById('reload').addEventListener('click',refresh);
 document.getElementById('exit').addEventListener('click',()=>{waiting.length=0;owner=null;ready=false;list.clear();render();setTimeout(refresh,1200)})
 if(!member.hidden)account()
}
document.addEventListener('langchange',account);
document.addEventListener('visibilitychange',()=>{if(!document.hidden)refresh()});
window.addEventListener('storage',e=>{if(e.key===tick||e.key===key)refresh()});
window.addEventListener('pageshow',e=>{if(e.persisted)refresh()});
setInterval(()=>{if(!document.hidden)refresh()},45000);
refresh()
})();
