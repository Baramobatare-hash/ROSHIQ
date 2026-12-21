(()=>{
const $=id=>document.getElementById(id),T=(r,e)=>document.documentElement.lang==='en'?e:r;
const el=(tag,text='',cls='')=>{const n=document.createElement(tag);n.textContent=text;n.className=cls;return n};
let state,writing=false,seq=0,offset=0;
function draw(){
 if(!state)return;
 const {me,rooms}=state,mine=rooms.find(r=>r.members.some(m=>m.id===me));
 $('sign').hidden=!!me;$('create').hidden=!me||!!mine;
 const list=rooms.filter(r=>r===mine||((!+$('level').value||r.level===+$('level').value)&&(!$('goal').value||r.goal===$('goal').value))).sort((a,b)=>Number(b===mine)-Number(a===mine));
 $('count').textContent=T('Найдено групп · ','Parties found · ')+list.length;
 const box=$('rooms');box.replaceChildren();
 if(!list.length){
  const empty=el('div','','empty');
  empty.append(el('h2',rooms.length?T('Нет совпадений','No matches'):T('Пока нет открытых пати','No parties yet')),el('p',T('Выбери сложность и цель, чтобы собрать свою группу.','Select a difficulty and goal to start a party.'),'partyNote'));
  box.append(empty)
 }
 for(const r of list){
  const own=r===mine,leader=r.members[0].id===me;
  const card=el('article','','hcard'+(own?' mine':'')),head=el('div','','partyTop'),slots=el('div','','partySlots'),foot=el('div','','partyFoot');
  const goal=Array.from($('goal').options).find(o=>o.value===r.goal).textContent;
  head.append(el('h2',(own?T('Моя пати · ','My party · '):'')+goal),el('span',T('Сложность ','Difficulty ')+r.level+'   ·   '+r.members.length+'/4'));
  for(const [i,m] of r.members.entries()){
   const a=el('a');a.href='https://steamcommunity.com/profiles/'+(76561197960265728n+BigInt(m.id));a.target='_blank';a.rel='noopener noreferrer';
   if(m.avatar){const img=el('img');img.alt='';img.src=m.avatar;a.append(img)}
   const tier=Math.floor(m.rank/10),rank=T(['','Рекрут','Страж','Рыцарь','Герой','Легенда','Властелин','Божество','Титан'],['','Herald','Guardian','Crusader','Archon','Legend','Ancient','Divine','Immortal'])[tier];
   const info=el('span');info.append(el('b',(i?'':'★ ')+m.name),el('small',rank?rank+(tier<8?' '+m.rank%10:''):T('Нет ранга','No rank data')),el('small','ID '+m.id));a.append(info);slots.append(a)
  }
  for(let i=r.members.length;i<4;i++)slots.append(el('div',T('+ Свободно','+ Open slot')));
  foot.append(el('span','', 'remaining'));
  foot.firstChild.dataset.end=r.end;
  if(own||(!mine&&r.members.length<4)){
   const label=leader?T('Закрыть пати','Close party'):own?T('Выйти','Leave'):T('Присоединиться','Join party');
   const btn=el(me?'button':'a',label);
   if(!me)btn.href=$('sign').href;
   else btn.onclick=()=>{if(!leader||confirm(T('Закрыть пати для всех участников?','Close this party for everyone?')))load({action:own?'leave':'join',key:r.key})};
   foot.append(btn)
  }else if(r.members.length===4)foot.append(el('b',T('Состав собран','Full party')));
  card.append(head,slots,foot);box.append(card)
 }
 clock()
}
function clock(){document.querySelectorAll('#rooms .remaining').forEach(n=>n.textContent=T('Осталось ','Expires in ')+Math.max(0,Math.ceil((n.dataset.end-Date.now()-offset)/60000))+T(' мин · Профили в Steam',' min · Steam profiles'))}
async function load(body){
 if(writing)return;
 const n=++seq;
 if(body){writing=true;$('create').disabled=true;$('notice').textContent=T('Обновляем состав…','Updating party…')}
 try{
  const res=await fetch('/event-api/party',{cache:'no-store',signal:AbortSignal.timeout(12000),...(body?{method:'POST',headers:{'Content-Type':'application/json','X-Event':'1'},body:JSON.stringify(body)}:{})});
  if(!res.ok)throw res.status;
  const data=await res.json();if(n!==seq)return;
  offset=data.now-Date.now();
  const changed=JSON.stringify(data.rooms)!==JSON.stringify(state?.rooms)||data.me!==state?.me;
  state=data;
  if(body||$('notice').dataset.error==='1')$('notice').textContent='';
  $('notice').dataset.error='';
  if(changed||body||!$('rooms').children.length)draw();else clock()
 }catch(e){
  if(n!==seq)return;
  $('notice').dataset.error='1';
  $('notice').textContent=e===409?T('Состав изменился. Обновляем список.','Roster changed. Refreshing.'):e===429?T('Подожди 5 секунд.','Wait 5 seconds.'):e===401?T('Войди через Steam заново.','Sign in again.'):T('Не удалось обновить список. Повторим через несколько секунд.','Could not refresh. Retrying shortly.');
  if(e===401||e===409)setTimeout(()=>load(),1500)
 }finally{if(body){writing=false;$('create').disabled=false}}
}
$('create').onclick=()=>{
 if(!+$('level').value||!$('goal').value){$('notice').textContent=T('Выбери сложность и цель забега.','Select difficulty and goal.');return}
 load({action:'create',level:+$('level').value,goal:$('goal').value})
};
for(const id of ['level','goal'])$(id).onchange=()=>{$('notice').textContent='';draw()};
document.addEventListener('langchange',draw);
if(location.search.includes('login=failed'))$('notice').textContent=T('Вход не завершён. Попробуй ещё раз.','Sign-in failed. Try again.');
load();setInterval(()=>{if(!document.hidden)load()},15000);
document.addEventListener('visibilitychange',()=>{if(!document.hidden)load()});
})();
