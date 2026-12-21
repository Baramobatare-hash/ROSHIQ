(()=>{
 const button=document.querySelector('.steamEntry');
 if(!button)return;
 const login=button.getAttribute('href');
 let active=false;
 function paint(){
  const meta=document.querySelector('.metaLink');
  if(meta)meta.href='meta.html?lang='+document.documentElement.lang;
  const en=document.documentElement.lang==='en';
  const long=active?(en?'My account':'Мой кабинет'):(en?'Sign in through Steam':'Войти через Steam');
  button.querySelector('.wideLabel').textContent=long;
  button.querySelector('.shortLabel').textContent=active?(en?'Account':'Кабинет'):(en?'Sign in':'Войти');
  button.href=active?'/account.html?lang='+(en?'en':'ru'):login;
  button.setAttribute('aria-label',long);button.title=long;
 }
 const control=document.querySelector('#member,#signout');
 if(control){
  const sync=()=>{active=!control.hidden;paint()};
  new MutationObserver(sync).observe(control,{attributes:true,attributeFilter:['hidden']});sync();
 }else{
  async function sync(){
   try{
    const r=await fetch('/event-api/summary',{cache:'no-store',signal:AbortSignal.timeout(6000)});
    active=r.ok&&!!(await r.json()).me;
   }catch{active=false}
   paint();
  }
  window.addEventListener('pageshow',sync);
  document.addEventListener('visibilitychange',()=>{if(!document.hidden)sync()});
 }
 document.addEventListener('langchange',paint);paint();
})();
(()=>{
 const back=document.querySelector('.returnLink');
 const key='roshiq.return.';
 function local(raw){
  if(!raw)return null;
  try{
   const url=new URL(raw,location.href);
   if(url.origin!==location.origin||!/^\/(?:(?:index|account|contest|help|transparency|meta|player|compare)\.html|(?:app|matches|party|patches|heroes|items)\/(?:index\.html|[a-z0-9-]+\/)?)?$/.test(url.pathname))return null;
   url.searchParams.delete('login');url.searchParams.delete('reason');
   return url;
  }catch{return null}
 }
 const here=local(location.href);
 if(!here)return;
 const page=url=>url.pathname.replace(/index\.html$/,'');
 function remember(target){
  if(!target||page(target)===page(here))return;
  try{sessionStorage.setItem(key+page(target),local(location.href).href)}catch{}
 }
 document.addEventListener('click',e=>{
  const link=e.target.closest('a[href]');
  if(!link||e.defaultPrevented||link===back||link.target==='_blank'||e.ctrlKey||e.metaKey||e.shiftKey)return;
  const dest=new URL(link.href);
  if(dest.origin!==location.origin)return;
  if(dest.pathname==='/event-api/login'){
   remember(local(dest.searchParams.get('next')==='account'?'/account.html':'/contest.html'));
  }else remember(local(dest.href));
 },true);
 if(!back)return;
 let prev;
 try{prev=local(sessionStorage.getItem(key+page(here)));sessionStorage.removeItem(key+page(here))}catch{}
 prev=prev||local(history.state?.roshiqPrev)||local(document.referrer);
 if(prev&&page(prev)!==page(here)){
  back.href=prev.href;
  history.replaceState({...history.state,roshiqPrev:prev.href},'');
 }
 back.addEventListener('click',e=>{
  if(e.ctrlKey||e.metaKey||e.shiftKey||e.altKey||e.button!==0)return;
  e.preventDefault();
  const nav=window.navigation;
  const last=nav?.entries?.().find(entry=>entry.index===nav.currentEntry.index-1);
  if(last?.url===back.href)history.back();else location.replace(back.href);
 });
})();
