(()=>{
const $=id=>document.getElementById(id),T=(r,e)=>document.documentElement.lang==='en'?e:r;
const el=(tag,text='',cls='')=>{const n=document.createElement(tag);n.textContent=text;n.className=cls;return n};
let state,writing=false,seq=0,offset=0;
const mode=()=>$('mode').value,classic=()=>mode()!=='carnival',matchMode=r=>r.mode||'carnival';
const option=(id,value)=>Array.from($(id).options).find(o=>o.value===String(value))?.textContent||'';
const options=()=>{for(const id of ['goal','level'])$(id).parentElement.hidden=classic();$('role').parentElement.hidden=!classic()};
function draw(){
 if(!state)return;
 const {me,rooms}=state,mine=rooms.find(r=>r.members.some(m=>m.id===me));
 $('sign').hidden=!!me;$('create').hidden=!me||!!mine;
 options();
 $('online').textContent=T('В поиске · ','Online · ')+state.online;
 $('posting').hidden=!!mine||!me;
 const list=rooms.filter(r=>r===mine||(matchMode(r)===mode()&&
  (!+$('rank').value||Math.floor(r.members[0].rank/10)===+$('rank').value)&&
  (!$('mic').checked||r.mic)&&
  (classic()?(!+$('role').value||!r.members.some(m=>m.role===+$('role').value)):
  ((!+$('level').value||r.level===+$('level').value)&&(!$('goal').value||r.goal===$('goal').value))))).sort((a,b)=>Number(b===mine)-Number(a===mine));
 $('count').textContent=T('Найдено групп · ','Parties found · ')+list.length;
 const box=$('rooms');box.replaceChildren();
 if(!list.length){
  const empty=el('div','','empty');
  empty.append(el('h2',rooms.length?T('Нет совпадений','No matches'):T('Пока нет открытых пати','No parties yet')),el('p',T('Попробуй другие фильтры или собери свою группу.','Try other filters or start a party.'),'partyNote'));
  box.append(empty)
 }
 for(const r of list){
  const own=r===mine,leader=r.members[0].id===me;
  const card=el('article','','hcard'+(own?' mine':'')),head=el('div','','partyTop'),slots=el('div','','partySlots'),foot=el('div','','partyFoot');
  const normal=matchMode(r)!=='carnival',cap=normal?5:4;
  const title=option('mode',matchMode(r))+(normal?'':' · '+option('goal',r.goal));
  slots.classList.toggle('five',normal);
  head.append(el('h2',(own?T('Моя пати · ','My party · '):'')+title),el('span',(r.mic?T('С микрофоном · ','Mic · '):'')+(normal?'':T('Сложность ','Difficulty ')+r.level+' · ')+r.members.length+'/'+cap));
  card.append(head);
  if(r.comment)card.append(el('p',r.comment,'lobbyText'));
  for(const [i,m] of r.members.entries()){
   const a=el('a');a.href='https://steamcommunity.com/profiles/'+(76561197960265728n+BigInt(m.id));a.target='_blank';a.rel='noopener noreferrer';
   if(m.avatar){const img=el('img');img.alt='';img.src=m.avatar;a.append(img)}
   const tier=Math.floor(m.rank/10),rank=T(['','Рекрут','Страж','Рыцарь','Герой','Легенда','Властелин','Божество','Титан'],['','Herald','Guardian','Crusader','Archon','Legend','Ancient','Divine','Immortal'])[tier];
   const info=el('span');info.append(el('b',(i?'':'★ ')+m.name),el('small',rank?rank+(tier<8?' '+m.rank%10:''):T('Нет ранга','No rank data')),el('small',normal?option('role',m.role):'ID '+m.id));a.append(info);slots.append(a)
  }
  const vacant=[1,2,3,4,5].filter(pos=>!r.members.some(m=>m.role===pos));
  if(normal){for(const pos of vacant)slots.append(el('div','+ '+option('role',pos)))}
  else for(let i=r.members.length;i<4;i++)slots.append(el('div',T('+ Свободно','+ Open slot')));
  foot.append(el('span','', 'remaining'));
  foot.firstChild.dataset.end=r.end;
  if(own||(!mine&&r.members.length<cap)){
   const label=leader?T('Закрыть пати','Close party'):own?T('Выйти','Leave'):T('Присоединиться','Join party');
   const btn=el(me?'button':'a',label);
   const choice=el('select');
   if(normal&&!own&&me){
    choice.setAttribute('aria-label',T('Моя позиция','My role'));
    for(const pos of vacant)choice.add(new Option(option('role',pos),pos));
    if(vacant.includes(+$('role').value))choice.value=$('role').value;
    foot.append(choice)
   }
   if(!me)btn.href=$('sign').href;
   else btn.onclick=()=>{if(!leader||confirm(T('Закрыть пати для всех участников?','Close this party for everyone?')))load({action:own?'leave':'join',key:r.key,role:+choice.value})};
   foot.append(btn)
  }else if(r.members.length===cap)foot.append(el('b',T('Состав собран','Full party')));
  card.append(slots,foot);box.append(card)
 }
 clock()
}
function clock(){document.querySelectorAll('#rooms .remaining').forEach(n=>n.textContent=T('Осталось ','Expires in ')+Math.max(0,Math.ceil((n.dataset.end-Date.now()-offset)/60000))+T(' мин · Профили в Steam',' min · Steam profiles'))}
async function load(body){
 if(writing)return;
 const n=++seq;
 if(body){writing=true;$('create').disabled=true;$('notice').textContent=T('Обновляем состав…','Updating party…')}
 try{
  const res=await fetch('/event-api/party',{cache:'no-store',headers:{'X-Party-View':'1'},signal:AbortSignal.timeout(12000),...(body?{method:'POST',headers:{'X-Party-View':'1','Content-Type':'application/json','X-Event':'1'},body:JSON.stringify(body)}:{})});
  if(!res.ok)throw res.status;
  const data=await res.json();if(n!==seq)return;
  offset=data.now-Date.now();
  const changed=JSON.stringify(data.rooms)!==JSON.stringify(state?.rooms)||data.me!==state?.me;
  state=data;
  if(body||$('notice').dataset.error==='1')$('notice').textContent='';
  $('notice').dataset.error='';
  $('online').textContent=T('В поиске · ','Online · ')+state.online;
  if(changed||body||!$('rooms').children.length)draw();else clock()
 }catch(e){
  if(n!==seq)return;
  $('notice').dataset.error='1';
  $('notice').textContent=e===409?T('Состав изменился. Обновляем список.','Roster changed. Refreshing.'):e===429?T('Подожди 5 секунд.','Wait 5 seconds.'):e===401?T('Войди через Steam заново.','Sign in again.'):T('Не удалось обновить список. Повторим через несколько секунд.','Could not refresh. Retrying shortly.');
  if(e===401||e===409)setTimeout(()=>load(),1500)
 }finally{if(body){writing=false;$('create').disabled=false}}
}
$('create').onclick=()=>{
 if(classic()&&!+$('role').value){$('notice').textContent=T('Выбери свою позицию.','Choose your role.');return}
 if(!classic()&&(!+$('level').value||!$('goal').value)){$('notice').textContent=T('Выбери сложность и цель забега.','Select difficulty and goal.');return}
 load({action:'create',mode:mode(),mic:$('mic').checked,comment:$('comment').value,role:classic()?+$('role').value:0,level:+$('level').value,goal:$('goal').value})
};
const param=new URLSearchParams(location.search).get('mode')||sessionStorage.getItem('rqMatchMode');
if(option('mode',param))$('mode').value=param;
options();
for(const id of ['mode','mic','role','rank','level','goal'])$(id).onchange=()=>{options();sessionStorage.setItem('rqMatchMode',mode());history.replaceState(null,'','?mode='+mode());$('notice').textContent='';draw()};
document.addEventListener('langchange',draw);
if(location.search.includes('login=failed'))$('notice').textContent=T('Вход не завершён. Попробуй ещё раз.','Sign-in failed. Try again.');
load();setInterval(()=>{if(!document.hidden)load()},15000);
document.addEventListener('visibilitychange',()=>{if(!document.hidden)load()});
})();
