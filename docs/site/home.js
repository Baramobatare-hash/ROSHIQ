const stageButtons=[...document.querySelectorAll('.stages button')];
function showStage(index){
 stageButtons.forEach((button,i)=>{
   button.setAttribute('aria-pressed',String(index===i));
   document.getElementById(button.getAttribute('aria-controls')).hidden=i!==index;
 });
}
stageButtons.forEach((button,i)=>button.onclick=()=>showStage(i));
function revealDemo(){
 showStage(1);
 requestAnimationFrame(()=>document.getElementById('match').scrollIntoView({block:'center'}));
}
document.querySelector('a[href="#match"]').onclick=()=>showStage(1);
window.addEventListener('hashchange',()=>{if(location.hash==='#match')revealDemo()});
if(location.hash==='#match')revealDemo();else showStage(0);
const zoomBox=document.getElementById('zoom'),full=zoomBox.querySelector('img');
document.querySelectorAll('.shot').forEach(link=>link.onclick=e=>{
 if(e.ctrlKey||e.metaKey||e.shiftKey||!zoomBox.showModal)return;
 e.preventDefault();
 full.src=link.href;
 full.alt=link.closest('.pane').querySelector('h3').textContent;
 zoomBox.querySelector('button').ariaLabel=document.documentElement.lang==='ru'?'Закрыть':'Close';
 zoomBox.showModal();
});
zoomBox.onclick=()=>zoomBox.close();
const picks=[...document.querySelectorAll('.pick')];
function selectHero(button){
  picks.forEach(p=>p.setAttribute('aria-pressed',String(p===button)));
  document.getElementById('pname').textContent=button.title;
  for(const key of ['kda','gpm','lh','dmg']){
    document.getElementById('p'+key).textContent=key==='dmg'?Number(button.dataset[key]).toLocaleString(document.documentElement.lang):button.dataset[key];
  }
  const link=document.getElementById('pdetail'),url=new URL(link.href);
  url.searchParams.set('slot',button.dataset.slot);
  link.href=link.getAttribute('href').split('?')[0]+url.search;
}
picks.forEach(p=>p.onclick=()=>selectHero(p));
document.addEventListener('langchange',()=>selectHero(picks.find(p=>p.getAttribute('aria-pressed')==='true')));
