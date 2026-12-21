(()=>{
if('serviceWorker' in navigator)navigator.serviceWorker.register('/sw.js').catch(()=>{});
let promptEvent;
const t=(ru,en)=>document.documentElement.lang==='en'?en:ru;
const apple=/iPhone|iPad|iPod/.test(navigator.userAgent)||navigator.platform==='MacIntel'&&navigator.maxTouchPoints>1;
const standalone=matchMedia('(display-mode: standalone)');
const root=document.createElement('section');root.className='w rqInstall';root.id='install';
root.innerHTML='<img src="/site/rq192.png" width="52" height="52" alt=""><div><b></b><p></p></div><button type="button" aria-expanded="false" aria-controls="rqSteps"></button><p id="rqSteps" hidden></p>';
const target=document.getElementById('windows')||document.querySelector('footer.foot');
if(!target)return;
target.before(root);
const btn=root.querySelector('button'),steps=root.lastElementChild;
function render(){
 root.hidden=standalone.matches||!!navigator.standalone;
 root.querySelector('b').textContent=t('ROSHIQ на телефоне','ROSHIQ on your phone');
 root.querySelector('p').textContent=t('Открывай матчи и кабинет с домашнего экрана.','Open matches and your profile from the home screen.');
 btn.textContent=promptEvent?t('Установить','Install'):steps.hidden?t('Как установить','How to install'):t('Свернуть','Close');
 const ios=t('iPhone и iPad · В Safari нажми «Поделиться» → «На экран Домой» → «Добавить».','iPhone and iPad · In Safari, tap Share → Add to Home Screen → Add.');
 const android=t('Android · В Chrome открой ⋮ → «Добавить на главный экран» → «Установить».','Android · In Chrome, tap ⋮ → Add to Home screen → Install.');
 steps.textContent=(apple?[ios,android]:[android,ios]).join('\n')
}
btn.onclick=async()=>{
 if(!promptEvent){steps.hidden=!steps.hidden;btn.setAttribute('aria-expanded',String(!steps.hidden));render();return}
 const p=promptEvent;promptEvent=null;
 try{await p.prompt();await p.userChoice}catch{steps.hidden=false;btn.setAttribute('aria-expanded','true')}
 render()
};
window.addEventListener('beforeinstallprompt',e=>{e.preventDefault();promptEvent=e;render()});
window.addEventListener('appinstalled',()=>root.hidden=true);
document.addEventListener('langchange',render);render()
})();
