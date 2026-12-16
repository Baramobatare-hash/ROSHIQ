(()=>{
function steamError(tr){
 const reason=new URLSearchParams(location.search).get('reason');
 if(reason==='provider')return tr('Steam отклонил запрос на вход. Попробуйте войти заново с сайта ROSHIQ.','Steam rejected the sign-in request. Start again from ROSHIQ.');
 if(reason==='cancel')return tr('Вы отменили вход в Steam.','You cancelled Steam sign-in.');
 if(reason==='session'||reason==='state')return tr('Ссылка для входа устарела. Начните вход заново в этом браузере.','This sign-in link has expired. Start again in this browser.');
 if(reason==='network'||reason?.startsWith('upstream_'))return tr('Steam не отвечает. Повторите вход чуть позже.','Steam is unavailable. Please try again later.');
 return tr('Не удалось подтвердить ответ Steam. Начните вход заново.','Could not verify the Steam response. Please sign in again.');
}

const $=id=>document.getElementById(id),tr=(ru,en)=>document.documentElement.lang==='en'?en:ru;
const start=1797336000,end=1800046800;
let data=null,error=false,seq=0;
function tick(){
 const now=Math.floor(Date.now()/1000),before=now<start,left=(before?start:end)-now;
 $('phase').textContent=before?tr('До старта','Starts in'):left>0?tr('До конца конкурса','Time remaining'):tr('Приём заявок завершён','Entries closed');
 $('timeLeft').textContent=left>0?(left>=86400?Math.floor(left/86400)+tr(' д ','d '):'')+[3600,60,1].map((v,i)=>String(Math.floor(left/v)%(i?60:24)).padStart(2,'0')).join(':'):'';
}
function render(){
 tick();
 const me=data?.me;
 $('entered').textContent=data?.count??'—';$('finished').textContent=data?.complete??'—';
 const noun=new Intl.PluralRules('ru').select(data?.count||0);
 $('entered').nextElementSibling.textContent=tr(noun==='one'?'участник':noun==='few'?'участника':'участников','Entered');
 $('signin').hidden=!!me;$('signout').hidden=!me;
 $('share').hidden=!me?.checked&&!me?.visible;
 $('share').textContent=me?.visible?tr('Скрыть мой профиль','Hide my profile'):tr('Показать моё имя Steam, аватар и счёт в рейтинге','Show my Steam name, avatar and score in the standings');
 $('status').textContent=!me?tr('Мой прогресс','My progress'):!me.registered?tr('Заявки пока нет','No entry yet'):me.qualified?tr('Все 10 собраны · вы в розыгрыше','All 10 unlocked · entered in the draw'):tr('Собрано ','Unlocked ')+me.done.length+tr(' из 10',' of 10');
 $('hint').textContent=!me?tr('Войдите через Steam, чтобы увидеть свои ачивки. Участие оформляется в приложении.','Sign in to see your achievements. Enter the contest in the app.'):me.checked?tr('Последняя проверка в приложении · ','Last check in the app · ')+new Date(me.checked*1000).toLocaleString(tr('ru-RU','en-GB'),{timeZone:'Europe/Moscow',dateStyle:'short',timeStyle:'short'})+tr(' мск',' MSK'):tr('Откройте «Ачивки» в ROSHIQ и нажмите «Проверить и участвовать».','Open Achievements in ROSHIQ and select Check and enter.');
 $('notice').textContent=error?tr('Не удалось обновить данные. Повторим через минуту.','Update failed. Retrying in a minute.'):!me&&location.search.includes('login=failed')?steamError(tr):'';
 document.querySelectorAll('#list details').forEach((el,i)=>{
 const yes=me?.done.includes(i)||me?.qualified;
 el.classList.toggle('earned',!!yes);
 const a=el.querySelector('summary');a.setAttribute('aria-label',a.textContent+(yes?tr(' — выполнено',' — unlocked'):''));
 });
 const list=$('leaders');list.replaceChildren();
 if(!data?.board.length)list.textContent=!data?tr('Ожидаем данные сервера','Waiting for server data'):tr('Пока никто не открыл профиль. Участие в рейтинге добровольное.','No public profiles yet. Sharing is optional.');
 let rank=0;
 data?.board.forEach(({name,score,avatar},i)=>{
 if(!i||data.board[i-1].score!==score)rank=i+1;
 const row=document.createElement('div');row.className='leader';row.append('#'+rank);
 if(avatar){const img=new Image();img.alt='';img.referrerPolicy='no-referrer';img.src=avatar;img.onerror=()=>img.remove();row.append(img)}
 const n=document.createElement('span');n.textContent=name;const b=document.createElement('b');b.textContent=score+' / 10';row.append(n,b);list.append(row);
 });
}
async function refresh(action='summary'){
 const current=++seq;
 try{
 const r=await fetch('/event-api/'+action,{method:action==='summary'?'GET':'POST',headers:{'X-Event':'1'},cache:'no-store',signal:AbortSignal.timeout(12000)});
 if(!r.ok)throw Error();
 const next=await r.json();if(seq!==current)return;
 if(action==='logout'){data=null;render();return refresh()}
 data=next;error=false;$('feedback').textContent='';
 }catch{if(seq!==current)return;error=true;if(action!=='summary')$('feedback').textContent=tr('Изменение не подтверждено. Обновите страницу и повторите попытку.','Change not confirmed. Refresh and try again.')}
 render()
}
$('share').onclick=async()=>{$('share').disabled=true;await refresh(data.me.visible?'hide':'show');$('share').disabled=false};
$('signout').onclick=()=>refresh('logout');
document.addEventListener('langchange',render);
window.addEventListener('pageshow',()=>refresh());
window.addEventListener('pagehide',()=>{seq++;data=null;render()});
setInterval(()=>{if(!document.hidden)tick()},1000);
setInterval(()=>{if(!document.hidden&&!$('share').disabled)refresh()},60000);
document.addEventListener('visibilitychange',()=>{if(!document.hidden){tick();refresh()}});
render();
})();
