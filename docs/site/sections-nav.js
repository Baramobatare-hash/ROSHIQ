(()=>{
 const nav=document.getElementById('rqNav');
 if(!nav)return;
 const menu=nav.querySelector('.rqToggle'),links=nav.querySelector('#navLinks'),download=nav.querySelector('.winNav');
 function align(){nav.style.setProperty('--menu-left',menu.offsetLeft+'px')}
 align();
 new ResizeObserver(align).observe(nav.querySelector('.rqBrand'));
 window.addEventListener('resize',align);
 function sync(){
  const lang=document.documentElement.lang,en=lang==='en';
  nav.setAttribute('aria-label',en?'Main menu':'Главное меню');
  nav.querySelector('.rqBrand').setAttribute('aria-label',en?'ROSHIQ home':'ROSHIQ — на главную');
  nav.querySelector('.rqBrand').href='/?lang='+lang;
  nav.querySelector('.helpTop').href='/help.html?lang='+lang;
  download.title=en?'Download for Windows':'Скачать для Windows';
  if(menu.id==='webMenu')links.querySelector('a').setAttribute('aria-current','page');
 }
 sync();document.addEventListener('langchange',sync);
 if(menu.id==='webMenu'){
  const close=()=>{links.classList.remove('open');menu.setAttribute('aria-expanded','false')};
  links.addEventListener('click',close);
  document.addEventListener('focusin',e=>{if(!menu.contains(e.target)&&!links.contains(e.target))close()});
 }
 if(!document.querySelector('#dlMeta,#rel,#dlCount,[data-vt]')){
  fetch('/site/release.json',{cache:'no-cache'}).then(r=>r.ok?r.json():null).then(data=>{
   if(!data?.setup)return;
   const url=new URL(data.setup);
   if(url.origin==='https://github.com'&&url.pathname.startsWith('/Baramobatare-hash/ROSHIQ/releases/download/')){
    download.href=url.href;download.setAttribute('download','');
   }
  }).catch(()=>{});
 }
 const back=document.querySelector('.returnLink');
 if(back){
  const prev=window.navigation?.entries().find(e=>e.index===window.navigation.currentEntry.index-1)?.url||document.referrer;
  if(prev){
   const url=new URL(prev);
   if(url.origin===location.origin&&url.pathname!==location.pathname&&/^\/(?:app\/|heroes\/|items\/|matches\/|party\/|patches\/|(?:meta|compare|player|account|contest|help|transparency)\.html|$)/.test(url.pathname)){
    url.searchParams.delete('login');url.searchParams.delete('reason');back.href=url.href;
   }
  }
 }
})();
