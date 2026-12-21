(()=>{
'use strict';
const $=s=>document.querySelector(s),en=()=>document.documentElement.lang==='en',t=(ru,eng)=>en()?eng:ru;
function el(tag,cls='',text=''){const n=document.createElement(tag);n.className=cls;n.textContent=text;return n}
const json=async url=>{const r=await fetch(url,{signal:AbortSignal.timeout(8500)});if(!r.ok)throw Error('Unavailable');return r.json()};
const motion=matchMedia('(prefers-reduced-motion:reduce)');
const seen=new WeakSet();
const observer=new IntersectionObserver(entries=>{
 for(const e of entries)if(e.isIntersecting){
  observer.unobserve(e.target);
  if(!motion.matches&&e.boundingClientRect.top>0)e.target.classList.add('rqEnter');
 }
},{rootMargin:'0px 0px -6% 0px'});
const cards='.hcard,.hcta,.winPanel,.feature,.review,.cbox,#out .card,.arenaGrid .prize,#dashboard .trends,.hgrid>li';
const metrics='#table .statRow>b,#myGame .pf-metrics strong,#metrics>div>strong,.kp>div>b';
const states='#loading,#status,#message,#out .status,#trend,#aiOut .verdict';
function each(root,sel,fn){
 if(root.nodeType!==1)return;
 if(root.matches(sel))fn(root);
 root.querySelectorAll(sel).forEach(fn);
}
function meter(n){
 const m=n.textContent.trim().match(/^(\d+(?:[.,]\d+)?)\s*%$/);
 if(!m)return;
 const v=Number(m[1].replace(',','.'));if(v>100)return;
 n.style.setProperty('--rate',v+'%');
 n.style.setProperty('--fill',v>=50?'#74e5aa':'#ff897f');n.classList.add('rqPercent');
}
function busy(n){
 n.classList.toggle('rqBusy',/^(загружа|открываю|ищу |собираю|loading|opening|searching|fetching|looking up|analy[sz]ing)/i.test(n.textContent.trim())&&!n.querySelector('button,svg'));
}
const floating=el('aside');floating.id='rqFloat';floating.setAttribute('popover','manual');
let anchor,serial=0,closing,opening,touch,previous;
const gear=new WeakMap(),skills=new WeakMap(),canPop=!!floating.showPopover;
let catalog;
const loadCatalog=()=>catalog??=json('/site/gear-info.json?v=1').catch(()=>{catalog=null;return {}});
const targetSelector='.rqSpell,[data-rq-gear],#rqNav .steamEntry[href*="account.html"]';
function hide(){
 clearTimeout(closing);clearTimeout(opening);serial++;
 if(anchor){anchor.removeAttribute('aria-describedby');anchor.removeAttribute('aria-expanded')}
 anchor=null;
 if(floating.isConnected&&floating.matches(':popover-open'))floating.hidePopover();
 floating.remove();floating.replaceChildren();
}
function position(){
 if(!anchor?.isConnected)return hide();
 const r=anchor.getBoundingClientRect(),w=floating.offsetWidth,h=floating.offsetHeight;
 const below=r.bottom+9;
 const y=below+h<innerHeight-8||r.top<h+16?below:r.top-h-9;
 floating.style.left=Math.max(10,Math.min(innerWidth-w-12,r.left+(r.width-w)/2))+'px';
 floating.style.top=Math.max(8,Math.min(innerHeight-h-10,y))+'px';
}
function heading(title,kind,src){
 const head=el('div','rqHead'),names=el('div');
 if(src){const img=new Image();img.alt='';img.referrerPolicy='no-referrer';img.onerror=()=>img.remove();img.src=src;head.append(img)}
 names.append(el('strong','',title),el('small','',kind));head.append(names);return head;
}
function action(label,url){const a=el('a','',label+' →');a.href=url;return a}
async function profile(a,key){
 const path=a.href,open=()=>action(t('Мой кабинет','My account'),path);
 const local=$('#myGame:not([hidden]) .pf-head');
 if(local&&!$('#myGame .pf-loading')){
  const name=local.querySelector('strong').textContent,rank=local.querySelector('small').textContent;
  floating.append(heading(name,rank,local.querySelector('img')?.src));
  const stats=el('div','rqValues');
  for(const row of document.querySelectorAll('#myGame .pf-metrics>div')){
   const val=row.querySelector('strong')?.textContent;
   if(val&&val!=='…')stats.append(el('span','',(val.includes('%')?t('Винрейт · ','Win rate · '):'')+row.querySelector('small').textContent),el('b','',val));
  }
  const last=$('#myGame .pf-match');
  if(last)stats.append(el('span','',last.querySelector('strong').textContent),el('b',last.querySelector('span').className,last.querySelector('span').textContent));
  if(stats.children.length)floating.append(stats);
  floating.append(open());return;
 }
 floating.append(el('div','rqBusy',t('Загружаем профиль…','Loading profile…')));
 try{
  const res=await fetch('/event-api/account',{cache:'no-store',signal:AbortSignal.timeout(5000)});
  if(!res.ok)throw Error();
  const user=await res.json();
  if(key!==serial)return;
  if(!/^[1-9]\d{0,9}$/.test(user.id)||!(user.until>Date.now()))throw Error();
  const url='/od/api/players/'+user.id;
  const [p,wl]=await Promise.all([json(url).catch(()=>null),json(url+'/wl').catch(()=>null)]);
  if(key!==serial||a.href!==path)return;
  const src=p?.profile?.avatarmedium;
  const photo=/^https:\/\/avatars(?:\.(?:akamai|fastly))?\.steamstatic\.com\//i.test(src)?src:null;
  floating.replaceChildren(heading(p?.profile?.personaname||t('Мой кабинет','My account'),'Dota ID · '+user.id,photo));
  const total=wl?.win+wl?.lose;
  if(Number.isFinite(total)&&total>0){
   const stats=el('div','rqValues');
   stats.append(el('span','',t('Матчей','Matches')),el('b','',total.toLocaleString()),el('span','',t('Винрейт','Win rate')),el('b','',Math.round(wl.win*100/total)+'%'));floating.append(stats)
  }
  floating.append(open());
 }catch{if(key===serial)floating.replaceChildren(el('p','',t('Профиль временно недоступен','Profile unavailable')),open())}
}
async function show(a){
 if(!a.isConnected||anchor===a)return;
 hide();anchor=a;const key=serial;
 (a.closest('dialog')||document.body).append(floating);
 a.setAttribute('aria-describedby',floating.id);a.setAttribute('aria-expanded','true');
 const spell=skills.get(a),item=gear.get(a);
 let pending;
 if(spell){
  const [icon,ru,eng,desc,descr,innate]=spell;
  floating.append(heading(t(ru,eng),innate?t('Врождённая способность','Innate ability'):t('Способность','Ability'),icon&&'/site/spells/'+icon+'.png'),el('p','',t(desc,descr)))
 }else if(item){
  const url=a.getAttribute('href');
  floating.append(el('div','rqBusy',t('Предмет','Item')));
  pending=loadCatalog().then(data=>{
   if(key!==serial)return;
   const info=data[item.slug]||Object.values(data).find(x=>x[0]===item.name);
   const text=info?t(info[1],info[2]):t(item.ru,item.en);
   floating.replaceChildren(heading(info?.[0]||item.name,t('Предмет','Item'),info?'/site/items/'+info[3]+'.png':a.querySelector('img')?.src));
   if(text)floating.append(el('p','',text));
   if(url)floating.append(action(t('Открыть предмет','View item'),url));
  });
 }else if(a.matches('.steamEntry[href*="account.html"]'))pending=profile(a,key);
 else return hide();
 floating.showPopover();position();
 if(pending){await pending;if(key===serial)position()}
}
function addGear(a){
 if(gear.has(a)||!canPop)return;
 const parent=a.closest('.it')||a;
 const href=a.getAttribute('href')||'';
 const slug=href.match(/items\/([^/]+)\//)?.[1];
 if(!slug&&!a.hasAttribute('title'))return;
 gear.set(a,{slug,name:(a.querySelector('b,span')||a).textContent.trim(),ru:parent.title,en:parent.dataset.enTitle||parent.title});
 parent.removeAttribute('title');a.dataset.rqGear='';
 if(!a.matches('a')){a.tabIndex=0;a.setAttribute('role','button')}
}
async function addSkills(portrait){
 const id=portrait.getAttribute('src')?.match(/portraits\/(\d+)\.png/)?.[1];
 const host=portrait.closest('.hhead-in')?.querySelector('h1')?.parentElement||portrait.closest('#content .bio');
 if(!id||!host||host.dataset.spells)return;
 host.dataset.spells=id;
 try{
  const data=await json('/site/spells/'+id+'.json?v=1');
  if(!host.isConnected||!data.length)return;
  const bar=el('div','rqSpells'),label=el('span','',t('Способности','Abilities'));
  label.dataset.ru='Способности';label.dataset.en='Abilities';bar.append(label);
  for(const row of data){
   const button=el('button','rqSpell');button.type='button';
   button.setAttribute('aria-label',t(row[1],row[2]));skills.set(button,row);
   const fallback=()=>button.textContent=row[2].split(/\s+/).map(x=>x[0]).join('').slice(0,2);
   if(row[0]){const img=new Image();img.alt='';img.loading='lazy';img.onerror=fallback;img.src='/site/spells/'+row[0]+'.png';button.append(img)}else fallback();
   bar.append(button);
  }
  if(host.matches('.bio'))host.after(bar);else host.append(bar);
 }catch{delete host.dataset.spells}
}
function scan(root){
 if(root.nodeType!==1||root.closest('#rqFloat'))return;
 each(root,cards,n=>{if(!seen.has(n)){seen.add(n);observer.observe(n)}});
 each(root,metrics,meter);each(root,states,busy);
 each(root,'.it a[href*="/items/"],a[href*="/items/"]:has(img[src*="/site/items/"]),#content .items span[title]',addGear);
 if(canPop)each(root,'.hhead-in img.hportrait,#content .bio img',addSkills);
}
scan(document.body);
new MutationObserver(changes=>{
 if(anchor&&(!anchor.isConnected||!anchor.matches(targetSelector)))hide();
 for(const c of changes){
  if(c.target.closest?.('#rqFloat'))continue;
  if(c.target.matches?.(states))busy(c.target);
  for(const n of c.addedNodes)scan(n)
 }
}).observe(document.body,{childList:true,subtree:true,attributeFilter:['href']});
if(!canPop)return;
function defer(){clearTimeout(opening);clearTimeout(closing);closing=setTimeout(hide,180)}
document.addEventListener('pointerover',e=>{
 if(e.pointerType!=='mouse')return;
 if(floating.contains(e.target)){clearTimeout(closing);return}
 const a=e.target.closest(targetSelector);
 if(!a)return;
 clearTimeout(closing);clearTimeout(opening);opening=setTimeout(()=>show(a),120);
});
document.addEventListener('pointerout',e=>{
 if(e.pointerType!=='mouse')return;
 const a=e.target.closest(targetSelector);
 if((a&&!a.contains(e.relatedTarget))||(floating.contains(e.target)&&!floating.contains(e.relatedTarget)))defer();
});
document.addEventListener('focusin',e=>{
 if(floating.contains(e.target))return;
 const a=e.target.closest(targetSelector);
 if(a?.matches(':focus-visible'))show(a);else if(anchor&&a!==anchor)hide();
});
document.addEventListener('pointerdown',e=>{
 previous=anchor;touch=e.pointerType!=='mouse';
 if(anchor&&!anchor.contains(e.target)&&!floating.contains(e.target))hide()
},true);
document.addEventListener('click',e=>{
 const a=e.target.closest(targetSelector);
 if(!a||e.ctrlKey||e.metaKey||e.shiftKey)return;
 if(touch||a.matches('.rqSpell,span[data-rq-gear]')){
  if(previous===a&&anchor===a&&a.tagName==='A'&&touch)return;
  e.preventDefault();show(a)
 }
},true);
document.addEventListener('keydown',e=>{
 touch=false;
 if(e.key==='Escape'&&anchor){e.preventDefault();hide()}
 if((e.key==='Enter'||e.key===' ')&&e.target.matches('span[data-rq-gear]')){e.preventDefault();show(e.target)}
},true);
window.addEventListener('scroll',e=>{if(anchor&&!floating.contains(e.target instanceof Node?e.target:null))hide()},{capture:true,passive:true});
window.addEventListener('resize',hide);
window.addEventListener('pagehide',hide);
document.addEventListener('visibilitychange',()=>{if(document.hidden)hide()});
document.addEventListener('close',hide,true);
document.addEventListener('langchange',()=>{
 hide();document.querySelectorAll('.rqSpell').forEach(b=>{const row=skills.get(b);if(row)b.setAttribute('aria-label',t(row[1],row[2]))});
});
})();

