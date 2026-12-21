(()=>{
'use strict';
const $=s=>document.querySelector(s),all=(s,n=document)=>Array.from(n.querySelectorAll(s)),t=(r,e)=>document.documentElement.lang==='en'?e:r;
const q=$('#mq'),filters=$('.mfilter'),none=$('#mnone'),tv=$('#tv');
if(!q||!filters||!tv)return;
const tabs=document.createElement('div');tabs.className='watchTabs';
const counts=['all','live','soon','past'],labels=()=>[t('Все матчи','All matches'),t('В эфире','Live now'),t('Расписание','Schedule'),t('Результаты','Results')];
const tabButtons=counts.map((key,i)=>{
 const b=document.createElement('button');b.type='button';b.onclick=()=>{mode=key;apply(true)};tabs.append(b);return b
});
const head=$('.msearch').parentElement;
head.insertBefore(tabs,filters);
const searchWrap=$('.msearch');
const tools=document.createElement('div');tools.className='watchTools';head.append(tools);tools.append(filters,searchWrap);
const refresh=document.createElement('button');refresh.type='button';refresh.className='watchRefresh';tools.append(refresh);
const u=new URL(location.href),ru=q.placeholder;
let mode=counts.includes(u.searchParams.get('view'))?u.searchParams.get('view'):'all';
let tier=u.searchParams.get('tier')||'all',rows=[],secs=[],stamp=Date.now(),busy=false;
q.value=(u.searchParams.get('q')||'').slice(0,80);
if(!q.value&&!u.searchParams.has('tier'))try{tier=localStorage.getItem('roshiq-mf2')||'all'}catch{}
const followKey='rq-teams-v1';
function readTeams(){
 try{return new Map(JSON.parse(localStorage.getItem(followKey)||'[]').filter(([id,name])=>/^\d+$/.test(id)&&typeof name==='string'))}catch{return new Map()}
}
const node=(tag,text,cls)=>{const n=document.createElement(tag);n.className=cls||'';n.textContent=text;return n};
function calendarFile(row){
 const at=Number(row.dataset.at)*1000;
 const title=all('.tm .nm',row).map(n=>n.textContent).join(' vs ').replace(/[\r\n]/g,' ').replace(/[\\,;]/g,'\\$&');
 const date=d=>new Date(d).toISOString().replace(/[-:]/g,'').split('.')[0]+'Z';
 const lines=['BEGIN:VCALENDAR','VERSION:2.0','PRODID:-//ROSHIQ//Dota 2//EN','BEGIN:VEVENT','UID:'+row.id+'@roshiq.ru','DTSTAMP:'+date(Date.now()),'DTSTART:'+date(at),'SUMMARY:'+title,'URL:https://roshiq.ru/matches/?tier=all#'+row.id,'BEGIN:VALARM','TRIGGER:-PT15M','ACTION:DISPLAY','DESCRIPTION:'+title,'END:VALARM','END:VEVENT','END:VCALENDAR',''];
 const a=document.createElement('a');
 a.href=URL.createObjectURL(new Blob([lines.join('\r\n')],{type:'text/calendar;charset=utf-8'}));
 a.download=row.id+'.ics';document.body.append(a);a.click();a.remove();setTimeout(()=>URL.revokeObjectURL(a.href),30000)
}

let teams=readTeams(),only=u.searchParams.get('mine')==='1',spoilers=false;
try{spoilers=localStorage.getItem('rq-hide-scores')==='1'}catch{}
const mine=node('button','','onlyTeams'),mask=node('button','','hideScores'),chips=node('div','','teamChips');
tabs.append(mine,mask);tools.after(chips);
mine.onclick=()=>{only=!only;apply(true)};
mask.onclick=()=>{spoilers=!spoilers;try{localStorage.setItem('rq-hide-scores',spoilers?'1':'0')}catch{};decorate()};
function toggleTeam(id,name){
 if(teams.has(id))teams.delete(id);else teams.set(id,name);
 try{localStorage.setItem(followKey,JSON.stringify([...teams]))}catch{teams=readTeams();chips.textContent=t('Разреши хранение данных в браузере.','Enable browser storage.');return}
 if(!teams.size)only=false;
 apply(true)
}
function controls(){
 for(const {n,i} of rows){
  for(const tm of all('.tm[data-team]',n)){
   const id=tm.dataset.team,name=tm.querySelector('.nm').textContent;
   if(!Number(id)||name==='TBD'||tm.querySelector('.starTeam'))continue;
   const b=node('button','','starTeam');b.type='button';tm.prepend(b);
   b.onclick=()=>toggleTeam(id,name)
  }
  if(i===2&&+n.dataset.at*1000>Date.now()&&!n.querySelector('.addTime')){
   const b=node('button','','addTime');b.onclick=()=>calendarFile(n);n.querySelector('.meta').append(b)
  }
 }
}
function decorate(){
 mine.textContent='★ '+t('Мои команды','My teams')+' · '+teams.size;
 mine.setAttribute('aria-pressed',String(only));
 mask.textContent=spoilers?t('Показать счёт','Show scores'):t('Скрыть счёт','Hide scores');
 mask.setAttribute('aria-pressed',String(spoilers));document.body.classList.toggle('noScores',spoilers);
 chips.replaceChildren();
 if(only){
  chips.append(node('small',teams.size?t('Сохранено в этом браузере','Saved in this browser'):t('Нажми ☆ у команды, чтобы следить за её матчами.','Select ☆ next to a team to follow its games.')));
  for(const [id,name] of teams){
   const b=node('button',name+' ×');b.title=t('Убрать из избранного','Unfollow')+' · '+name;b.onclick=()=>toggleTeam(id,name);chips.append(b)
  }
 }
 for(const b of all('.starTeam')){
  const on=teams.has(b.parentElement.dataset.team);
  b.textContent=on?'★':'☆';b.setAttribute('aria-pressed',String(on));
  b.title=(on?t('Убрать из избранного','Unfollow'):t('В избранное','Follow'))+' · '+b.parentElement.querySelector('.nm').textContent;b.setAttribute('aria-label',b.title)
 }
 for(const b of all('.addTime')){b.textContent=t('+ В календарь','+ Calendar');b.title=t('Скачать .ics с напоминанием за 15 минут','Download .ics with a 15-minute reminder')}
}
window.addEventListener('storage',e=>{if(e.key===followKey){teams=readTeams();apply(false)}});


const norm=s=>s.toLowerCase().replace(/ё/g,'е').replace(/\s+/g,' ').trim();
function buttonText(){refresh.textContent=busy?t('Обновляю…','Updating…'):t('↻ Обновить','↻ Refresh')}
function index(){
 secs=all('.hbody>.msec');
 rows=secs.flatMap((sec,i)=>all('.mt',sec).map(n=>({n,i:i+1,tier:n.dataset.g,s:norm(n.textContent),ids:all(".tm[data-team]",n).map(tm=>tm.dataset.team)})));
 for(const b of all('button',filters)){
  const n=rows.filter(x=>x.tier===b.dataset.f||b.dataset.f==='all').length;
  b.lastElementChild.textContent=n;b.disabled=!n&&b.dataset.f!=='all';
  b.onclick=()=>{tier=b.dataset.f;apply(true)}
 }
 controls();
 if(!rows.some(x=>x.tier===tier))tier='all';
}
function translate(root){
 for(const n of all('[data-en]',root)){
  if(n.dataset.ru===undefined)n.dataset.ru=n.textContent;
  n.textContent=t(n.dataset.ru,n.dataset.en)
 }
}
function apply(save){
 const words=norm(q.value).split(' ').filter(Boolean);
 const totals=[0,0,0,0];
 for(const {n,i,s,ids,tier:g} of rows){
  const match=(!only||!teams.size||ids.some(id=>teams.has(id)))&&(tier==='all'||g===tier)&&words.every(w=>s.includes(w));
  if(match){totals[0]++;totals[i]++}
  n.hidden=!match||(mode!=='all'&&mode!==counts[i])
 }
 for(const sec of secs){
  for(const day of all('.day',sec))day.hidden=!day.querySelector('.mt:not([hidden])');
  sec.hidden=!sec.querySelector('.mt:not([hidden])')
 }
 none.hidden=totals[counts.indexOf(mode)]>0;
 if(!none.hidden)none.querySelector('p').textContent=words.length||tier!=='all'?t('По этим фильтрам матчей нет.','No matches for these filters.'):mode==='live'?t('Сейчас нет активных матчей.','No matches live right now.'):t('Здесь пока нет матчей.','No matches here yet.');
 for(const b of all('button',filters)){
  b.classList.toggle('on',b.dataset.f===tier);b.setAttribute('aria-pressed',String(b.dataset.f===tier))
 }
 decorate();
 if(!none.hidden&&only&&teams.size&&!words.length&&tier==='all')none.querySelector('p').textContent=t('У избранных команд здесь пока нет матчей.','No matches here for your teams.');
 const names=labels();
 tabButtons.forEach((b,i)=>{
  b.textContent=names[i]+' · '+totals[i];b.setAttribute('aria-pressed',String(counts[i]===mode))
 });
 if(save){
  const url=new URL(location.href);
  try{localStorage.setItem('roshiq-mf2',tier)}catch{}
  for(const [key,val] of [['view',mode==='all'?'':mode],['tier',tier],['q',q.value.trim()]])val?url.searchParams.set(key,val):url.searchParams.delete(key);
  if(only)url.searchParams.set('mine','1');else url.searchParams.delete('mine');history.replaceState(history.state,'',url)
 }
}
const clear=document.createElement('button');clear.type='button';clear.className='watchReset';
clear.onclick=()=>{only=false;mode=tier='all';q.value='';apply(true)};none.append(clear);
q.maxLength=80;q.oninput=()=>apply(true);
const chatBtn=document.createElement('button'),chat=$('.tv-chat iframe'),player=$('.tv-player iframe');
chatBtn.className='watchChat';chatBtn.type='button';$('.tv-ext').before(chatBtn);
let wantChat=false;
function syncChat(){
 const canChat=!tv.hidden&&!tv.classList.contains('nochat')&&matchMedia('(min-width:981px)').matches;
 const on=canChat&&wantChat;
 chatBtn.hidden=!canChat;chatBtn.textContent=on?t('Скрыть чат','Hide chat'):t('Чат','Chat');
 chatBtn.setAttribute('aria-pressed',String(on));tv.classList.toggle('wideWatch',!on);
 const src=on?chat.dataset.channel:'about:blank';
 if(src&&chat.getAttribute('src')!==src)chat.src=src
}
chatBtn.onclick=()=>{wantChat=!wantChat;syncChat()};
new MutationObserver(syncChat).observe(chat,{attributes:true,attributeFilter:['data-channel']});
let opener;
document.addEventListener('click',e=>{const b=e.target.closest('.watch.wplay');if(b)opener=b},true);
new MutationObserver(()=>{
 if(tv.hidden){opener?.focus({preventScroll:true});opener=null}
 else $('.tv-x').focus({preventScroll:true});
 syncChat()
}).observe(tv,{attributes:true,attributeFilter:['hidden']});
function fit(){
 const top=$('.tv-top').offsetHeight;
 tv.style.setProperty('--watchHeight',Math.max(100,innerHeight-top-(innerWidth<=640?4:54))+'px')
}
new ResizeObserver(fit).observe($('.tv-top'));
window.addEventListener('resize',()=>{fit();syncChat()});
function language(){
 q.placeholder=t(ru,q.dataset.enPlaceholder);q.setAttribute('aria-label',q.placeholder);
 filters.setAttribute('aria-label',t('Уровень турниров','Tournament tier'));
 clear.textContent=t('Показать все матчи','Show all matches');
 $('.tv-x').setAttribute('aria-label',t('Закрыть','Close'));
 player.title=t('Трансляция','Stream');chat.title=t('Чат','Chat');syncChat();buttonText();apply(false)
}
let lastHTML='';
async function update(auto){
 if(busy||document.hidden||!tv.hidden)return;
 busy=true;buttonText();refresh.disabled=true;let failed=false;
 try{
  const response=await fetch('/matches/',{cache:'no-cache',signal:AbortSignal.timeout(14000)});
  if(!response.ok)throw Error();
  const html=await response.text();stamp=Date.now();
  if(html===lastHTML||!tv.hidden||document.hidden)return;
  const template=document.createElement('template');template.innerHTML=html;
  const fresh=all('.hbody>.msec',template.content);
  if(fresh.length!==3||secs.length!==3)throw Error();
  if(auto&&secs.some(s=>s.contains(document.activeElement)))return;
  const normKey=n=>n.querySelector('.row')?.textContent.replace(/\s+/g,' ').trim();
  const anchor=rows.find(x=>!x.n.hidden&&x.n.getBoundingClientRect().bottom>85);
  const y=anchor?.n.getBoundingClientRect().top;
  fresh.forEach((s,i)=>{translate(s);secs[i].replaceWith(s)});
  const src=template.content.querySelector('.hbody>.src');if(src){translate(src);$('.hbody>.src')?.replaceWith(src)}
  index();apply(false);lastHTML=html;
  if(anchor&&y<160){
   const target=rows.find(x=>!x.n.hidden&&normKey(x.n)===normKey(anchor.n));
   if(target)window.scrollBy({top:target.n.getBoundingClientRect().top-y,behavior:'instant'})
  }
 }catch{failed=true}
 finally{
  busy=false;refresh.disabled=false;buttonText();
  if(failed)refresh.textContent=t('↻ Повторить','↻ Retry');
  else if(!auto){refresh.textContent=t('✓ Обновлено','✓ Updated');setTimeout(buttonText,2200)}
 }
}
refresh.onclick=()=>update(false);
function check(){if(Date.now()-stamp>=300000)update(true)}
setInterval(check,30000);document.addEventListener('visibilitychange',check);
index();language();
if(/^#pro-[0-9]+$/.test(location.hash))requestAnimationFrame(()=>$(location.hash)?.scrollIntoView({block:'center'}));document.addEventListener('langchange',language)
})();
