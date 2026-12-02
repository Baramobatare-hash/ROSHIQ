// ROSHIQ site 0.40 — общий скрипт главной и «Помощи».
(function(){
'use strict';
var REPO='Baramobatare-hash/ROSHIQ';
var root=document.documentElement;
window.siteLang='ru';
// Старые ссылки на разделы, переехавшие в «Помощь»
var moved={'#start':'#start','#help':'#fix','#faq':'#faq','#questions':'#faq'};
if(moved[location.hash]&&!document.getElementById(location.hash.slice(1)))location.replace('help.html'+moved[location.hash]);

// --- Метрика: цели по кликам; на локальной копии пишем в консоль ---
var production=location.hostname==='baramobatare-hash.github.io';
function trackGoal(goal,params){
  params=params||{};
  if(!production){console.debug('[ROSHIQ goal] '+JSON.stringify(Object.assign({goal:goal},params)));return}
  try{if(window.ym)window.ym(114137127,'reachGoal',goal,params)}catch(_){}
}
document.addEventListener('click',function(e){
  var a=e.target.closest('a[data-goal]');if(!a)return;
  var sec=a.closest('section,header,nav,footer');
  trackGoal(a.dataset.goal,{place:sec?(sec.id||sec.className.split(' ')[0]||sec.tagName.toLowerCase()):'page',language:window.siteLang});
});

// --- Язык: русский по умолчанию, английский по кнопке ---
var langBtn=document.getElementById('lang');
function applyLang(l){
  window.siteLang=l;root.lang=l;
  document.querySelectorAll('[data-en]').forEach(function(el){
    if(el.dataset.ru===undefined)el.dataset.ru=el.innerHTML;
    el.innerHTML=l==='en'?el.dataset.en:el.dataset.ru;
  });
  if(langBtn){langBtn.textContent=l==='en'?'RU':'EN';langBtn.setAttribute('aria-label',l==='en'?'Переключить на русский':'Switch to English')}
  document.dispatchEvent(new CustomEvent('langchange',{detail:l}));
}
if(langBtn)langBtn.addEventListener('click',function(){applyLang(window.siteLang==='en'?'ru':'en')});
if(/[?&]lang=en\b/.test(location.search))applyLang('en');

// --- Мобильное меню ---
var menuBtn=document.getElementById('menuBtn'),links=document.getElementById('navLinks');
function menu(open){if(!menuBtn)return;menuBtn.setAttribute('aria-expanded',open);links.classList.toggle('open',open)}
if(menuBtn){
  menuBtn.addEventListener('click',function(){menu(menuBtn.getAttribute('aria-expanded')!=='true')});
  links.addEventListener('click',function(e){if(e.target.closest('a'))menu(false)});
  document.addEventListener('keydown',function(e){if(e.key==='Escape'&&menuBtn.getAttribute('aria-expanded')==='true'){menu(false);menuBtn.focus()}});
}

// --- Тема: те же акценты и фоны, что в программе ---
var ACC=[['orange','#FF8A3D'],['lime','#B5FF4D'],['crimson','#FF4D5E'],['violet','#A78BFF'],['azure','#4DB8FF'],['teal','#3DF5D0'],['gold','#FFC93D']];
var BG=[['','Тёплый','Warm'],['deep','Глубокий','Deep'],['black','Чёрный','Black']];
var tpBtn=document.getElementById('tpBtn'),tpp=document.getElementById('tpp');
function save(k,v){try{v?localStorage.setItem(k,v):localStorage.removeItem(k)}catch(_){}}
function mark(){
  var a=root.dataset.acc||'orange',g=root.dataset.bg||'';
  var lsrc='site/logo-'+(a==='crimson'?'red':a==='azure'?'blue':a==='lime'?'green':a)+'.png';document.querySelectorAll('img.lg').forEach(function(i){i.src=lsrc});
  document.querySelectorAll('#tpAcc button').forEach(function(b){b.setAttribute('aria-pressed',b.dataset.v===a)});
  document.querySelectorAll('#tpBg button').forEach(function(b){b.setAttribute('aria-pressed',b.dataset.v===g)});
}
if(tpBtn){
  var accBox=document.getElementById('tpAcc'),bgBox=document.getElementById('tpBg');
  ACC.forEach(function(x){var b=document.createElement('button');b.type='button';b.dataset.v=x[0];b.style.background=x[1];b.setAttribute('aria-label',x[0]);
    b.addEventListener('click',function(){root.dataset.acc=x[0];save('roshiq-site-acc',x[0]);mark()});accBox.appendChild(b)});
  BG.forEach(function(x){var b=document.createElement('button');b.type='button';b.className='bgb';b.dataset.v=x[0];b.textContent=x[1];b.dataset.en=x[2];
    b.addEventListener('click',function(){if(x[0])root.dataset.bg=x[0];else delete root.dataset.bg;save('roshiq-site-bg',x[0]);mark()});bgBox.appendChild(b)});
  mark();
  tpBtn.addEventListener('click',function(){var o=tpp.hidden;tpp.hidden=!o;tpBtn.setAttribute('aria-expanded',o)});
  document.addEventListener('click',function(e){if(!tpp.hidden&&!e.target.closest('.tp')){tpp.hidden=true;tpBtn.setAttribute('aria-expanded','false')}});
  document.addEventListener('keydown',function(e){if(e.key==='Escape'&&!tpp.hidden){tpp.hidden=true;tpBtn.setAttribute('aria-expanded','false');tpBtn.focus()}});
}

// --- Релиз: прямые ссылки на файлы, версия и размер — с GitHub, руками не правим ---
var meta=document.getElementById('dlMeta');
function relApply(r){
  if(!r||!r.setup)return;
  document.querySelectorAll('a[data-goal="download"]').forEach(function(l){l.href=r.setup;l.setAttribute('download','')});
  if(r.portable)document.querySelectorAll('a[data-portable]').forEach(function(l){l.href=r.portable;l.setAttribute('download','')});
  if(meta){
    meta.dataset.ru='Windows 10 и 11, версия '+r.v+', '+r.mb+' МБ. Бесплатно, права администратора не нужны.';
    meta.dataset.en='Windows 10 and 11, version '+r.v+', '+r.mb+' MB. Free, no admin rights needed.';
    meta.innerHTML=window.siteLang==='en'?meta.dataset.en:meta.dataset.ru;
  }
}
var cached=null;try{cached=JSON.parse(localStorage.getItem('roshiq-site-rel')||'null')}catch(_){}
relApply(cached);
var relList=document.getElementById('rel'),dlCount=document.getElementById('dlCount');
if(meta||relList||dlCount){
  fetch('https://api.github.com/repos/'+REPO+'/releases?per_page=100').then(function(r){return r.ok?r.json():null}).then(function(list){
    if(!Array.isArray(list)||!list.length)return;
    var latest=list.find(function(x){return !x.prerelease&&!x.draft})||list[0];
    var as=latest.assets||[];
    var setup=as.find(function(x){return /^Roshiq-Setup-.*\.exe$/i.test(x.name)}),port=as.find(function(x){return /^Roshiq-Portable-.*\.zip$/i.test(x.name)});
    if(setup){var r={setup:setup.browser_download_url,portable:port?port.browser_download_url:null,mb:Math.round(setup.size/1048576),v:(latest.tag_name||'').replace(/^v/i,'')};
      relApply(r);try{localStorage.setItem('roshiq-site-rel',JSON.stringify(r))}catch(_){}}
    if(dlCount){
      var n=0;list.forEach(function(x){(x.assets||[]).forEach(function(a){if(/\.(exe|zip)$/i.test(a.name))n+=a.download_count||0})});
      if(n>0){var f=n.toLocaleString('ru-RU');dlCount.dataset.ru=f+' скачиваний с GitHub, включая обновления';dlCount.dataset.en=n.toLocaleString('en-US')+' downloads from GitHub, including updates';
        dlCount.innerHTML=window.siteLang==='en'?dlCount.dataset.en:dlCount.dataset.ru}
    }
    window.__roshiqReleases=list;fillChangelog();
  }).catch(function(){});
}

// --- «Что нового»: заголовки последних версий из CHANGELOG.md, даты — из релизов ---
var changes=null;
function fillChangelog(){
  if(!relList||!changes)return;
  var dates={};(window.__roshiqReleases||[]).forEach(function(x){dates[(x.tag_name||'').replace(/^v/i,'')]=x.published_at});
  var html=changes.slice(0,4).map(function(c){
    var d=dates[c.v]?new Date(dates[c.v]):null;
    var ds=d?d.toLocaleDateString('ru-RU',{day:'numeric',month:'long',year:'numeric'}):'';
    return '<li><b>'+c.v+'</b>'+(ds?'<time datetime="'+dates[c.v]+'">'+ds+'</time>':'')+'<span>'+c.t.replace(/</g,'&lt;')+'</span></li>';
  }).join('');
  relList.innerHTML=html;
}
if(relList){
  fetch('https://raw.githubusercontent.com/'+REPO+'/main/CHANGELOG.md').then(function(r){return r.ok?r.text():''}).then(function(md){
    var out=[],re=/^##\s+Версия\s+([\d.]+)\s+—\s+(.+)$/gm,m;
    while((m=re.exec(md))&&out.length<4){var t=m[2].trim();out.push({v:m[1],t:t.charAt(0).toUpperCase()+t.slice(1)})}
    if(out.length){changes=out;fillChangelog()}
  }).catch(function(){});
}
})();
