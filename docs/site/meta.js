(()=>{
'use strict';
const $=id=>document.getElementById(id),en=()=>document.documentElement.lang==='en',t=(a,b)=>en()?b:a;
const node=(tag,s='',cls='')=>{const e=document.createElement(tag);e.textContent=s;if(cls)e.className=cls;return e};
function btn(text,cls,fn){const b=node('button',text,cls);b.onclick=fn;return b}
const number=n=>n.toLocaleString(en()?'en-GB':'ru-RU'),rate=x=>x.n?x.wr.toFixed(1)+'%':'—';
const roles=()=>t(['Все позиции','Керри','Мид','Офлейн','Поддержка','Полная поддержка'],['All positions','Carry','Mid','Offlane','Soft support','Hard support']);
let data,heroes,rows,pos=0,sort='wr',dir=-1,limit=20;
const draft=()=>location.hash==='#draft',teams=[[],[]],used=()=>teams.flat(),modal=$('modal');
function portrait(h){
 const img=new Image();img.alt='';img.loading='lazy';img.referrerPolicy='no-referrer';
 img.src=h.id===150?'https://cdn.cloudflare.steamstatic.com/apps/dota2/images/dota_react/heroes/bex.png':'site/portraits/'+h.id+'.png';
 img.onerror=()=>{img.onerror=null;img.src='site/logo-orange.png'};return img;
}
const search=(h,q)=>[h.name,h.ru,String(h.id)].some(s=>s.toLowerCase().replace(/[\s-]/g,'').includes(q.trim().toLowerCase().replace(/[\s-]/g,'')));
function calc(){
 let total=0;
 rows=heroes.map(h=>{
  const obj=h.stats[$('rankFilter').value]||{},counts=pos?[obj[pos]].filter(Boolean):Object.values(obj);
  const [n,w]=counts.reduce(([a,b],[c,d])=>[a+c,b+d],[0,0]);total+=n;
  return {h,n,w,wr:n?w*100/n:-1,tier:'—',role:pos||Number(Object.keys(obj).sort((a,b)=>obj[b][0]-obj[a][0])[0])||h.roles[0]};
 });
 const eligible=rows.filter(x=>x.n>=500).sort((a,b)=>b.wr-a.wr||b.n-a.n);
 eligible.forEach((x,i)=>{const q=i/eligible.length;x.tier=q<.1?'S':q<.3?'A':q<.7?'B':q<.9?'C':'D'});
 rows.forEach(x=>x.pick=total?100*x.n/total:0);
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
 const picks=Object.values(data.items).map(item=>{
 const [, ,ps,against,req]=item;
 if(!ps.includes('*')&&!ps.includes(String(x.role))||!req.every(a=>a.startsWith('!')?!h.tags.includes(a.slice(1)):h.tags.includes(a)))return null;
 const enemies=teams[0].filter(e=>against.some(tag=>e.tags.includes(tag)));
 return enemies.length?{item,enemies}:null;
 }).filter(Boolean).sort((a,b)=>b.enemies.length-a.enemies.length).slice(0,2);
 if(picks.length){box.append(node('h3',t('По ситуации','Situational options')));for(const {item,enemies} of picks)box.append(node('p',item[0]+t(' против ',' vs ')+enemies.map(e=>e.name).join(', ')+' — '+item[en()?6:5]))}
}
function detail(x){
 const h=x.h,box=open(h.name),intro=node('div','','bio');
 intro.append(portrait(h),tier(x),node('b',rate(x)+' · '+t('Игр · ','Games · ')+number(x.n)));box.append(intro);
 box.append(node('p',t('Доля пиков','Pick share')+' · '+x.pick.toFixed(2)+'%'));
 if(data.trend[h.id]){const a=data.trend[h.id];box.append(node('p',t('Популярность по OpenDota · все позиции и ранги','OpenDota popularity · all roles and ranks')),spark(h),node('small',a.map(v=>(v/10).toFixed(2)+'%').join(' → ')))}
 const actions=node('div','','choices');teams.forEach((team,i)=>{
 if(team.length<(i?4:5)&&!used().includes(h))actions.append(btn(i?t('+ В союзники','+ Add ally'):t('+ В противники','+ Add opponent'),'',()=>{team.push(h);modal.close();location.hash='draft';render()}))
 });box.append(actions);
 if(used().length){const a=score(x);for(const why of a.reasons.slice(0,4))box.append(node('p',why))}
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
 const h=x.h,c=matches(data.counter,teams[0],h),s=matches(data.synergy,teams[1],h);
 const risk=teams[0].flatMap(e=>matches(data.counter,[h],e).map(a=>({...a,why:e.name+' — '+a.why}))).sort((a,b)=>b.v-a.v);
 const lanes=teams[0].flatMap(e=>{const v=h.lanes[e.id];if(!v)return [];const [n,w,d,l]=v;
 return [{v:(w-l)/(n+350),why:t('Линия против ','Lane vs ')+e.name+' · '+t('В/Н/П ','W/D/L ')+[w,d,l].join('/')+' ('+number(n)+')'}]}).sort((a,b)=>b.v-a.v);
 const sum=a=>a.slice(0,3).reduce((z,r,i)=>z+r.v/(i+1),0);
 const value=(x.wr-50)*.18*x.n/(x.n+1500)+sum(c)+.75*sum(s)-.65*sum(risk)+2.4*sum(lanes);
 const reasons=[c[0]?.why,s[0]?.why,lanes[0]?.why,risk[0]?t('Риск: ','Risk: ')+risk[0].why:null].filter(Boolean);
 return {x,value,reasons,risk:risk[0]?.why}
}
function choose(i){
 const box=open(i?t('Добавить союзника','Add an ally'):t('Добавить противника','Add an opponent'));
 const input=node('input');input.type='search';input.placeholder=t('Имя героя','Hero name');input.setAttribute('aria-label',input.placeholder);
 const grid=node('div','','picker');box.append(input,grid);
 function fill(){
 grid.replaceChildren();
 for(const h of heroes.filter(h=>search(h,input.value)).sort((a,b)=>a.name.localeCompare(b.name))){
 const b=btn('','',()=>{if(!used().includes(h)&&teams[i].length<(i?4:5))teams[i].push(h);modal.close();renderDraft()});b.disabled=used().includes(h);b.append(portrait(h),node('span',h.name));grid.append(b)}
 if(!grid.children.length)grid.append(node('p',t('Не найдено','No matches')))
 }
 input.oninput=fill;fill();input.focus();
}
function renderDraft(){
 teams.forEach((team,i)=>{
 const box=$(i?'friends':'enemies');box.replaceChildren();
 for(let j=0;j<(i?4:5);j++){
 const h=team[j],b=btn(h?'':'+','slot',()=>{if(h){team.splice(j,1);renderDraft()}else choose(i)});
 b.title=h?t('Убрать ','Remove ')+h.name:i?t('Добавить союзника','Add ally'):t('Добавить противника','Add opponent');b.setAttribute('aria-label',b.title);
 if(h)b.append(portrait(h),node('small',h.name));box.append(b)}
 if(i)box.append(node('span',t('Вы','You'),'self'))
 });
 const n=used().length;$('clear').disabled=!n;
 $('summary').textContent=n?t('Нажмите на героя, чтобы убрать его из драфта.','Select a hero to remove them from the draft.'):t('Нажмите «+» и выберите хотя бы одного героя. Позиция сверху — ваша.','Choose at least one hero with +. The position above is yours.');
 const box=$('suggestions');box.replaceChildren();$('avoid').replaceChildren();
 if(!n)return;
 const ranked=rows.filter(x=>x.n>=500&&!used().includes(x.h)&&(!pos||x.h.roles.includes(pos)||x.n>=.2*Object.values(x.h.stats[$('rankFilter').value]||{}).reduce((n,v)=>n+v[0],0))).map(score).sort((a,b)=>b.value-a.value);
 if(!ranked.length){box.append(node('p',t('Смените позицию или ранг — мало данных.','Insufficient data. Change position or rank.')));return}
 box.append(node('h2',t('Кого взять','Recommended picks')));
 const grid=node('div','','picks');box.append(grid);
 for(const {x,reasons} of ranked.slice(0,3)){
 const card=node('article'),head=node('div','','choiceTitle');head.append(portrait(x.h),node('b',x.h.name));card.append(head,node('small',roles()[x.role]+' · '+rate(x)+' · '+t('Игр · ','Games · ')+number(x.n)));
 for(const reason of reasons.slice(0,3))card.append(node('p',reason));
 card.append(btn(t('Сборка и детали ↗','Build and details ↗'),'',()=>detail(x)));grid.append(card)
 }
 const avoid=ranked.slice(3).filter(a=>a.risk).reverse().slice(0,3);
 if(avoid.length){$('avoid').append(node('h3',t('Рискованные варианты','Risky picks')));for(const a of avoid)$('avoid').append(node('p',a.x.h.name+' · '+a.risk))}
}
function render(){
 if(!data)return;
 const d=draft();if(modal.open)modal.close();$('metaPanel').hidden=d;$('draftPanel').hidden=!d;
 $('title').textContent=d?t('Контрпики','Counterpicks'):t('Мета героев','Hero stats');
 $('sub').textContent=d?t('Соберите драфт и выберите свою позицию.','Build your draft and select your position.'):t('Статистика за неделю · STRATZ · ','Weekly statistics · STRATZ · ')+data.date;
 $('metaTab').setAttribute('aria-current',String(!d));$('draftTab').setAttribute('aria-current',String(d));
 $('search').placeholder=t('Найти героя','Search heroes');$('search').setAttribute('aria-label',$('search').placeholder);
 $('rankFilter').setAttribute('aria-label',t('Ранг','Rank'));$('tierFilter').setAttribute('aria-label',t('Тир','Tier'));$('close').setAttribute('aria-label',t('Закрыть','Close'));
 $('positions').replaceChildren();
 roles().forEach((r,i)=>{const b=btn((i?i+' · ':'')+r,'',()=>{pos=i;limit=20;render()});b.setAttribute('aria-pressed',String(i===pos));$('positions').append(b)});
 calc();if(d)renderDraft();else{leaders();table()}
 $('notes').replaceChildren(...[
 t('Data provided by STRATZ. Неделя рейтинговых игр по '+data.date+'. Доля пиков — как часто героя выбирали среди всех пиков в этой группе. Топ и тиры — по винрейту от 500 игр. S — первые 10%, A — следующие 20%, B — 40%, C — 20%, D — оставшиеся 10%.','Data provided by STRATZ. Ranked week ending '+data.date+'. Pick share is a share of all hero selections in the group. Tiers by win rate with 500+ games, from top to bottom: 10%, 20%, 40%, 20%, 10%.'),
 t('Тренд показывает долю пиков среди всех героев за семь интервалов OpenDota. Срез от '+data.odDate+', без фильтров позиции и ранга.','Trend shows pick share over seven OpenDota intervals for all ranks and roles. Snapshot: '+data.odDate+'.'),
 t('Подбор учитывает винрейт, правила ROSHIQ для соперников и союзников, а также исходы линий по всем рангам ('+data.laneDate+'). В/Н/П — победы, ничьи и поражения на линии. В карточках указан общий винрейт выбранной группы. Сборки STRATZ и OpenDota от '+data.buildDate+'.','Picks use win rate, ROSHIQ counter and synergy rules plus all-rank lane results ('+data.laneDate+'). W/D/L refers to lane outcomes. Card win rates cover the filtered group. STRATZ and OpenDota builds: '+data.buildDate+'.')
 ].map(s=>node('p',s)));
}
$('more').onclick=()=>{limit+=20;table()};$('clear').onclick=()=>{teams.forEach(a=>a.length=0);renderDraft()};
$('rankFilter').onchange=()=>{limit=20;render()};$('tierFilter').onchange=$('search').oninput=()=>{limit=20;table()};
$('close').onclick=()=>modal.close();modal.onclick=e=>{const r=modal.getBoundingClientRect();if(e.target===modal&&(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom))modal.close()};
window.addEventListener('hashchange',render);document.addEventListener('langchange',render);
async function load(){
 try{const r=await fetch('site/meta.json',{cache:'no-cache',signal:AbortSignal.timeout(15000)});if(!r.ok)throw Error();
 data=await r.json();heroes=data.heroes;render();$('loading').hidden=true;$('ready').hidden=false}
 catch{$('loading').removeAttribute('data-en');$('loading').replaceChildren(btn(t('Загрузить статистику ещё раз','Retry loading statistics'),'',load))}
}
load();
})();
