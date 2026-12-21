(()=>{
const names={"1": "Anti-Mage", "2": "Axe", "3": "Bane", "4": "Bloodseeker", "5": "Crystal Maiden", "6": "Drow Ranger", "7": "Earthshaker", "8": "Juggernaut", "9": "Mirana", "10": "Morphling", "11": "Shadow Fiend", "12": "Phantom Lancer", "13": "Puck", "14": "Pudge", "15": "Razor", "16": "Sand King", "17": "Storm Spirit", "18": "Sven", "19": "Tiny", "20": "Vengeful Spirit", "21": "Windranger", "22": "Zeus", "23": "Kunkka", "25": "Lina", "26": "Lion", "27": "Shadow Shaman", "28": "Slardar", "29": "Tidehunter", "30": "Witch Doctor", "31": "Lich", "32": "Riki", "33": "Enigma", "34": "Tinker", "35": "Sniper", "36": "Necrophos", "37": "Warlock", "38": "Beastmaster", "39": "Queen of Pain", "40": "Venomancer", "41": "Faceless Void", "42": "Wraith King", "43": "Death Prophet", "44": "Phantom Assassin", "45": "Pugna", "46": "Templar Assassin", "47": "Viper", "48": "Luna", "49": "Dragon Knight", "50": "Dazzle", "51": "Clockwerk", "52": "Leshrac", "53": "Nature's Prophet", "54": "Lifestealer", "55": "Dark Seer", "56": "Clinkz", "57": "Omniknight", "58": "Enchantress", "59": "Huskar", "60": "Night Stalker", "61": "Broodmother", "62": "Bounty Hunter", "63": "Weaver", "64": "Jakiro", "65": "Batrider", "66": "Chen", "67": "Spectre", "68": "Ancient Apparition", "69": "Doom", "70": "Ursa", "71": "Spirit Breaker", "72": "Gyrocopter", "73": "Alchemist", "74": "Invoker", "75": "Silencer", "76": "Outworld Destroyer", "77": "Lycan", "78": "Brewmaster", "79": "Shadow Demon", "80": "Lone Druid", "81": "Chaos Knight", "82": "Meepo", "83": "Treant Protector", "84": "Ogre Magi", "85": "Undying", "86": "Rubick", "87": "Disruptor", "88": "Nyx Assassin", "89": "Naga Siren", "90": "Keeper of the Light", "91": "Io", "92": "Visage", "93": "Slark", "94": "Medusa", "95": "Troll Warlord", "96": "Centaur Warrunner", "97": "Magnus", "98": "Timbersaw", "99": "Bristleback", "100": "Tusk", "101": "Skywrath Mage", "102": "Abaddon", "103": "Elder Titan", "104": "Legion Commander", "105": "Techies", "106": "Ember Spirit", "107": "Earth Spirit", "108": "Underlord", "109": "Terrorblade", "110": "Phoenix", "111": "Oracle", "112": "Winter Wyvern", "113": "Arc Warden", "114": "Monkey King", "119": "Dark Willow", "120": "Pangolier", "121": "Grimstroke", "123": "Hoodwink", "126": "Void Spirit", "128": "Snapfire", "129": "Mars", "131": "Ringmaster", "135": "Dawnbreaker", "136": "Marci", "137": "Primal Beast", "138": "Muerta", "145": "Kez", "150": "Bex & Bogg", "155": "Largo"};

const $=s=>document.querySelector(s),home=$('#myGame'),pro=$('.scoreboard');
const english=()=>document.documentElement.lang==='en',t=(ru,en)=>english()?en:ru;
function el(tag,cls='',value=''){const n=document.createElement(tag);n.className=cls;n.textContent=value;return n}
function button(label,fn,cls=''){const b=el('button',cls,label);b.type='button';b.onclick=fn;return b}
function link(label,url,cls=''){let a=el('a',cls,label);a.href=url;return a}
const won=m=>(m.player_slot<128)===m.radiant_win,hero=m=>names[m.hero_id]||t('Герой','Hero'),score=m=>[m.kills,m.deaths,m.assists].map(x=>x??'–').join(' / '),rate=a=>a.length?Math.round(100*a.filter(won).length/a.length)+'%':'—';
const portrait=m=>names[m?.hero_id]?'site/portraits/'+Number(m.hero_id)+'.png':'site/logo-orange.png';
const pretty=m=>new Date(m.start_time*1000).toLocaleString(t('ru-RU','en-GB'),{day:'numeric',month:'long',hour:'2-digit',minute:'2-digit'});
const result=m=>won(m)?t('Победа','Victory'):t('Поражение','Defeat');
const api=async(path,ms=9000)=>{const r=await fetch(path,{cache:'no-store',signal:AbortSignal.timeout(ms)});if(!r.ok)throw Error(r.status);return r.json()};
const matches=rows=>rows.filter(m=>m.game_mode!==19&&m.lobby_type!==12&&Number.isSafeInteger(m.match_id)&&Number.isInteger(m.player_slot)&&typeof m.radiant_win==='boolean'&&m.start_time&&m.duration).sort((a,b)=>b.start_time-a.start_time);
const endpoint=id=>'https://api.opendota.com/api/players/'+id;
async function week(id,recent){
 const cutoff=Date.now()/1000-7*86400;
 if(recent.length&&recent.at(-1).start_time<cutoff)return {rows:recent.filter(m=>m.start_time>=cutoff)};
 try{
 const rows=matches(await api(endpoint(id)+'/matches?date=8&project=game_mode&project=lobby_type&project=hero_id&project=kills&project=deaths&project=assists',6500));
 const all=new Map([...rows,...recent].map(g=>[g.match_id,g]));
 return {rows:[...all.values()].filter(m=>m.start_time>=cutoff)}
 }catch{return {rows:recent.filter(m=>m.start_time>=cutoff),partial:true}}
}
function rank(p){
 let r=p?.rank_tier||0,i=Math.floor(r/10);
 const name=t(['','Рекрут','Страж','Рыцарь','Герой','Легенда','Властелин','Божество','Титан'],['','Herald','Guardian','Crusader','Archon','Legend','Ancient','Divine','Immortal'])[i];
 return name?name+(i===8?(p.leaderboard_rank?' #'+p.leaderboard_rank:''):' '+(['','I','II','III','IV','V'][r%10]||'')):t('Ранг неизвестен','Rank unavailable')
}
function tip(g,games){
 const m=state.match,me=m?.players?.find(p=>p.player_slot===g.player_slot);
 if(!me&&!state.rosterError)return t('Проверяю эпизоды…','Checking the match…');
 const r=RQReview.review(m||g,me||g,games,english());
 return r.goal||r.check
}
let state,seq=0,expiry;
function show(on){home.hidden=!on;pro.hidden=on;document.dispatchEvent(new CustomEvent('playerstatus',{detail:on}))}
function rosterDraft(players,slot,lang){
 if(!Array.isArray(players)||players.length!==10)return '';
 const slots=new Set(),ids=new Set(),friends=[],enemies=[];
 let self;
 for(const p of players){
  const s=p?.player_slot,id=p?.hero_id;
  if(!Number.isInteger(s)||!(s>=0&&s<5||s>=128&&s<133)||slots.has(s)||!Number.isInteger(id)||id<1||id>9999||ids.has(id))return '';
  slots.add(s);ids.add(id);
  if(s===slot)self=id;
  else if((slot<128)===(s<128))friends.push(id);
  else enemies.push(id)
 }
 if(!self||friends.length!==4||enemies.length!==5)return '';
 return '/meta.html?lang='+(lang==='en'?'en':'ru')+'&picks='+[enemies.join('-'),friends.join('-'),self,0,'ALL'].join('.')+'#draft'
}

function lineup(s){
 const {g}=s,box=el('section','pf-lineup');
 box.setAttribute('aria-label',t('Состав последнего матча','Last match lineup'));
 function paint(){
  box.replaceChildren();
  if(!s.roster){
   const note=el('small','',s.rosterError?t('Состав матча пока недоступен.','Lineup unavailable.'):t('Загружаем состав матча…','Loading lineup…'));
   box.append(note);
   if(s.rosterError)box.append(button(t('Повторить','Retry'),()=>{s.rosterError=false;paint();load()},'pf-btn'));
   return;
  }
  const strip=el('div','pf-strip');
  const tally=el('div','pf-tally');
  const [ours,theirs]=s.totals;
  tally.append(el('strong','',ours),el('span','',':'),el('strong','',theirs));
  tally.setAttribute('aria-label',t('Ваша команда','Your team')+' '+ours+', '+t('Соперники','Opponents')+' '+theirs);
  const preview=el('aside','pf-preview');
  preview.id='pf-preview';
  preview.setAttribute('popover','auto');
  preview.setAttribute('aria-live','polite');
  let active,closeTimer,events;
  function dismiss(){
   clearTimeout(closeTimer);
   events?.abort();
   active?.removeAttribute('aria-describedby');
   active=null;
   if(preview.matches(':popover-open'))preview.hidePopover();
  }
  function delay(){clearTimeout(closeTimer);closeTimer=setTimeout(dismiss,180)}
  preview.addEventListener('beforetoggle',e=>{if(e.newState==='closed'){
    events?.abort();active?.removeAttribute('aria-describedby');active=null;clearTimeout(closeTimer);
  }});
  preview.onpointerenter=()=>clearTimeout(closeTimer);
  preview.onpointerleave=e=>{if(e.pointerType==='mouse')delay()};
  preview.onfocusout=delay;
  function bind(a,p,name,ally){
   if(!preview.showPopover){a.title=a.getAttribute('aria-label');return}
   function open(){
    clearTimeout(closeTimer);
    if(active===a)return;
    dismiss();
    active=a;
    const head=el('div','pf-summary'),title=el('div');
    title.append(el('strong','',hero(p)),el('span','',name));
    head.append(a.querySelector('img').cloneNode(),title);
    const stats=el('dl','pf-stats');
    const number=n=>Number.isFinite(n)?n.toLocaleString(t('ru-RU','en-US')):'—';
    for(const [label,value] of [
     [t('У / С / П','K / D / A'),score(p)],
     [t('Золото/мин','Gold/min'),number(p.gold_per_min)],
     [t('Добивания','Last hits'),number(p.last_hits)],
     [t('Урон героям','Hero damage'),number(p.hero_damage)]
    ])stats.append(el('dt','',label),el('dd','',value));
    preview.replaceChildren(head,stats,link(t('Разбор игрока →','Player review →'),a.href));
    preview.classList.toggle('pf-enemy',!ally);
    preview.showPopover();
    a.setAttribute('aria-describedby',preview.id);
    const r=a.getBoundingClientRect(),w=preview.offsetWidth,h=preview.offsetHeight;
    const y=r.top>=h+16?r.top-h-8:r.bottom+8;
    preview.style.left=Math.max(8,Math.min(innerWidth-w-12,r.left+(r.width-w)/2))+'px';
    preview.style.top=Math.max(8,Math.min(innerHeight-h-8,y))+'px';
    events=new AbortController();
    const opts={signal:events.signal};
    for(const target of [window,strip])target.addEventListener('scroll',dismiss,opts);
    window.addEventListener('resize',dismiss,opts);
   }
   a.onpointerenter=e=>{if(e.pointerType==='mouse')open()};
   a.onpointerleave=e=>{if(e.pointerType==='mouse')delay()};
   a.onfocus=()=>{if(a.matches(':focus-visible'))open()};
   a.onblur=e=>{if(!preview.contains(e.relatedTarget))delay()};
   a.onclick=e=>{
    if(e.pointerType==='touch'||e.pointerType==='pen'||e.sourceCapabilities?.firesTouchEvents){
     e.preventDefault();open();
    }
   };
  }

  for(const ally of [true,false]){
   const team=el('div',ally?'pf-side pf-allies':'pf-side pf-foes');
   const heading=ally?t('Ваша команда','Your team'):t('Соперники','Opponents');
   team.append(el('b','',heading));
   for(const p of s.roster.filter(p=>((p.player_slot<128)===(g.player_slot<128))===ally)){
    const self=p.player_slot===g.player_slot;
    const name=self?t('Вы','You'):p.personaname||p.name||hero(p);
    const a=link('','app/?match='+g.match_id+'&slot='+p.player_slot+'&lang='+(english()?'en':'ru'),'pf-pick'+(self?' pf-self':''));
    a.setAttribute('aria-label',heading+' · '+name+' · '+hero(p)+' · '+score(p));
    bind(a,p,name,ally);
    const img=new Image();img.alt='';img.src=portrait(p);
    img.onerror=()=>{img.onerror=null;img.src='site/logo-orange.png'};
    a.append(img,el('span','',name));team.append(a);
   }
   if(!ally)strip.append(tally);
   strip.append(team);
  }
  box.append(strip,preview);
  const draftLink=rosterDraft(s.roster,g.player_slot,t('ru','en'));
  if(draftLink)box.append(link(t('Открыть драфт матча →','Open match draft →'),draftLink,'pf-draftLink'));
 }
 async function load(){
  if(!s.pendingRoster)s.pendingRoster=api('https://api.opendota.com/api/matches/'+g.match_id).then(m=>{
   if(m?.match_id!==g.match_id||!Array.isArray(m.players))throw Error();
   const players=m.players.filter(p=>Number.isInteger(p.player_slot)&&p.player_slot>=0&&p.player_slot<256&&p.hero_id>0).sort((a,b)=>a.player_slot-b.player_slot);
   if(!players.some(p=>p.player_slot===g.player_slot&&p.hero_id===g.hero_id)||!players.some(p=>(p.player_slot<128)!==(g.player_slot<128)))throw Error();
   const goals=[m.radiant_score,m.dire_score].map(v=>Number.isInteger(v)&&v>=0?v:'—');
   s.totals=g.player_slot<128?goals:goals.reverse();
   s.match=m;return players;
  });
  try{s.roster=await s.pendingRoster}catch{s.pendingRoster=null;s.rosterError=true}
  if(state===s&&box.isConnected){
   paint();const tipNode=home.querySelector('.pf-tip .nextAction');
   if(tipNode)tipNode.textContent=tip(g,s.games)
  }
 }
 paint();if(!s.roster&&!s.rosterError)load();
 return box;
}

let patchFeed;
async function favoritePatch(box,list){
 try{
  if(!patchFeed)patchFeed=(async()=>{
   const [[v]]=await api('/site/patches/index.json');
   if(!/^\d+\.\d+[a-z]?$/.test(v))throw Error();
   return {v,rows:await api('/site/patches/'+v+'.json')}
  })();
  const {v,rows}=await patchFeed;
  if(!box.isConnected)return;
  const changes=list.map(group=>rows.find(x=>x.kind==='heroes'&&x.icon==='/site/portraits/'+group[0].hero_id+'.png')).filter(Boolean);
  const url='/patches/?patch='+encodeURIComponent(v)+'&lang='+t('ru','en');
  box.replaceChildren(link(t('Частые герои · патч ','Most played · patch ')+v+' ↗',url));
  if(!changes.length)box.append(el('span','',t('Для твоих частых героев изменений нет','No changes for your most played heroes')));
  for(const h of changes){
   const a=link(h.name+' · '+h.notes.length+' ↗',url+'&q='+encodeURIComponent(h.name),'pf-heroLink');
   a.title=h.notes.map(n=>n[english()?3:2]).join('\n');
   box.append(a)
  }
 }catch{patchFeed=null;box.replaceChildren(link(t('Открыть центр обновлений ↗','Open patch hub ↗'),'/patches/'))}
}
function byHero(games){
 const map=new Map();
 for(const g of games)if(names[g.hero_id]){
  if(!map.has(g.hero_id))map.set(g.hero_id,[]);
  map.get(g.hero_id).push(g)
 }
 return [...map.values()].sort((a,b)=>b.length-a.length);
}
function personal(s){
 const recent=s.games.slice(0,20),wins=recent.filter(won).length,winning=won(recent[0]);
 const stop=recent.findIndex(m=>won(m)!==winning),run=stop<0?recent.length:stop;
 const wrap=el('div','pf-personal'),form=el('div','pf-form');
 form.append(el('b','',t('Матчей · ','Matches · ')+recent.length),el('span','',wins+t(' В / ',' W / ')+(recent.length-wins)+t(' П',' L')),el('b','',rate(recent)));
 const strip=el('div','pf-formBar');
 for(const m of [...recent].reverse()){
  const a=link('','/app/?match='+m.match_id+'&slot='+m.player_slot+'&lang='+t('ru','en'),won(m)?'pf-victory':'pf-defeat');
  a.title=[pretty(m),hero(m),result(m),score(m)].join(' · ');a.setAttribute('aria-label',a.title);strip.append(a)
 }
 form.append(strip,el('b',winning?'pf-win':'pf-loss',t('Серия · ','Streak · ')+run+(stop<0&&run===20?'+':'')+t(winning?' В':' П',winning?' W':' L')));
 wrap.append(form);
 const top=byHero(s.w?.rows||[]).filter(a=>a.length>=2).sort((a,b)=>b.filter(won).length/b.length-a.filter(won).length/a.length||b.length-a.length).slice(0,3);
 if(top.length){
  const row=el('div','pf-favorites');
  row.append(el('span','',t('Лучшие за 7 дней','7-day leaders')+(s.w.partial?t(' · последние 20',' · last 20'):'')));
  for(const group of top){
   const g=group[0],slug=hero(g).toLowerCase().replaceAll("'","").replace(/[^a-z0-9]+/g,'-').replace(/^-|-$/g,'');
   const a=link('','/heroes/'+slug+'/','pf-heroLink'),img=new Image();img.alt='';img.src=portrait(g);
   a.append(img,el('b','',hero(g)),el('span','',group.filter(won).length+'/'+group.length+' · '+rate(group)));
   a.title=t('Победы / игры · винрейт. Минимум две игры.','Wins / games · win rate. At least two games.');row.append(a)
  }
  wrap.append(row);
 }else if(s.w?.rows.length)wrap.append(el('small','',t('Для топа недели нужно хотя бы две игры на одном герое.','Weekly leaders require two games on the same hero.')));
 const favorites=byHero(recent).slice(0,3);
 if(favorites.length){
  const row=el('div','pf-favorites');row.title=t('Три самых частых героя в последних матчах · число изменений','Three most played recent heroes · change count');
  wrap.append(row);favoritePatch(row,favorites)
 }
 return wrap;
}

function render(){
 if(!home||!state)return;
 const {g,games,p,nick,contest:c,w,loading,error}=state;
 const lang=english()?'en':'ru';
 const face=el('span','pf-face',Array.from(nick||'R')[0]),src=p?.profile?.avatarfull||p?.profile?.avatarmedium||p?.profile?.avatar;
 if(/^https:\/\/avatars(?:\.(?:akamai|fastly))?\.steamstatic\.com\//i.test(src)){let img=new Image();img.alt='';img.referrerPolicy='no-referrer';img.onerror=()=>img.remove();img.src=src;face.append(img)}
 const head=link('','account.html?lang='+lang,'pf-head'),who=el('div');who.append(el('strong','',nick||t('Мой кабинет','My account')),el('small','',loading?t('Загружаем профиль…','Loading profile…'):rank(p)));head.append(face,who,el('span','pf-next','↗'));
 home.replaceChildren(head);
 if(loading){let sk=el('div','pf-loading');sk.setAttribute('aria-busy','true');home.append(sk);return}
 if(g){
 let row=link('','app/?match='+g.match_id+'&slot='+g.player_slot+'&lang='+lang,'pf-match');
 let pic=new Image();pic.src=portrait(g);pic.alt='';let title=el('div');title.append(el('small','',t('Последний матч','Last match')+' · '+pretty(g)),el('strong','',hero(g)),el('span',won(g)?'pf-win':'pf-loss',result(g)+'  ·  '+score(g)));row.append(pic,title,el('b','pf-next','→'));home.append(row,lineup(state));
 }else{
 home.append(el('p','pf-tip',error?t('OpenDota не отвечает. Попробуйте обновить данные.','OpenDota is unavailable. Try refreshing.'):t('Матчей пока нет. Включите «Общедоступную историю матчей» в Dota 2.','No matches yet. Enable Expose Public Match Data in Dota 2.')),button(t('Обновить','Retry'),sync,'pf-btn'))
 }
 const metrics=el('div','pf-metrics');
 if(g){let item=el('div');item.append(el('small','',w?.partial?t('За 7 дней · из последних 20','7 days · last 20 only'):t('Винрейт за 7 дней','7-day win rate')),el('strong','',w?rate(w.rows):'…'),el('span','',w?' · '+t('игр ','games ')+w.rows.length:''));metrics.append(item)}
 if(c&&Date.now()<Date.parse('2027-01-16T00:00:00+03:00')){let item=link('','contest.html?lang='+lang);item.append(el('small','',t('Конкурс ачивок ↗','Contest ↗')),el('strong','',c.registered?(c.done?.length||0)+' / 10':t('Участвовать','Enter')));metrics.append(item)}
 if(metrics.childElementCount)home.append(metrics);
 if(g){let advice=el('p','pf-tip','');advice.append(el('span','nextAction',tip(g,games)));advice.prepend(el('b','',t('Цель на игру · ','Next goal · ')));home.append(personal(state),advice)}
 const actions=el('div','pf-actions');actions.append(link(t('Мой кабинет','My account'),'account.html?lang='+lang,'pf-btn pf-main'));
 if(g||c?.registered)actions.append(button(t('Поделиться','Share'),()=>openCards(state),'pf-btn'));
 home.append(actions)
}
async function sync(){
 const n=++seq;clearTimeout(expiry);
 let user;
 try{user=await api('/event-api/account',6000)}catch{}
 if(n!==seq)return;
 if(!Number.isFinite(user?.until)||!/^[1-9]\d{0,9}$/.test(user?.id)||user.until<=Date.now()){reset();return}
 expiry=setTimeout(reset,Math.min(2147483647,Math.max(0,user.until-Date.now())));
 if(state?.id===user.id&&state.g&&Date.now()-state.time<90000){state.contest=user.contest;render();return}
 clear();show(true);state={id:user.id,contest:user.contest,loading:true};render();
 const base=endpoint(user.id);
 const [p,rows]=await Promise.all([api(base).catch(()=>null),api(base+'/recentMatches').then(r=>Array.isArray(r)?r.filter(g=>g.game_mode!==19&&g.lobby_type!==12):r).then(matches).catch(()=>null)]);
 if(n!==seq)return;
 state={...state,p,nick:p?.profile?.personaname,games:rows?.slice(0,20)||[],g:rows?.[0],loading:false,error:!rows,time:Date.now()};render();
 if(rows?.length){state.pending=week(user.id,rows);const w=await state.pending;if(n!==seq)return;state.w=w;render()}
}
function reset(){seq++;clearTimeout(expiry);clear();state=null;if(home){show(false);home.replaceChildren()}}
const dialog=el('dialog','pf-dialog');document.body.append(dialog);let generation=0;
function clear(){generation++;dialog.close();dialog.replaceChildren()}
dialog.onclose=()=>{if(!dialog.open){generation++;dialog.replaceChildren()}};
dialog.onclick=e=>{if(e.target===dialog)clear()};
const image=async src=>{const im=new Image();im.src=src;try{await im.decode();return im}catch{return null}};
function best(list){
 const groups=new Map();
 for(let m of list){if(!groups.has(m.hero_id))groups.set(m.hero_id,[]);groups.get(m.hero_id).push(m)}
 return [...groups.values()].filter(a=>a.length>=2).sort((a,b)=>b.filter(won).length/b.length-a.filter(won).length/a.length||b.length-a.length)[0]
}
async function openCards(s){
 if(!s)return;
 const {g,games,nick,contest}=s,top=best(games||[]);
 const panel=el('div','pf-panel'),bar=el('div','pf-actions'),tabs=el('div','pf-tabs'),canvas=el('canvas'),actions=el('div','pf-actions'),label=el('label'),check=el('input'),note=el('small');
 check.type='checkbox';check.checked=false;label.append(check,' '+t('Добавить ник','Include nickname'));label.hidden=!nick;
 canvas.width=1200;canvas.height=900;
 let current,blob;
 const save=button(t('Скачать PNG','Download PNG'),()=>{if(!blob)return;const url=URL.createObjectURL(blob);linkFile(url);setTimeout(()=>URL.revokeObjectURL(url),30000)},'pf-btn pf-main');
 function linkFile(url){const a=link('',url);a.download='ROSHIQ-'+current+'.png';document.body.append(a);a.click();a.remove()}
 const send=button(t('Отправить','Share'),async()=>{try{await navigator.share({files:[new File([blob],'ROSHIQ.png',{type:'image/png'})]})}catch(e){if(e.name!=='AbortError')note.textContent=t('Скачайте PNG и отправьте вручную.','Download and send the PNG.')}},'pf-btn');
 actions.append(save,send);bar.append(el('strong','',t('Поделиться статистикой','Share stats')),button('×',clear,'pf-close'));
 bar.lastChild.setAttribute('aria-label',t('Закрыть','Close'));dialog.setAttribute('aria-label',bar.firstChild.textContent);
 panel.append(bar,tabs,canvas,note,label,actions);dialog.replaceChildren(panel);dialog.showModal();
 const modes=[['match',t('Матч','Match'),g],['week',t('Неделя','Week'),g],['best',t('Лучший герой','Top hero'),top],['contest',t('Конкурс','Contest'),contest?.registered]];
 for(const [key,text,ok] of modes)if(ok){const btn=button(text,()=>draw(key));btn.dataset.mode=key;tabs.append(btn)}
 check.onchange=()=>draw(current);
 let weekly=s.w;
 async function draw(mode){
 current=mode;const gen=++generation;
 save.disabled=true;send.hidden=true;note.textContent=t('Готовим карточку…','Creating card…');
 for(let b of tabs.children)b.setAttribute('aria-pressed',String(b.dataset.mode===mode));
 const ctx=canvas.getContext('2d');ctx.fillStyle='#141419';ctx.fillRect(0,0,1200,900);
 if(mode==='week'&&!weekly)weekly=await (s.pending||week(s.id,games));
 if(gen!==generation)return;
 let m=g,title,headline,sub,stats;
 const range=t('Выборка матчей — ','Matches sampled — ')+games.length;
 if(mode==='match'){title=t('Результат матча','Match result')+'  /  '+pretty(g);headline=hero(g);sub=result(g);stats=[[t('Убийства','Kills'),g.kills],[t('Смерти','Deaths'),g.deaths],[t('Помощь','Assists'),g.assists]]}
 if(mode==='best'){m=top[0];title=t('Лучший винрейт','Best win rate');headline=hero(m);sub=range+t(' · от двух игр на герое',' · 2+ games per hero');stats=[[t('Винрейт','Win rate'),rate(top)],[t('Игр','Games'),top.length],[t('Побед','Wins'),top.filter(won).length]]}
 if(mode==='week'){const a=weekly.rows;m=best(a)?.[0]||a[0];title=t('За последние 7 дней','Last 7 days');headline=rate(a);sub=weekly.partial?t('Винрейт · по последним 20 матчам','Win rate · last 20 matches'):a.length?t('Винрейт за неделю','Weekly win rate'):t('Пока нет игр за неделю','No games this week');stats=[[t('Матчей','Matches'),a.length],[t('Побед','Wins'),a.filter(won).length],[t('Поражений','Losses'),a.length-a.filter(won).length]]}
 if(mode==='contest'){m=null;title=t('Конкурс ачивок','Achievement contest');headline=(contest.done?.length||0)+' / 10';sub=contest.qualified?t('Все ачивки собраны!','All achievements unlocked!'):t('Мой прогресс','My progress');stats=[[t('Приз','Prize'),'4 000 ₽'],[t('Участие по','Deadline'),t('15 янв','15 Jan')],[t('Розыгрыш','Draw'),t('16 янв','16 Jan')]]}
 const [art,logo]=await Promise.all([image(m?portrait(m):'site/dota-heroes.jpg'),image('site/logo-orange.png')]);if(gen!==generation)return;
 const ink='#ff944d',white='#fffaf6';
 if(art){const h=900,w=h*art.width/art.height;ctx.drawImage(art,1200-w,0,w,h)}
 function shade(x,y,stops){const grad=ctx.createLinearGradient(0,0,x,y);for(const [k,v] of stops)grad.addColorStop(k,v);ctx.fillStyle=grad;ctx.fillRect(0,0,1200,900)}
 shade(1200,0,[[0,'#09090b'],[.51,'#0c0c10cf'],[1,'#08080a32']]);shade(0,900,[[0,'#0c0c1066'],[.45,'#10101415'],[.8,'#0b0b0efa'],[1,'#0b0b0e']]);
 function text(str,x,y,size,color=white,width=1020,weight=800){ctx.fillStyle=color;do{ctx.font=weight+' '+size--+'px Inter, Arial, sans-serif'}while(ctx.measureText(str).width>width&&size>22);ctx.fillText(str,x,y,width)}
 if(logo)ctx.drawImage(logo,68,56,68,68);text('ROSHIQ',155,107,48);text('DOTA 2',975,105,34,white,170);
 text(title,72,243,38,ink);text(headline,65,389,127);text(sub,72,467,47,mode==='match'?(won(g)?'#69efab':'#ff907a'):white);
 stats.forEach(([key,value],i)=>{const x=72+365*i;ctx.fillStyle='#ffffff22';ctx.fillRect(x,575,320,3);text(key,x,642,34,'#cccbd2',318,600);text(String(value??'—'),x,726,62,white,318)});
 text(check.checked&&nick?nick:t('Статистика Dota 2','Dota 2 stats'),72,840,34,'#dddde2',760);text('roshiq.ru',913,840,43,ink,230);
 canvas.setAttribute('aria-label',[title,headline,sub,...stats.flat()].join(' '));
 canvas.toBlob(file=>{if(gen!==generation)return;blob=file;save.disabled=!file;send.hidden=!file||!navigator.canShare?.({files:[new File([file],'ROSHIQ.png',{type:'image/png'})]});note.textContent=file?'':t('Не удалось создать файл','Could not create file')},'image/png')
 }
 draw(tabs.firstChild.dataset.mode)
}
window.playerCards={open:openCards,clear};
document.addEventListener('langchange',()=>{clear();render()});
if(home){
 window.addEventListener('pageshow',sync);window.addEventListener('pagehide',reset);
 document.addEventListener('visibilitychange',()=>{if(!document.hidden)sync()})
}
})();
