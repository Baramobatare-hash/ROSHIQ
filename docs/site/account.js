const heroes={"1": "Anti-Mage", "2": "Axe", "3": "Bane", "4": "Bloodseeker", "5": "Crystal Maiden", "6": "Drow Ranger", "7": "Earthshaker", "8": "Juggernaut", "9": "Mirana", "10": "Morphling", "11": "Shadow Fiend", "12": "Phantom Lancer", "13": "Puck", "14": "Pudge", "15": "Razor", "16": "Sand King", "17": "Storm Spirit", "18": "Sven", "19": "Tiny", "20": "Vengeful Spirit", "21": "Windranger", "22": "Zeus", "23": "Kunkka", "25": "Lina", "26": "Lion", "27": "Shadow Shaman", "28": "Slardar", "29": "Tidehunter", "30": "Witch Doctor", "31": "Lich", "32": "Riki", "33": "Enigma", "34": "Tinker", "35": "Sniper", "36": "Necrophos", "37": "Warlock", "38": "Beastmaster", "39": "Queen of Pain", "40": "Venomancer", "41": "Faceless Void", "42": "Wraith King", "43": "Death Prophet", "44": "Phantom Assassin", "45": "Pugna", "46": "Templar Assassin", "47": "Viper", "48": "Luna", "49": "Dragon Knight", "50": "Dazzle", "51": "Clockwerk", "52": "Leshrac", "53": "Nature's Prophet", "54": "Lifestealer", "55": "Dark Seer", "56": "Clinkz", "57": "Omniknight", "58": "Enchantress", "59": "Huskar", "60": "Night Stalker", "61": "Broodmother", "62": "Bounty Hunter", "63": "Weaver", "64": "Jakiro", "65": "Batrider", "66": "Chen", "67": "Spectre", "68": "Ancient Apparition", "69": "Doom", "70": "Ursa", "71": "Spirit Breaker", "72": "Gyrocopter", "73": "Alchemist", "74": "Invoker", "75": "Silencer", "76": "Outworld Destroyer", "77": "Lycan", "78": "Brewmaster", "79": "Shadow Demon", "80": "Lone Druid", "81": "Chaos Knight", "82": "Meepo", "83": "Treant Protector", "84": "Ogre Magi", "85": "Undying", "86": "Rubick", "87": "Disruptor", "88": "Nyx Assassin", "89": "Naga Siren", "90": "Keeper of the Light", "91": "Io", "92": "Visage", "93": "Slark", "94": "Medusa", "95": "Troll Warlord", "96": "Centaur Warrunner", "97": "Magnus", "98": "Timbersaw", "99": "Bristleback", "100": "Tusk", "101": "Skywrath Mage", "102": "Abaddon", "103": "Elder Titan", "104": "Legion Commander", "105": "Techies", "106": "Ember Spirit", "107": "Earth Spirit", "108": "Underlord", "109": "Terrorblade", "110": "Phoenix", "111": "Oracle", "112": "Winter Wyvern", "113": "Arc Warden", "114": "Monkey King", "119": "Dark Willow", "120": "Pangolier", "121": "Grimstroke", "123": "Hoodwink", "126": "Void Spirit", "128": "Snapfire", "129": "Mars", "131": "Ringmaster", "135": "Dawnbreaker", "136": "Marci", "137": "Primal Beast", "138": "Muerta", "145": "Kez", "150": "Bex & Bogg", "155": "Largo"};
(()=>{
function steamError(tr){
 const reason=new URLSearchParams(location.search).get('reason');
 if(reason==='provider')return tr('Steam отклонил запрос на вход. Попробуйте войти заново с сайта ROSHIQ.','Steam rejected the sign-in request. Start again from ROSHIQ.');
 if(reason==='cancel')return tr('Вы отменили вход в Steam.','You cancelled Steam sign-in.');
 if(reason==='session'||reason==='state')return tr('Ссылка для входа устарела. Начните вход заново в этом браузере.','This sign-in link has expired. Start again in this browser.');
 if(reason==='network'||reason?.startsWith('upstream_'))return tr('Steam не отвечает. Повторите вход чуть позже.','Steam is unavailable. Please try again later.');
 return tr('Не удалось подтвердить ответ Steam. Начните вход заново.','Could not verify the Steam response. Please sign in again.');
}

const $=id=>document.getElementById(id),lang=()=>document.documentElement.lang,t=(ru,en)=>lang()==='en'?en:ru;
let session,profile,games=[],current,expired,request=0,ai=0,loading=false,warning='',timer;
const replies=new Map(),hero=g=>heroes[g.hero_id]||'#'+g.hero_id;
const win=g=>(g.player_slot<128)===g.radiant_win;
const avg=(rows,fn)=>{const v=rows.map(fn).filter(Number.isFinite);return v.length?+(v.reduce((a,b)=>a+b,0)/v.length).toFixed(2):null};
const ratio=g=>[g.kills,g.assists,g.deaths].every(Number.isFinite)?(g.kills+g.assists)/Math.max(1,g.deaths):NaN;
const pct=rows=>Math.round(100*rows.filter(win).length/rows.length)+'%';
const dur=g=>Math.floor(g.duration/60)+':'+String(g.duration%60).padStart(2,'0');
const result=g=>win(g)?t('Победа','Win'):t('Поражение','Loss');
function el(tag,txt,cls){const n=document.createElement(tag);if(cls)n.className=cls;n.textContent=txt;return n}
function portrait(g){const img=new Image();img.alt='';img.src=heroes[g.hero_id]&&g.hero_id!==150?'site/portraits/'+g.hero_id+'.png':'site/logo-orange.png';return img}
function reset(){
 seriesRun++;rankTier=leaderRank=null;metric=0;focusIndex=-1;$('overview').hidden=true;
 for(const id of ['avatar','rank','report','plot','pointText','scope','compare','formStrip'])$(id).replaceChildren();
 clearTimeout(timer);ai++;request++;session=profile=current=null;games=[];replies.clear();loading=false;
 for(const id of ['rows','nickname','tag','metrics','selected','description','answer','top','filter','challenge'])$(id).replaceChildren();
 $('detail').removeAttribute('href');$('intro').hidden=$('guest').hidden=false;$('member').hidden=$('dashboard').hidden=true
}
function message(){
 $('message').textContent=loading?t('Загружаем данные…','Loading…'):({
  failed:steamError(t),
  expired:t('Сессия завершена. Войдите снова.','Session ended. Sign in again.'),
  empty:t('Матчей пока нет. Включите «Общедоступную историю матчей» в Dota 2 и обновите страницу после игры.','No matches yet. Enable Expose Public Match Data in Dota 2 and refresh after playing.'),
  limit:t('OpenDota просит подождать минуту. Затем нажмите «Обновить».','OpenDota is rate limiting requests. Refresh in a minute.'),
  offline:t('Не удалось получить матчи OpenDota. Нажмите «Обновить», чтобы повторить.','Could not load OpenDota matches. Press Refresh to retry.'),
  auth:t('Сервис входа недоступен. Обновите страницу.','Sign-in is unavailable. Reload the page.'),
  logout:t('Не удалось выйти. Повторите попытку.','Sign-out failed. Please try again.')
 })[warning]||'';
}
function render(){
 message();if(!session)return;
 $('member').hidden=false;$('guest').hidden=$('intro').hidden=true;
 $('nickname').textContent=profile?.personaname||t('Игрок Dota 2','Dota 2 player');
 $('tag').textContent='Dota ID · '+session.id;
 identity();$('reload').disabled=loading;
 $('dashboard').hidden=!games.length;
 if(!games.length)return;
 overview();
 const count=games.filter(win).length;
 $('metrics').replaceChildren();
 for(const [name,value] of [[t('Матчей','Matches'),games.length],[t('Победы / поражения','Wins / losses'),count+' / '+(games.length-count)],[t('Винрейт','Win rate'),pct(games)],[t('Средний KDA','Average KDA'),avg(games,ratio)??'—']]){
 const d=el('div','');d.append(el('small',name),el('strong',value));$('metrics').append(d)}
 const groups=[...new Set(games.map(g=>g.hero_id))].map(id=>games.filter(g=>g.hero_id===id)).sort((a,b)=>b.length-a.length);
 const val=$('filter').value;
 $('filter').replaceChildren(new Option(t('Все герои','All heroes'),''));$('filter').setAttribute('aria-label',t('Герой','Hero'));
 for(const group of groups)$('filter').add(new Option(hero(group[0]),group[0].hero_id));
 heroList(groups);
 $('filter').value=val;
 $('challenge').textContent=t('Ачивки конкурса','Contest achievements')+' · '+(session.contest?.qualified?10:session.contest?.done?.length||0)+' / 10 ↗';
 draw();
}
function visible(){return games.filter(g=>!$('filter').value||g.hero_id===+$('filter').value)}
function filter(){current=visible()[0];draw()}
function draw(){
 $('rows').replaceChildren();
 for(const g of visible()){
 const row=el('button','','game');row.setAttribute('aria-pressed',String(current===g));
 const d=el('span','');d.append(el('b',hero(g)),el('small',new Date(g.start_time*1000).toLocaleString(lang()==='ru'?'ru-RU':'en-GB',{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'})));
 const score=el('span','');score.append(el('b',result(g),win(g)?'won':'lost'),el('small',dur(g)));
 row.append(portrait(g),d,score,el('span',[g.kills,g.deaths,g.assists].join(' / '),'lineScore'));
 row.onclick=()=>{current=g;for(const n of $('rows').children)n.setAttribute('aria-pressed',String(n===row));select();if(matchMedia('(max-width: 900px)').matches)$('advice').scrollIntoView()};
 $('rows').append(row);
 }
 select();
}
function select(){
 ai++;const g=current;if(!g)return;
 $('selected').textContent=hero(g)+' · '+result(g);
 const similar=games.filter(r=>r.start_time<g.start_time&&r.hero_id===g.hero_id);
 $('description').textContent='#'+g.match_id+' · '+dur(g)+' · '+[g.kills,g.deaths,g.assists].join('/')+'\n'+(similar.length?t('Предыдущих игр на этом герое для сравнения: ','Previous games on this hero: ')+similar.length:t('В этой выборке нет более ранних игр на этом герое.','No earlier games on this hero in this sample.'));
 $('detail').href='app/?match='+g.match_id+'&slot='+g.player_slot+'&lang='+lang();
 $('answer').textContent=replies.get(g.match_id+lang())||'';$('ask').disabled=false;$('ask').hidden=!!$('answer').textContent;
}
function odSlice(m, me) {
  const head = a => Array.isArray(a) ? a.slice(0, 11) : undefined;
  const players = m.players.map(p => {
    const s = {
      player_slot: p.player_slot, hero_id: p.hero_id, net_worth: p.net_worth, last_hits: p.last_hits, kills: p.kills, deaths: p.deaths, assists: p.assists,
      lane: p.lane, lane_role: p.lane_role, is_roaming: p.is_roaming,
      lh_t: head(p.lh_t), dn_t: head(p.dn_t), networth_t: head(p.networth_t), gold_t: head(p.gold_t),
      item_0: p.item_0, item_1: p.item_1, item_2: p.item_2, item_3: p.item_3, item_4: p.item_4, item_5: p.item_5,
      kills_log: (p.kills_log || []).filter(k => k.time <= 600).map(k => ({ time: k.time, key: k.key })),
    };
    if (p === me) Object.assign(s, {
      rank_tier: p.rank_tier, life_state: p.life_state, teamfight_participation: p.teamfight_participation,
      buyback_log: (p.buyback_log || []).map(b => ({ time: b.time })), damage_taken: p.damage_taken, killed_by: p.killed_by,
      purchase_log: (p.purchase_log || []).filter(b => b.time > 0).map(b => ({ time: b.time, key: b.key })),
      obs_placed: p.obs_placed, sen_placed: p.sen_placed, camps_stacked: p.camps_stacked, stuns: p.stuns, tower_damage: p.tower_damage,
    });
    return s;
  });
  return { duration: m.duration, avg_rank_tier: m.avg_rank_tier, radiant_win: m.radiant_win, players };
}
async function ask(){
 const n=++ai,g=current,key=g.match_id+lang(),prev=games.filter(r=>r.start_time<g.start_time),same=prev.filter(r=>r.hero_id===g.hero_id);
 const coach={matches_considered:prev.length};
 if(same.length)coach.hero_baseline={matches:same.length,avg_kda:avg(same,ratio),current_kda:avg([g],ratio),avg_gpm:avg(same,r=>r.gold_per_min),current_gpm:g.gold_per_min,avg_xpm:avg(same,r=>r.xp_per_min),current_xpm:g.xp_per_min};
 if(prev.length>=10)coach.trend={last_5_winrate:pct(prev.slice(0,5)),previous_5_winrate:pct(prev.slice(5,10))};
 const facts={hero:hero(g),result:result(g),duration:dur(g),kda:[g.kills,g.deaths,g.assists].join('/'),gpm:g.gold_per_min,xpm:g.xp_per_min,last_hits:g.last_hits};
 $('ask').disabled=true;$('answer').textContent=t('Тренер разбирает матч…','Reviewing your game…');
 try{
 let od;
 try{
 const details=await fetch('https://api.opendota.com/api/matches/'+g.match_id,{signal:AbortSignal.timeout(8500)});
 if(details.ok){
 const m=await details.json(),me=m.players?.find(p=>p.player_slot===g.player_slot&&p.hero_id===g.hero_id);
 if(me&&m.match_id===g.match_id){
 const slice=odSlice(m,me);if(JSON.stringify(slice).length<55000)od=slice;
 facts.denies=me.denies;facts.lane_role=me.lane_role;facts.tower_damage=me.tower_damage;
 }
 }
 }catch{}
 if(n!==ai)return;
 const r=await fetch('https://roshiq-ai.baramobatare.workers.dev/explain',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({match:g.match_id,slot:g.player_slot,lang:lang(),facts,od,coach:prev.length?coach:undefined}),signal:AbortSignal.timeout(50000)});
 const a=await r.json();if(n!==ai)return;if(!r.ok||!a.text)throw Error();
 const reply=(a.match_facts===false?t('Доступна только краткая статистика матча.','Only summary data was available.')+'\n\n':'')+a.text;
 replies.set(key,reply);$('answer').textContent=reply;$('ask').hidden=true
 }catch{if(n===ai)$('answer').textContent=t('Не удалось получить совет. Повторите попытку или откройте полный разбор.','Advice unavailable. Retry or open the full review.')}
 finally{if(n===ai)$('ask').disabled=false}
}
async function load(){
 reset();const n=request;loading=true;warning='';$('steam').hidden=true;message();
 try{
 const res=await fetch('/event-api/account',{cache:'no-store',signal:AbortSignal.timeout(10000)});
 if(n!==request)return;
 if(res.status===401){warning=expired?'expired':location.search.includes('login=failed')?'failed':'';return}
 if(!res.ok)throw Error();
 const user=await res.json();if(n!==request)return;
 if(!/^[1-9]\d{0,9}$/.test(user.id))throw Error();session=user;
 timer=setTimeout(()=>{expired=true;reset();warning='expired';$('steam').hidden=false;message()},Math.min(2147483647,Math.max(0,user.until-(Date.parse(res.headers.get("date"))||Date.now()))));
 render();
 const url='https://api.opendota.com/api/players/'+user.id;
 const get=async path=>{const r=await fetch(url+path,{cache:'no-store',signal:AbortSignal.timeout(12000)});if(!r.ok)throw Error(String(r.status));return r.json()};
 const [p,rows]=await Promise.all([get('').catch(()=>null),get('/recentMatches')]);
 if(n!==request)return;profile=p?.profile;rankTier=p?.rank_tier;leaderRank=p?.leaderboard_rank;
 if(!Array.isArray(rows))throw Error();
 games=rows.filter(g=>Number.isSafeInteger(g.match_id)&&Number.isInteger(g.player_slot)&&typeof g.radiant_win==='boolean'&&g.start_time&&g.duration).sort((a,b)=>b.start_time-a.start_time).slice(0,20);
 current=games[0];if(!current)warning='empty'
 }catch(e){if(n===request)warning=!session?'auth':e.message==='429'?'limit':'offline'}
 finally{if(n===request){loading=false;$('steam').hidden=!!session;render()}}
}
$('exit').onclick=async()=>{try{const r=await fetch('/event-api/logout',{method:'POST',headers:{'X-Event':'1'}});if(!r.ok&&r.status!==403)throw Error();location.replace('account.html?lang='+lang())}catch{warning='logout';message()}};
$('ask').onclick=ask;$('filter').onchange=filter;$('reload').onclick=load;
document.addEventListener('langchange',render);
document.addEventListener('visibilitychange',async()=>{
 if(document.hidden||!session)return;
 const old=session;
 try{const r=await fetch('/event-api/account',{cache:'no-store'});const user=r.ok?await r.json():null;
 if(old===session&&user?.id!==old.id)load()}catch{}
});
let rankTier,leaderRank,metric=0,focusIndex=-1,seriesRun=0,byWins=false;
function identity(){
 const face=$('avatar'),rank=$('rank');face.replaceChildren();rank.replaceChildren();
 const initials=()=>face.textContent=Array.from(profile?.personaname||'R')[0].toUpperCase();
 initials();
 const src=profile?.avatarfull||profile?.avatarmedium||profile?.avatar;
 if(/^https:\/\/(?:avatars(?:\.(?:akamai|fastly))?\.steamstatic\.com|avatars\.steamusercontent\.com|steamcdn-a\.akamaihd\.net|cdn\.cloudflare\.steamstatic\.com)\//i.test(src)){
 const img=new Image();img.alt='';img.referrerPolicy='no-referrer';img.onerror=()=>{if(face.contains(img))initials()};img.src=src;face.replaceChildren(img)}
 const tier=Math.floor(rankTier/10),stars=rankTier%10;
 if(!(tier>=1&&tier<=8)){rank.textContent=t('Ранг неизвестен','Rank unavailable');return}
 const title=t(['','Рекрут','Страж','Рыцарь','Герой','Легенда','Властелин','Божество','Титан'],['','Herald','Guardian','Crusader','Archon','Legend','Ancient','Divine','Immortal'])[tier];
 const medal=el('span','','medal');medal.style.color=['','#c9ab85','#9fd5ba','#b7e696','#56cedc','#78baff','#cd9cff','#ffdb76','#ff9750'][tier];
 medal.innerHTML='<svg width="28" height="30" viewBox="0 0 32 34" aria-hidden="true"><path fill="currentColor" opacity=".55" d="M1 7l10 4 5-9 5 9 10-4-5 16-10 9L6 23Z"/><path fill="#141417" stroke="currentColor" stroke-width="2" d="M16 5l10 11-10 12L6 16Z"/><path fill="currentColor" d="M16 10l4 6-4 7-4-7Z"/></svg>';
 rank.append(medal,el('span',title+(tier===8?(leaderRank?' #'+leaderRank:''):stars>=1&&stars<=5?' '+['','I','II','III','IV','V'][stars]:'')));
}
function heroList(groups){
 const top=$('top');
 function paintList(){
 top.replaceChildren();$('byCount').setAttribute('aria-pressed',String(!byWins));$('byWin').setAttribute('aria-pressed',String(byWins));
 const rate=a=>a.filter(win).length/a.length;
 const sorted=byWins?groups.filter(a=>a.length>=2).sort((a,b)=>rate(b)-rate(a)||b.length-a.length):groups;
 if(!sorted.length)top.append(el('small',t('Пока нет героев с двумя играми.','No heroes with two games yet.')));
 for(const group of sorted.slice(0,5)){
 const g=group[0],row=el('button','','fav');row.append(portrait(g),el('span',hero(g)+' × '+group.length),el('b',pct(group)));
 row.onclick=()=>{$('filter').value=g.hero_id;filter();$('games').scrollIntoView()};top.append(row)}
 }
 $('byCount').onclick=()=>{byWins=false;paintList()};$('byWin').onclick=()=>{byWins=true;paintList()};paintList();
}
function reviewGame(g){
 $('filter').value='';current=g;draw();$('advice').scrollIntoView({block:'start'});
}
function overview(){
 $('overview').hidden=false;
 const rows=games.slice().reverse();
 const choices=[t('Винрейт','Win rate'),'KDA','GPM','XPM'];
 $('switches').replaceChildren();
 choices.forEach((label,i)=>{const b=el('button',label);b.onclick=()=>{metric=i;plot()};$('switches').append(b)});
 if(focusIndex<0)focusIndex=rows.length-1;
 function plot(){
 [...$('switches').children].forEach((b,i)=>b.setAttribute('aria-pressed',String(i===metric)));
 const values=rows.map((g,i)=>[Math.round(100*rows.slice(Math.max(0,i-4),i+1).filter(win).length/Math.min(i+1,5)),ratio(g),g.gold_per_min,g.xp_per_min][metric]);
 const valid=values.filter(Number.isFinite),max=metric===0?100:Math.max(1,Math.ceil(Math.max(0,...valid)*1.08));
 const box=$('plot');box.replaceChildren();
 $('plotNote').textContent=[t('Винрейт за последние 5 игр в каждой точке, в начале — за доступные игры.','Win rate over up to five games ending at each point.'),t('Убийства и помощь, делённые на число смертей (минимум 1).','Kills plus assists divided by deaths (minimum 1).'),t('Золото в минуту за каждый матч.','Gold per minute in each match.'),t('Опыт в минуту за каждый матч.','Experience per minute in each match.')][metric];
 const show=v=>Number.isFinite(v)?Number(v.toFixed(2))+(metric===0?'%':''):t('Нет данных','No data');
 const px=i=>rows.length===1?50:2+96*i/(rows.length-1);
 const py=v=>94-v/max*88;
 const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');
 svg.setAttribute('viewBox','0 0 600 150');svg.setAttribute('preserveAspectRatio','none');svg.setAttribute('aria-hidden','true');
 const path=values.map((v,i)=>Number.isFinite(v)?(Number.isFinite(values[i-1])?'L':'M')+(px(i)*6)+' '+(py(v)*1.5):'').join(' ');
 svg.innerHTML='<defs><linearGradient id="shade" x2="0" y2="1"><stop stop-color="currentColor" stop-opacity=".3"/><stop offset="1" stop-color="currentColor" stop-opacity="0"/></linearGradient></defs>'+(valid.length===rows.length&&rows.length>1?'<path fill="url(#shade)" d="'+path+' L588 150 H12 Z"/>':'')+'<path d="'+path+'" fill="none" stroke="currentColor" stroke-width="2.5" vector-effect="non-scaling-stroke" stroke-linejoin="round"/>';
 box.append(svg);
 for(const v of [0,max/2,max]){const mark=el('span',show(v),'axis');mark.style.top=py(v)+'%';box.append(mark)}
 function focus(i){
 focusIndex=i;const g=rows[i];
 $('pointText').textContent=hero(g)+' · '+new Date(g.start_time*1000).toLocaleDateString(lang()==='ru'?'ru-RU':'en-GB',{day:'numeric',month:'short'})+' · '+choices[metric]+' '+show(values[i]);
 $('openPoint').onclick=()=>reviewGame(g);
 box.querySelectorAll('button').forEach((n,k)=>n.setAttribute('aria-pressed',String(i===k)));
 }
 rows.forEach((g,i)=>{
 const dot=el('button','','point');dot.setAttribute('aria-label',hero(g)+' · '+result(g)+' · '+show(values[i]));dot.style.left=px(i)+'%';dot.style.top=(Number.isFinite(values[i])?py(values[i]):94)+'%';
 if(!Number.isFinite(values[i]))dot.classList.add('gap');
 dot.onfocus=dot.onclick=dot.onmouseenter=()=>focus(i);box.append(dot);
 });
 box.onpointermove=e=>{if(e.pointerType==='touch'||e.buttons){const rect=box.getBoundingClientRect();focus(Math.max(0,Math.min(rows.length-1,Math.round(((e.clientX-rect.left)/rect.width*100-2)*(rows.length-1)/96))))}};
 focus(focusIndex);
 }
 plot();$('formStrip').replaceChildren();
 for(const g of rows.slice(-10)){
 const b=el('button',win(g)?t('В','W'):t('П','L'),win(g)?'victory':'defeat');
 b.title=hero(g)+' · '+result(g)+' · '+dur(g);b.setAttribute('aria-label',b.title);b.onclick=()=>reviewGame(g);$('formStrip').append(b)}
 series();
}
function series(){
 const n=++seriesRun,len=Math.floor(games.length/2),recent=games.slice(0,len),previous=games.slice(len,len*2);
 const btn=$('analyze'),out=$('report'),key='series-'+lang();
 btn.hidden=games.length<3||replies.has(key);btn.disabled=false;out.textContent=replies.get(key)||'';
 $('compare').replaceChildren();
 $('scope').textContent=games.length<3?t('Для разбора нужно минимум три матча.','Play at least three matches for a review.'):t('Матчей в серии — '+games.length+'. Сравниваем две группы по '+len+'.',games.length+' games in total. Comparing two groups of '+len+'.');
 if(games.length<3)return;
 const stats=rows=>[rows.length,rows.filter(win).length,avg(rows,ratio),avg(rows,g=>g.gold_per_min),avg(rows,g=>g.xp_per_min),avg(rows,g=>g.deaths),rows.every(g=>Number.isFinite(g.deaths))?rows.filter(g=>g.deaths>=8).length:null,rows.every(g=>Number.isFinite(ratio(g)))?rows.filter(g=>ratio(g)<2).length:null];
 const data={all:stats(games),previous:stats(previous),recent:stats(recent)};
 for(const [label,a,b] of [['',t('Раньше','Previous'),t('Сейчас','Recent')],[t('Винрейт','Win rate'),pct(previous),pct(recent)],['KDA',data.previous[2],data.recent[2]],[t('Смертей за игру','Deaths per game'),data.previous[5],data.recent[5]]]){
 const r=el('div','');r.append(el('span',label),el('span',a??'—'),el('b',b??'—'));$('compare').append(r)}
 btn.onclick=async()=>{
 btn.disabled=true;out.textContent=t('Сравниваю результаты…','Comparing your results…');
 try{
 const r=await fetch('https://roshiq-ai.baramobatare.workers.dev/explain',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({lang:lang(),series:data}),signal:AbortSignal.timeout(45000)});
 const answer=await r.json();if(n!==seriesRun)return;
 if(!r.ok||!answer.text)throw Error();
 replies.set(key,answer.text);out.textContent=answer.text;btn.hidden=true
 }catch{if(n===seriesRun)out.textContent=t('Тренер сейчас недоступен. Попробуйте ещё раз.','Coach unavailable. Try again.')}
 finally{if(n===seriesRun)btn.disabled=false}
 }
}


window.addEventListener('pageshow',load);window.addEventListener('pagehide',reset);
})();
