(()=>{
'use strict';
const $=id=>document.getElementById(id),en=()=>document.documentElement.lang==='en',t=(a,b)=>en()?b:a;
const nice=d=>/^\d{4}-\d\d-\d\d$/.test(d)?new Date(d+'T12:00:00Z').toLocaleDateString(en()?'en-GB':'ru-RU',{day:'numeric',month:'long',year:'numeric',timeZone:'UTC'}):String(d);
const node=(tag,s='',cls='')=>{const e=document.createElement(tag);e.textContent=s;if(cls)e.className=cls;return e};
function btn(text,cls,fn){const b=node('button',text,cls);b.onclick=fn;return b}
const number=n=>n.toLocaleString(en()?'en-GB':'ru-RU'),rate=x=>x.n?x.wr.toFixed(1)+'%':'—';
const roles=()=>t(['Все позиции','Керри','Мид','Офлейн','Поддержка','Полная поддержка'],['All positions','Carry','Mid','Offlane','Soft support','Hard support']);
let myPick=null,data,heroes,rows,pos=0,sort='wr',dir=-1,limit=20;
const draft=()=>location.hash==='#draft',teams=[[],[]],used=()=>teams.flat().concat(myPick?[myPick]:[]),modal=$('modal');
function portrait(h){
 const img=new Image();img.alt='';img.loading='lazy';img.referrerPolicy='no-referrer';
 img.src='site/portraits/'+h.id+'.png';
 img.onerror=()=>{img.onerror=null;img.src='site/logo-orange.png'};return img;
}
const search=(h,q)=>[h.name,h.ru,String(h.id)].some(s=>s.toLowerCase().replace(/[\s-]/g,'').includes(q.trim().toLowerCase().replace(/[\s-]/g,'')));
function calc(){rows=ratings(pos)}
function ratings(pos){
 let total=0;
 const rows=heroes.map(h=>{
  const obj=h.stats[$('rankFilter').value]||{},counts=pos?[obj[pos]].filter(Boolean):Object.values(obj);
  const [n,w]=counts.reduce(([a,b],[c,d])=>[a+c,b+d],[0,0]);total+=n;
  return {h,n,w,wr:n?w*100/n:-1,tier:'—',role:pos||Number(Object.keys(obj).sort((a,b)=>obj[b][0]-obj[a][0])[0])||h.roles[0]};
 });
 const eligible=rows.filter(x=>x.n>=500).sort((a,b)=>b.wr-a.wr||b.n-a.n);
 eligible.forEach((x,i)=>{const q=i/eligible.length;x.tier=q<.1?'S':q<.3?'A':q<.7?'B':q<.9?'C':'D'});
 rows.forEach(x=>x.pick=total?100*x.n/total:0);
 return rows;
}
function tier(x){return node('span',x.tier,'tier tier'+x.tier)}
function spark(h){
 const a=data.trend[h.id];if(!a)return node('span','—');
 const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 94 28');svg.setAttribute('class','spark');
 const low=Math.min(...a),span=Math.max(...a)-low||1;
 const line=document.createElementNS(svg.namespaceURI,'polyline');line.setAttribute('points',a.map((n,i)=>[2+i*15,25-22*(n-low)/span].join(',')).join(' '));line.setAttribute('fill','none');line.setAttribute('stroke','currentColor');line.setAttribute('stroke-width','2');svg.append(line);svg.style.color=a.at(-1)>=a[0]?'var(--good)':'var(--bad)';
 svg.setAttribute('aria-label',a.map(n=>(n/10).toFixed(2)+'%').join(' → '));return svg;
}
function table(){
 const q=$('search').value,grade=$('tierFilter').value;
 const list=rows.filter(x=>(!grade||grade===x.tier)&&search(x.h,q)).sort((a,b)=>sort==='name'?dir*a.h.name.localeCompare(b.h.name):!a.n||!b.n?b.n-a.n:dir*(a[sort]-b[sort])||b.n-a.n);
 const header=$('head');header.replaceChildren(node('span',t('Тир','Tier')));
 for(const [key,name] of [['name',t('Герой','Hero')],['wr',t('Винрейт','Win rate')],['n',t('Игры','Games')],['pick',t('Доля пиков','Pick share')]]){
 const b=btn(name+(sort===key?dir<0?' ↓':' ↑':''),'',()=>{dir=sort===key?-dir:key==='name'?1:-1;sort=key;table()});header.append(b)}
 header.append(node('span',t('Тренд · все','Trend · all')));
 $('table').replaceChildren();
 for(const x of list.slice(0,limit)){
 const r=btn('','statRow',()=>detail(x));const name=node('span','','name');name.append(portrait(x.h),node('b',x.h.name));
 r.append(tier(x),name,node('b',rate(x),x.wr>=50?'good':''),node('span',x.n?number(x.n):'—'),node('span',x.n?x.pick.toFixed(2)+'%':'—'),spark(x.h));$('table').append(r)
 }
 if(!list.length)$('table').append(node('p',t('Нет героев с такими фильтрами.','No heroes match these filters.')));
 $('more').hidden=list.length<=limit;$('more').textContent=t('Показать ещё','Show more')+' · '+Math.max(0,list.length-limit);
}
function leaders(){
 $('podium').replaceChildren();
 const best=rows.filter(x=>x.tier!=='—').sort((a,b)=>b.wr-a.wr||b.n-a.n).slice(0,3);
 for(const x of best){
 const b=btn('','feature',()=>detail(x));const info=node('span');info.append(node('strong',x.h.name),node('small',t('Игр · ','Games · ')+number(x.n)));
 b.append(portrait(x.h),tier(x),info,node('b',rate(x)));$('podium').append(b)}
}
function open(title){
 $('modalTitle').textContent=title;$('content').replaceChildren();if(!modal.open)modal.showModal();modal.scrollTop=0;return $('content')
}
function gearFor(x,limit){
 const h=x.h;
 return Object.values(data.items).map(item=>{
 const [, ,ps,against,req]=item;
 if(!ps.includes('*')&&!ps.includes(String(x.role))||!req.every(a=>a.startsWith('!')?!h.tags.includes(a.slice(1)):h.tags.includes(a)))return null;
 const enemies=teams[0].filter(e=>against.some(tag=>e.tags.includes(tag)));
 return enemies.length?{item,enemies}:null;
 }).filter(Boolean).sort((a,b)=>b.enemies.length-a.enemies.length).slice(0,limit);
}
function build(x,box){
 const h=x.h,stages=h.builds[x.role];
 box.append(node('h3',t('Сборка · ','Build · ')+roles()[x.role]));
 if(!stages)box.append(node('p',t('На этой позиции недостаточно данных о покупках.','Insufficient purchase data for this position.')));
 for(const [phase,title] of [['early',t('Начало','Early')],['mid',t('Середина','Mid')],['late',t('Поздняя игра','Late')]]){
 if(!stages?.[phase])continue;
 const line=node('div','','items');line.append(node('small',title));
 for(const id of stages[phase]){
 const item=data.items[id];const chip=node('span',item?.[0]||id.replace(/^item_/,'').replaceAll('_',' '));if(item)chip.title=item[en()?6:5];line.append(chip)}
 box.append(line)}
 const picks=gearFor(x,2);
 if(picks.length){box.append(node('h3',t('По ситуации','Situational options')));for(const {item,enemies} of picks)box.append(node('p',item[0]+t(' против ',' vs ')+enemies.map(e=>e.name).join(', ')+' — '+item[en()?6:5]))}
}
function detail(x){
 const h=x.h,box=open(h.name),intro=node('div','','bio');
 intro.append(portrait(h),tier(x),node('b',rate(x)+' · '+t('Игр · ','Games · ')+number(x.n)));box.append(intro);
 box.append(node('p',t('Доля пиков','Pick share')+' · '+x.pick.toFixed(2)+'%'));
 if(data.trend[h.id]){const a=data.trend[h.id];box.append(node('p',t('Популярность по OpenDota · все позиции и ранги','OpenDota popularity · all roles and ranks')),spark(h),node('small',a.map(v=>(v/10).toFixed(2)+'%').join(' → ')))}
 const actions=node('div','','choices');teams.forEach((team,i)=>{
 if(team.length<(i?4:5)&&!used().includes(h))actions.append(btn(i?t('+ В союзники','+ Add ally'):t('+ В противники','+ Add opponent'),'',()=>{team.push(h);modal.close();location.hash='draft';render()}))
 });
 if(!myPick&&!used().includes(h))actions.append(btn(t('Выбрать себе','Pick for me'),'',()=>chooseSelf(h)));
 box.append(actions);
 if(used().length&&!used().includes(h)){const a=score(x);for(const why of a.reasons.slice(0,4))box.append(node('p',why))}
 build(x,box);
}
function matches(rules,team,h){
 return rules.flatMap(([a,b,w,ru,eng])=>{
 if(!h.tags.includes(b))return [];
 const arr=team.filter(e=>e.tags.includes(a));
 return arr.length?[{v:+w*Math.sqrt(arr.length),why:t(ru,eng).replace(/\{[ea]\}/g,arr.map(e=>e.name).join(', '))}]:[];
 }).sort((a,b)=>b.v-a.v)
}
function score(x){
 const h=x.h,c=matches(data.counter,teams[0],h),s=matches(data.synergy,myPick?[...teams[1],myPick]:teams[1],h);
 const risk=teams[0].flatMap(e=>matches(data.counter,[h],e).map(a=>({...a,why:e.name+' — '+a.why}))).sort((a,b)=>b.v-a.v);
 const lanes=teams[0].flatMap(e=>{const v=h.lanes[e.id];if(!v)return [];const [n,w,d,l]=v;
 return [{v:(w-l)/(n+350),why:t('Линия против ','Lane vs ')+e.name+' · '+t('В/Н/П ','W/D/L ')+[w,d,l].join('/')+' ('+number(n)+')'}]}).sort((a,b)=>b.v-a.v);
 const sum=a=>a.slice(0,3).reduce((z,r,i)=>z+r.v/(i+1),0);
 const value=(x.wr-50)*.18*x.n/(x.n+1500)+sum(c)+.75*sum(s)-.65*sum(risk)+2.4*sum(lanes);
 const reasons=[c[0]?.why,s[0]?.why,lanes[0]?.why,risk[0]?t('Риск: ','Risk: ')+risk[0].why:null].filter(Boolean);
 return {x,value,reasons,risk:risk[0]?.why}
}
function chooseSelf(h){
 if(!used().includes(h)){myPick=h;modal.close();location.hash='draft';render()}
}
let itemPages;
async function itemTitle(title,key,name){
 try{
  itemPages??=fetch('/items/sitemap.xml',{signal:AbortSignal.timeout(5000)}).then(async r=>{
   if(!r.ok)throw Error();
   const xml=new DOMParser().parseFromString(await r.text(),'application/xml');
   return new Set(Array.from(xml.getElementsByTagName('loc'),n=>new URL(n.textContent).pathname))
  });
  const path='/items/'+key.slice(5).replaceAll('_','-')+'/';
  if((await itemPages).has(path)&&title.isConnected){
   const a=node('a',name+' ↗');a.href=path+'?lang='+(en()?'en':'ru');title.replaceChild(a,title.lastChild)
  }
 }catch{itemPages=null}
}
function drawComparison(){
 const host=$('composition');host.replaceChildren();
 if(!used().length)return;
 const ours=[...teams[1],...(myPick?[myPick]:[])],theirs=teams[0];
 const fields=[
  [t('Контроль','Control'),['stun','hex','silence','root','disarm']],
  [t('Урон','Damage'),['right_click','physical_burst','magic_burst','pure_damage','dot','percent_damage']],
  [t('Выживаемость','Survival'),['tanky','heal','save','high_armor','magic_resist','lifesteal','spell_immunity']],
  [t('Инициация','Initiation'),['initiator']]
 ];
 const board=node('section','','draftBoard'),heading=node('div','','draftRow');
 heading.append(node('b',t('Противники','Opponents')),node('span',t('Состав','Lineup')),node('b',t('Наша команда','Our team')));board.append(heading);
 const missing=[];
 for(const [label,tags] of fields){
  const row=node('div','','draftRow');
  for(const [i,team] of [theirs,ours].entries()){
   const list=team.filter(h=>tags.some(tag=>h.tags.includes(tag)));
   if(i&&team.length&&!list.length)missing.push(label.toLowerCase());
   const meter=node('div','','draftMeter');meter.title=list.map(h=>h.name).join(', ');
   const line=node('div');for(let j=0;j<5;j++)line.append(node('i','',j<list.length?'set':''));
   const count=node('b',team.length?list.length+'/'+team.length:'—');
   meter.append(count,line);row.append(meter);if(!i)row.append(node('span',label))
  }
  board.append(row)
 }
 board.append(node('small',t('Число героев с нужными свойствами среди выбранных. Один герой может попасть в несколько категорий.','Selected heroes with matching traits. One hero can cover multiple categories.')));
 if(missing.length)board.append(node('p',t('Пока не закрыты · ','Missing coverage · ')+missing.join(', ')));
 host.append(board);
 if(!myPick)return;
 const x=rows.find(x=>x.h===myPick),panel=node('section','','draftGear');
 const top=node('div','','draftPickTitle');
 const tools=node('div','','draftTools');
 const swap=btn(t('Сменить героя','Change hero'),'',()=>{myPick=null;renderDraft();$('suggestions').scrollIntoView({block:'nearest'})});
 swap.id='swapHero';
 tools.append(swap,btn(t('Сборка ↗','Build ↗'),'',()=>detail(x)));
 top.append(node('h3',t('Ваш пик · ','Your pick · ')+myPick.name+' · '+(pos?'':t('Авто · ','Auto · '))+roles()[x.role]),tools);
 panel.append(top);
 const picks=gearFor(x,4);
 if(!theirs.length)panel.append(node('p',t('Выберите противников для подбора предметов.','Select opponents to see item suggestions.')));
 else if(!picks.length)panel.append(node('p',t('Для этого состава нет особых рекомендаций. Проверьте обычную сборку.','No specific counters found. Check the standard build.')));
 else{
  const grid=node('div','','draftItems');
  for(const {item,enemies} of picks){
   const key=Object.keys(data.items).find(k=>data.items[k]===item);
   const card=node('article'),img=new Image();img.alt='';img.src='/site/items/'+key.slice(5)+'.png';img.onerror=()=>img.remove();
   const title=node('b',item[0]);title.prepend(img);itemTitle(title,key,item[0]);
   card.append(title,node('small',t('Против ','Against ')+enemies.map(h=>h.name).join(', ')),node('p',item[en()?6:5]));grid.append(card)
  }
  panel.append(grid)
 }
 host.append(panel)
}

function choose(i){
 const box=open(i===2?t('Мой герой','My hero'):i?t('Добавить союзника','Add an ally'):t('Добавить противника','Add an opponent'));
 const input=node('input');input.type='search';input.placeholder=t('Имя героя','Hero name');input.setAttribute('aria-label',input.placeholder);
 const grid=node('div','','picker');box.append(input,grid);
 function fill(){
 grid.replaceChildren();
 for(const h of heroes.filter(h=>search(h,input.value)).sort((a,b)=>a.name.localeCompare(b.name))){
 const b=btn('','',()=>{if(i===2)return chooseSelf(h);if(!used().includes(h)&&teams[i].length<(i?4:5))teams[i].push(h);modal.close();renderDraft()});b.disabled=used().includes(h);b.append(portrait(h),node('span',h.name));grid.append(b)}
 if(!grid.children.length)grid.append(node('p',t('Не найдено','No matches')))
 }
 input.oninput=fill;fill();input.focus();
}
const back=[],forward=[];
let last='',invalidLink=false;
function snapshot(){
 const ids=a=>a.map(h=>h.id).join('-');
 return [ids(teams[0]),ids(teams[1]),myPick?.id||0,pos,$('rankFilter').value].join('.')
}
function restore(value){
 const parts=value.split('.');
 if(parts.length!==5||value.length>80)return false;
 const [foes,allies,me,role,rank]=parts;
 if(!/^[0-5]$/.test(role)||!Array.from($('rankFilter').options).some(o=>o.value===rank))return false;
 const seen=new Set();
 function parse(ids,max){
  if(!ids)return [];
  const a=ids.split('-');
  if(a.length>max)return null;
  const list=[];
  for(const id of a){
   const h=heroes.find(x=>String(x.id)===id);
   if(!h||seen.has(id))return null;
   seen.add(id);list.push(h)
  }
  return list
 }
 const e=parse(foes,5),f=parse(allies,4),mine=parse(me==='0'?'':me,1);
 if(!e||!f||!mine||!me)return false;
 teams[0]=e;teams[1]=f;myPick=mine[0]||null;pos=Number(role);$('rankFilter').value=rank;
 return true
}
function draftURL(){
 const url=new URL('/meta.html',location.href);
 url.hash='draft';url.searchParams.set('lang',en()?'en':'ru');url.searchParams.set('picks',snapshot());return url.href
}
function syncDraft(){
 const value=snapshot();
 if(last&&last!==value){back.push(last);if(back.length>50)back.shift();forward.length=0;invalidLink=false}
 last=value;
 $('undoPick').disabled=!back.length;$('redoPick').disabled=!forward.length;
 $('copyDraft').disabled=!used().length;
 $('shareField').hidden=true;
 $('draftMessage').textContent=invalidLink?t('Не удалось открыть состав. Проверьте ссылку на драфт.','Invalid lineup. Check the draft link.'):'';
 const url=new URL(location.href);
 if(used().length)url.searchParams.set('picks',value);else url.searchParams.delete('picks');
 if(url.href!==location.href)history.replaceState(history.state,'',url);
}
function step(from,to){
 if(!from.length)return;
 to.push(snapshot());last=from.pop();restore(last);render()
}
$('undoPick').onclick=()=>step(back,forward);
$('redoPick').onclick=()=>step(forward,back);
$('copyDraft').onclick=async()=>{
 const url=draftURL();
 try{
  await navigator.clipboard.writeText(url);
  if(draftURL()===url)$('draftMessage').textContent=t('Ссылка на состав скопирована.','Draft link copied.')
 }catch{
  const input=$('shareField');input.value=url;input.hidden=false;input.focus();input.select();
  $('draftMessage').textContent=t('Скопируйте выделенную ссылку.','Copy the selected link.')
 }
};
function initDraft(){
 const input=new URLSearchParams(location.search).get('picks');
 if(input!==null)invalidLink=!restore(input);
 last=snapshot();
}
function navigateDraft(){
 if(heroes&&draft()){
  const input=new URLSearchParams(location.search).get('picks');
  if(input&&input!==last){
   if(restore(input))invalidLink=false;else invalidLink=true
  }
 }
 render()
}

function renderDraft(){
 syncDraft();
 teams.forEach((team,i)=>{
 const box=$(i?'friends':'enemies');box.replaceChildren();
 for(let j=0;j<(i?4:5);j++){
 const h=team[j],b=btn(h?'':'+','slot',()=>{if(h){team.splice(j,1);renderDraft()}else choose(i)});
 b.title=h?t('Убрать ','Remove ')+h.name:i?t('Добавить союзника','Add ally'):t('Добавить противника','Add opponent');b.setAttribute('aria-label',b.title);
 if(h)b.append(portrait(h),node('small',h.name));box.append(b)}
 if(i){
  const b=btn(myPick?'':t('+ Вы','+ You'),'slot self',()=>{if(myPick){myPick=null;renderDraft()}else choose(2)});
  b.title=myPick?t('Убрать ','Remove ')+myPick.name:t('Мой герой','My hero');b.setAttribute('aria-label',b.title);
  if(myPick)b.append(portrait(myPick),node('small',t('Вы · ','You · ')+myPick.name));box.append(b)
 }
 });
 drawComparison();const n=used().length;$('clear').disabled=!n;
 $('summary').textContent=n?t('Нажмите на героя, чтобы убрать его из драфта.','Select a hero to remove them from the draft.'):t('Выберите свою позицию сверху. «+ Вы» — ваш герой, остальные слоты — для команд.','Choose your position above. Use + You for your own pick.');
 const box=$('suggestions');box.replaceChildren();$('avoid').replaceChildren();
 if(!n||(myPick&&teams[1].length===4))return;
 const nextAlly=!!myPick;
 const ranked=(nextAlly?ratings(0):rows).filter(x=>x.n>=500&&!used().includes(x.h)&&(nextAlly||!pos||x.h.roles.includes(pos)||x.n>=.2*Object.values(x.h.stats[$('rankFilter').value]||{}).reduce((n,v)=>n+v[0],0))).map(score).sort((a,b)=>b.value-a.value);
 if(!ranked.length){box.append(node('p',t('Смените позицию или ранг — мало данных.','Insufficient data. Change position or rank.')));return}
 box.append(node('h2',nextAlly?t('Кого взять в союзники','Suggested allies'):t('Кого взять','Recommended picks')));
 const grid=node('div','','picks');box.append(grid);
 for(const {x,reasons} of ranked.slice(0,3)){
 const card=node('article'),head=node('div','','choiceTitle');head.append(portrait(x.h),node('b',x.h.name));card.append(head,node('small',roles()[x.role]+' · '+rate(x)+' · '+t('Игр · ','Games · ')+number(x.n)));
 for(const reason of reasons.slice(0,3))card.append(node('p',reason));
 card.append(nextAlly?btn(t('В союзники','Add ally'),'pickAlly',()=>{teams[1].push(x.h);renderDraft()}):btn(t('Выбрать себе','Pick for me'),'takePick',()=>chooseSelf(x.h)),btn(t('Сборка и детали ↗','Build and details ↗'),'inspectPick',()=>detail(x)));grid.append(card)
 }
 const avoid=ranked.slice(3).filter(a=>a.risk).reverse().slice(0,3);
 if(avoid.length){$('avoid').append(node('h3',t('Рискованные варианты','Risky picks')));for(const a of avoid)$('avoid').append(node('p',a.x.h.name+' · '+a.risk))}
}
function render(){
 if(!data)return;
 const d=draft();if(modal.open)modal.close();$('metaPanel').hidden=d;$('draftPanel').hidden=!d;
 $('title').textContent=d?t('Контрпики','Counterpicks'):t('Мета героев','Hero stats');
 $('sub').textContent=d?t('Соберите драфт и выберите свою позицию.','Build your draft and select your position.'):t('Статистика за неделю · STRATZ · ','Weekly statistics · STRATZ · ')+nice(data.date);
 $('metaTab').setAttribute('aria-current',String(!d));$('draftTab').setAttribute('aria-current',String(d));
 $('search').placeholder=t('Найти героя','Search heroes');$('search').setAttribute('aria-label',$('search').placeholder);
 $('rankFilter').setAttribute('aria-label',t('Ранг','Rank'));$('tierFilter').setAttribute('aria-label',t('Тир','Tier'));$('close').setAttribute('aria-label',t('Закрыть','Close'));
 $('positions').replaceChildren();
 roles().forEach((r,i)=>{const b=btn((i?i+' · ':'')+r,'',()=>{pos=i;limit=20;render()});b.setAttribute('aria-pressed',String(i===pos));$('positions').append(b)});
 calc();if(d)renderDraft();else{leaders();table()}
 $('notes').replaceChildren(...[
 t('Data provided by STRATZ. Неделя рейтинговых игр по '+nice(data.date)+'. Доля пиков — как часто героя выбирали среди всех пиков в этой группе. Топ и тиры — по винрейту от 500 игр. S — первые 10%, A — следующие 20%, B — 40%, C — 20%, D — оставшиеся 10%.','Data provided by STRATZ. Ranked week ending '+data.date+'. Pick share is a share of all hero selections in the group. Tiers by win rate with 500+ games, from top to bottom: 10%, 20%, 40%, 20%, 10%.'),
 t('Тренд показывает долю пиков среди всех героев за семь интервалов OpenDota. Срез от '+data.odDate+', без фильтров позиции и ранга.','Trend shows pick share over seven OpenDota intervals for all ranks and roles. Snapshot: '+data.odDate+'.'),
 t('Подбор учитывает винрейт, правила ROSHIQ для соперников и союзников, а также исходы линий по всем рангам ('+nice(data.laneDate)+'). В/Н/П — победы, ничьи и поражения на линии. В карточках указан общий винрейт выбранной группы. Сборки STRATZ и OpenDota от '+data.buildDate+'.','Picks use win rate, ROSHIQ counter and synergy rules plus all-rank lane results ('+nice(data.laneDate)+'). W/D/L refers to lane outcomes. Card win rates cover the filtered group. STRATZ and OpenDota builds: '+data.buildDate+'.')
 ].map(s=>node('p',s)));
}
$('more').onclick=()=>{limit+=20;table()};$('clear').onclick=()=>{myPick=null;teams.forEach(a=>a.length=0);renderDraft()};
$('rankFilter').onchange=()=>{limit=20;render()};$('tierFilter').onchange=$('search').oninput=()=>{limit=20;table()};
$('close').onclick=()=>modal.close();modal.onclick=e=>{const r=modal.getBoundingClientRect();if(e.target===modal&&(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom))modal.close()};
window.addEventListener('hashchange',navigateDraft);document.addEventListener('langchange',render);
async function load(){
 try{const r=await fetch('site/meta.json',{cache:'no-cache',signal:AbortSignal.timeout(15000)});if(!r.ok)throw Error();
 data=await r.json();heroes=data.heroes;initDraft();render();$('loading').hidden=true;$('ready').hidden=false}
 catch{$('loading').removeAttribute('data-en');$('loading').replaceChildren(btn(t('Загрузить статистику ещё раз','Retry loading statistics'),'',load))}
}
load();
})();
