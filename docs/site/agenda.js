(()=>{
const t=(ru,en)=>document.documentElement.lang==='en'?en:ru;
const home=document.querySelector('#coach'),key='rq-teams-v1';
if(!home)return;
const box=document.createElement('section');box.className='w rqAgenda';box.hidden=true;home.before(box);
let data,failed=false,loading=false;
function el(tag,text){const x=document.createElement(tag);x.textContent=text;return x}
async function render(){
 let teams;
 try{teams=new Map(JSON.parse(localStorage.getItem(key)||'[]'))}catch{teams=new Map()}
 box.hidden=!teams.size;if(box.hidden){box.replaceChildren();return}
 const head=el('div',''),link=el('a',t('Все игры →','All games →'));link.href='/matches/?mine=1&tier=all';
 head.append(el('b','★ '+t('Мои команды','My teams')),link);box.replaceChildren(head);
 if(!data&&!failed){
  box.append(el('small',t('Загружаем расписание…','Loading schedule…')));
  if(loading)return;loading=true;
  try{
   const r=await fetch('/matches/agenda.json',{cache:'no-cache',signal:AbortSignal.timeout(9000)});
   if(!r.ok)throw Error();const result=await r.json();if(!Array.isArray(result.games)||Date.now()-result.time*1000>1800000)throw Error();data=result.games
  }catch{failed=true}
  loading=false;render();return
 }
 const list=(data||[]).filter(g=>g.teams.some(([id])=>teams.has(String(id)))).slice(0,4);
 if(!list.length)box.append(el('small',failed?t('Расписание временно недоступно','Schedule unavailable'):t('Ближайших матчей пока нет','No upcoming matches yet')));
 for(const g of list){
  const a=el('a','');a.href='/matches/?tier=all#pro-'+g.id;
  const label=g.live?'LIVE':new Date(g.at*1000).toLocaleString(t('ru-RU','en-GB'),{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'});
  a.append(el('strong',label),el('b',g.teams.map(x=>x[1]).join('  ·  ')),el('small',g.event+' ↗'));box.append(a)
 }
 if(list.length)box.append(el('small',t('Время на твоём устройстве','Times shown in your local time zone')))
}
render();document.addEventListener('langchange',render);
function refreshAgenda(){if(!document.hidden){data=null;failed=false;render()}}
window.addEventListener('storage',e=>{if(e.key===key)render()});
window.addEventListener('pageshow',e=>{if(e.persisted)refreshAgenda()});
setInterval(refreshAgenda,300000);document.addEventListener('visibilitychange',refreshAgenda)
})();
