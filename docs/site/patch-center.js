(()=>{
const $=id=>document.getElementById(id),en=()=>document.documentElement.lang==='en',t=(a,b)=>en()?b:a;
function node(tag,text='',cls=''){const n=document.createElement(tag);n.textContent=text;n.className=cls;return n}
const get=async file=>{const r=await fetch('/site/patches/'+file+'.json',{cache:'no-cache',signal:AbortSignal.timeout(15000)});if(!r.ok)throw Error();return r.json()};
const nice=(d,brief)=>/^\d{4}-\d\d-\d\d$/.test(d)?new Date(d+'T12:00:00Z').toLocaleDateString(en()?'en-GB':'ru-RU',{day:'numeric',month:'long',...(brief?{}:{year:'numeric'}),timeZone:'UTC'}):String(d);
const query=new URLSearchParams(location.search),cache=new Map();
let versions=[],data=[],category='',limit=18,seq=0,ready=false;
const version=$('version'),lookup=$('lookup'),dir=$('direction'),cards=$('pcCards'),status=$('pcStatus'),more=$('pcMore');
const norm=s=>s.toLowerCase().replace(/ё/g,'е').replace(/[^\p{L}\p{N}]/gu,'');
function render(){
 if(!ready)return;
 const needle=norm(lookup.value),d=dir.value;
 const hits=data.filter(x=>(!needle||x.search.includes(needle))&&(!d||(d==='wr'?x.wr:x.notes.some(n=>n[4]===+d))));
 for(const btn of document.querySelectorAll('.pcFilters button')){
  btn.setAttribute('aria-pressed',String(category===btn.value));
  btn.dataset.count=hits.filter(x=>!btn.value||x.kind===btn.value).length;
 }
 const list=hits.filter(x=>!category||x.kind===category);
 const source=$('pcSource');source.replaceChildren();
 if(version.value!=='all'){
  const a=node('a','Valve · '+version.value+' ↗');a.href='https://www.dota2.com/patches/'+version.value+(en()?'':'?l=russian');a.target='_blank';a.rel='noopener';
  source.append(a);
 }
 source.append(node('span',t('Цветом отмечены распознанные усиления и ослабления. Винрейт сравниваем за первую и последнюю полные недели патча по данным STRATZ.','Colors mark inferred buffs and nerfs. Win rates compare the first and last available full weeks of the patch using STRATZ data.')));
 const noStats=!data.some(x=>x.wr);
 status.textContent=list.length?t('Найдено · ','Results · ')+list.length:noStats&&d==='wr'?t('Не хватает двух полных недель статистики по этому патчу.','Two full weeks of data are unavailable for this patch.'):t('Совпадений нет. Попробуй другой патч или сбрось фильтры.','No matches. Try another patch or clear filters.');
 if(noStats&&d!=='wr')status.append(node('span',t(' · Недостаточно недель для сравнения винрейта',' · Insufficient weeks for win rate comparison')));
 cards.replaceChildren();
 for(const x of list.slice(0,limit)){
  const card=node('article','','hcard'),head=node('div','','pcHead');
  if(x.icon){const img=new Image();img.alt='';img.loading='lazy';img.src=x.icon;img.onerror=()=>img.remove();head.append(img)}
  const info=node('div'),title=node('h2'),name=x.kind==='general'&&!en()?x.alias:x.name;
  if(x.url){const a=node('a',name+' ↗');a.href=x.url;title.append(a)}else title.textContent=name;
  info.append(node('small',x.v+' · '+({heroes:t('Герой','Hero'),items:t('Предмет','Item'),general:t('Общее','General')})[x.kind]),title);head.append(info);
  if(x.wr){
   const [a,b]=x.wr,delta=+(b[1]-a[1]).toFixed(2);
   const stat=node('div','','pcRate');
   stat.append(node('small',t('Винрейт · ','Win rate · ')+nice(a[0],1)+' → '+nice(b[0],1)),node('b',a[1]+'% → '+b[1]+'%  '+(delta>0?'+':'')+delta+t(' п. п.',' pp'),delta>0?'up':delta<0?'down':''));
   head.append(stat)
  }
  card.append(head);
  let group;
  for(const n of x.notes){
   if((d==='1'||d==='-1')&&n[4]!==+d)continue;
   const label=n[en()?1:0];
   if(label&&label!==group)card.append(node('h3',label));group=label;
   const line=node('p',n[en()?3:2]);line.prepend(node('b',n[4]>0?'↑':n[4]<0?'↓':'·',n[4]>0?'up':n[4]<0?'down':''));card.append(line)
  }
  cards.append(card)
 }
 more.hidden=list.length<=limit;
}
function change(){
 limit=18;
 const params=new URLSearchParams(location.search);params.set('patch',version.value);
 for(const [k,v] of [['q',lookup.value],['type',category],['change',dir.value]])v?params.set(k,v):params.delete(k);
 history.replaceState(null,'','?'+params);render()
}
async function load(){
 const n=++seq;ready=false;cards.replaceChildren();more.hidden=true;$('pcSource').replaceChildren();
 status.textContent=t('Загружаем изменения…','Loading patch notes…');
 try{
  if(!versions.length){
   versions=await get('index');
   for(const [v,date] of versions)version.add(new Option(v+' · '+nice(date),v));
   version.add(new Option(t('Все патчи','All patches'),'all'));
   if(Array.from(version.options).some(o=>o.value===query.get('patch')))version.value=query.get('patch');
  }
  const picks=versions.filter(([v])=>version.value==='all'||v===version.value);
  const entries=await Promise.all(picks.map(async([v])=>{
   if(!cache.has(v))cache.set(v,(await get(v)).map(x=>({...x,v,search:norm([x.name,x.alias,...x.notes.flatMap(n=>n.slice(0,2))].join(' '))})));
   return cache.get(v)
  }));
  if(n!==seq)return;
  data=entries.flat();ready=true;change()
 }catch{if(n===seq){status.textContent=t('Не удалось загрузить патч. ','Patch unavailable. ');const retry=node('button',t('Повторить','Retry'));retry.onclick=load;status.append(retry)}}
}
lookup.value=(query.get('q')||'').slice(0,80);
if(['heroes','items','general'].includes(query.get('type')))category=query.get('type');
if(['wr','1','-1'].includes(query.get('change')))dir.value=query.get('change');
version.onchange=load;lookup.oninput=change;dir.onchange=change;
for(const btn of document.querySelectorAll('.pcFilters button'))btn.onclick=()=>{category=btn.value;change()};
more.onclick=()=>{limit+=18;render()};
document.addEventListener('langchange',()=>{versions.forEach(([v,date],i)=>{version.options[i].textContent=v+' · '+nice(date)});if(versions.length)version.lastElementChild.textContent=t('Все патчи','All patches');render()});
load()
})();
