(()=>{
const root=document.documentElement,menu=document.querySelector('#webMenu')||document.querySelector('#menuBtn'),links=document.querySelector('#navLinks');
if(!menu||!links)return;
const hide=()=>{links.classList.remove('open');menu.setAttribute('aria-expanded','false')};
if(menu.id==='webMenu'){
 menu.onclick=()=>menu.setAttribute('aria-expanded',String(links.classList.toggle('open')));
 const lang=document.getElementById('lang');
 if(root.lang==='en'){lang.textContent='RU';lang.setAttribute('aria-label','Переключить на русский');}
 lang.onclick=()=>{const url=new URL(location.href),l=root.lang==='en'?'ru':'en';url.searchParams.set('lang',l);try{localStorage.setItem('roshiq-site-lang',l)}catch{}location.assign(url)};
}
document.getElementById('lang').addEventListener('click',hide);
document.addEventListener('click',e=>{if(!links.contains(e.target)&&!menu.contains(e.target))hide()});
document.addEventListener('keydown',e=>{if(e.key==='Escape'&&links.classList.contains('open')){hide();menu.focus()}});
function sync(){
 document.querySelectorAll('#navLinks a,.webCross a,.reviewNav .brand').forEach(a=>{let u=new URL(a.href);u.searchParams.set('lang',root.lang);a.href=u.pathname+u.search+u.hash});
 const f=document.querySelector('#pquick');if(f){let l=f.querySelector('[name=lang]');if(!l){l=document.createElement('input');l.name='lang';l.type='hidden';f.append(l)}l.value=root.lang}
}
const title=document.querySelector('title'),ruTitle=document.title;
function tab(){
 if(!title||title.dataset.en||/^\/player\.html/.test(location.pathname)&&/[?&]id=/.test(location.search))return;
 const h=document.querySelector('main h1');
 document.title=root.lang==='en'&&h?.textContent.trim()?h.textContent.trim()+(/dota/i.test(h.textContent)?'':' · Dota 2')+' · ROSHIQ':ruTitle
}
document.addEventListener('langchange',()=>{sync();tab()});sync();tab();
})();