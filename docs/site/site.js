// ROSHIQ site 0.41 — общий скрипт главной и «Помощи».
(function(){
'use strict';
var REPO='Baramobatare-hash/ROSHIQ';
var root=document.documentElement;
window.siteLang='ru';
// Старые ссылки на разделы, переехавшие в «Помощь»
var moved={'#start':'#start','#help':'#fix','#faq':'#faq','#questions':'#faq'};
if(moved[location.hash]&&!document.getElementById(location.hash.slice(1)))location.replace('help.html'+moved[location.hash]);

// --- Метрика: цели по кликам; на локальной копии пишем в консоль ---
var production=(location.hostname==='baramobatare-hash.github.io'||location.hostname==='roshiq.ru'||location.hostname==='www.roshiq.ru');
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

// --- Язык ---
// Порядок: ?lang=en|ru в адресе → выбор, сохранённый на этом устройстве → язык браузера
// (русский для русского и соседних языков, английский для остальных) → русский.
// Поисковым роботам язык браузера не подставляем: русская страница остаётся русской, английская — по ?lang=en.
var langBtn=document.getElementById('lang');
var RU_LANGS=/^(ru|uk|be|kk|ky|tg|uz|tk|hy|az|ka|mn)\b/i;
var BOT=/bot|crawl|spider|slurp|yandex|google|bing|lighthouse|headless/i.test(navigator.userAgent||'');
var SITE='https://roshiq.ru/';
function storedLang(){try{return localStorage.getItem('roshiq-site-lang')}catch(_){return null}}
function browserLang(){
  if(BOT)return null;
  var ls=(navigator.languages&&navigator.languages.length?navigator.languages:[navigator.language||'']);
  for(var i=0;i<ls.length;i++){if(RU_LANGS.test(ls[i]))return 'ru'}
  return ls[0]?'en':null;
}
function saveRussian(){return urlLang==='ru'||window.siteLang==='ru'&&browserLang()==='en'}
function withLang(href,l){
  // внутренние ссылки сайта несут язык дальше: help.html?lang=en, ./?lang=en
  var hash='',i=href.indexOf('#');if(i>=0){hash=href.slice(i);href=href.slice(0,i)}
  href=href.replace(/([?&])lang=(en|ru)&?/,'$1').replace(/[?&]$/,'');
  if(l==='en'||saveRussian())href+=(href.indexOf('?')>=0?'&':'?')+'lang='+l;
  return href+hash;
}
function applyLang(l,save){
  window.siteLang=l;root.lang=l;
  document.querySelectorAll('[data-en]').forEach(function(el){
    if(el.tagName==='META'){
      if(el.dataset.ru===undefined)el.dataset.ru=el.getAttribute('content');
      el.setAttribute('content',l==='en'?el.dataset.en:el.dataset.ru);return;
    }
    if(el.dataset.ru===undefined)el.dataset.ru=el.innerHTML;
    el.innerHTML=l==='en'?el.dataset.en:el.dataset.ru;
  });
  if(langBtn){langBtn.textContent=l==='en'?'RU':'EN';langBtn.setAttribute('aria-label',l==='en'?'Переключить на русский':'Switch to English')}
  document.querySelectorAll('a[href]').forEach(function(a){
    var h=a.getAttribute('href');
    if(/^(\.\/|index\.html|help\.html|transparency\.html|contest\.html|app\/|\.\.\/)/.test(h)||h==='./')a.setAttribute('href',withLang(h,l));
  });
  var og=document.querySelector('meta[property="og:locale"]');if(og)og.setAttribute('content',l==='en'?'en_US':'ru_RU');
  var can=document.querySelector('link[rel="canonical"]');
  if(can){if(can.dataset.ru===undefined)can.dataset.ru=can.getAttribute('href');can.setAttribute('href',l==='en'?withLang(can.dataset.ru,'en'):can.dataset.ru)}
  if(save){
    try{localStorage.setItem('roshiq-site-lang',l)}catch(_){}
    try{history.replaceState(null,'',withLang(location.pathname+location.search+location.hash,l))}catch(_){}
  }
  document.dispatchEvent(new CustomEvent('langchange',{detail:l}));
}
if(langBtn)langBtn.addEventListener('click',function(){applyLang(window.siteLang==='en'?'ru':'en',true)});
var urlLang=(location.search.match(/[?&]lang=(en|ru)\b/)||[])[1];
var startLang=urlLang||storedLang()||browserLang()||'ru';
// применяется в конце скрипта — когда созданы все элементы с data-en (например, кнопки фона)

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
  var lsrc='/site/logo-'+(a==='crimson'?'red':a==='azure'?'blue':a==='lime'?'green':a)+'.png';document.querySelectorAll('img.lg').forEach(function(i){i.src=lsrc});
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
    meta.dataset.ru='Windows 10 и 11 · Версия '+r.v+' · '+r.mb+' МБ · Без прав администратора';
    meta.dataset.en='Windows 10 and 11 · Version '+r.v+' · '+r.mb+' MB · No admin rights needed';
    meta.innerHTML=window.siteLang==='en'?meta.dataset.en:meta.dataset.ru;
  }
}
var cached=null;try{cached=JSON.parse(localStorage.getItem('roshiq-site-rel')||'null')}catch(_){}
if(cached && Date.now()-cached.savedAt < 86400000)relApply(cached);
var relList=document.getElementById('rel'),dlCount=document.getElementById('dlCount');
var vtLinks=document.querySelectorAll('a[data-vt]');
// d: {v, setup, portable, mb, vt, downloads, dates:{версия: дата}, changes?, changesEn?}
function relUse(d){
  if(!d||!d.setup)return;
  var r={savedAt:Date.now(),setup:d.setup,portable:d.portable||null,mb:d.mb,v:d.v};
  relApply(r);try{localStorage.setItem('roshiq-site-rel',JSON.stringify(r))}catch(_){}
  if(dlCount&&d.downloads>0){var n=d.downloads;dlCount.dataset.ru=n.toLocaleString('ru-RU')+' скачиваний с GitHub, включая обновления';dlCount.dataset.en=n.toLocaleString('en-US')+' downloads from GitHub, including updates';
    dlCount.innerHTML=window.siteLang==='en'?dlCount.dataset.en:dlCount.dataset.ru}
  if(d.vt)vtLinks.forEach(function(l){l.href=d.vt;l.hidden=false});
  window.__roshiqDates=d.dates||{};
  if(d.changes&&d.changes.length){changes=d.changes;changesEn=d.changesEn||{}}else changelogFromGitHub();
  fillChangelog();
}
// запасной путь: напрямую у GitHub (у многих из России он отвечает 403, поэтому сначала свой сервер)
function relFromGitHub(){
  fetch('https://api.github.com/repos/'+REPO+'/releases?per_page=100').then(function(r){return r.ok?r.json():null}).then(function(list){
    if(!Array.isArray(list)||!list.length){changelogFromGitHub();return}
    var latest=list.find(function(x){return !x.prerelease&&!x.draft})||list[0],as=latest.assets||[];
    var setup=as.find(function(x){return /^Roshiq-Setup-.*\.exe$/i.test(x.name)}),port=as.find(function(x){return /^Roshiq-Portable-.*\.zip$/i.test(x.name)});
    if(!setup){changelogFromGitHub();return}
    var n=0,dates={};list.forEach(function(x){dates[(x.tag_name||'').replace(/^v/i,'')]=x.published_at;(x.assets||[]).forEach(function(a){if(/\.(exe|zip)$/i.test(a.name))n+=a.download_count||0})});
    var vt=(latest.body||'').match(/https:\/\/www\.virustotal\.com\/gui\/file\/[0-9a-f]{64}/i);
    relUse({v:(latest.tag_name||'').replace(/^v/i,''),setup:setup.browser_download_url,portable:port?port.browser_download_url:null,mb:Math.round(setup.size/1048576),vt:vt?vt[0]:null,downloads:n,dates:dates});
  }).catch(changelogFromGitHub);
}
if(meta||relList||dlCount||vtLinks.length){
  fetch('/site/release.json',{cache:'no-cache'}).then(function(r){if(!r.ok)throw 0;return r.json()}).then(function(d){if(!d||!d.setup)throw 0;relUse(d)}).catch(relFromGitHub);
}

// --- «Что нового»: заголовки последних версий из CHANGELOG.md (по-английски — первая фраза из whatsnew.txt),
// даты — из релизов ---
var changes=null,changesEn={};
function firstSentence(s){var m=s.match(/^.*?[.!?](\s|$)/);return (m?m[0]:s).trim()}
function fillChangelog(){
  if(!relList||!changes)return;
  var en=window.siteLang==='en';
  var dates=window.__roshiqDates||{};
  var html=changes.slice(0,4).map(function(c){
    var d=dates[c.v]?new Date(dates[c.v]):null;
    var ds=d?d.toLocaleDateString(en?'en-GB':'ru-RU',{day:'numeric',month:'long',year:'numeric'}):'';
    var title=en&&changesEn[c.v]?firstSentence(changesEn[c.v]):c.t;
    return '<li><b>'+c.v+'</b>'+(ds?'<time datetime="'+dates[c.v]+'">'+ds+'</time>':'')+'<span>'+title.replace(/</g,'&lt;')+'</span></li>';
  }).join('');
  relList.innerHTML=html;
}
document.addEventListener('langchange',fillChangelog);
var changelogAsked=false;
function changelogFromGitHub(){
  if(!relList||changelogAsked)return;changelogAsked=true;
  fetch('https://raw.githubusercontent.com/'+REPO+'/main/src/Roshiq.App/Assets/whatsnew.txt').then(function(r){return r.ok?r.text():''}).then(function(txt){
    txt.split(/\r?\n/).forEach(function(line){var p=line.split('|');if(p.length>=3&&/^\d/.test(p[0]))changesEn[p[0]]=p[2]});
    fillChangelog();
  }).catch(function(){});
  fetch('https://raw.githubusercontent.com/'+REPO+'/main/CHANGELOG.md').then(function(r){return r.ok?r.text():''}).then(function(md){
    var out=[],re=/^##\s+Версия\s+([\d.]+)\s+—\s+(.+)$/gm,m;
    while((m=re.exec(md))&&out.length<4){var t=m[2].trim();out.push({v:m[1],t:t.charAt(0).toUpperCase()+t.slice(1)})}
    if(out.length){changes=out;fillChangelog()}
  }).catch(function(){});
}
if(menuBtn){
  document.addEventListener('click',function(e){if(!menuBtn.contains(e.target)&&!links.contains(e.target))menu(false)});
  document.addEventListener('focusin',function(e){if(!menuBtn.contains(e.target)&&!links.contains(e.target))menu(false)});
  matchMedia('(max-width: 960px)').addEventListener('change',function(){menu(false)});
}
var quick=document.getElementById('quick');
if(quick){
  var input=quick.elements.match,err=document.getElementById('matchError');
  function translateInput(){input.placeholder=window.siteLang==='en'?'Match ID or link':'ID матча или ссылка'}
  document.addEventListener('langchange',translateInput);
  input.addEventListener('input',function(){err.hidden=true;input.removeAttribute('aria-invalid')});
  quick.addEventListener('submit',function(e){
    e.preventDefault();
    var value=input.value.trim(),match=value.match(/^(?:.*?match(?:es)?\/)?(\d{6,19})(?:[/?#].*)?$/i);
    if(!match){err.hidden=false;input.setAttribute('aria-invalid','true');input.focus();return}
    trackGoal('webapp',{place:'coach',language:window.siteLang});
    location.assign((location.protocol==='file:'?'app/index.html':'app/')+'?match='+match[1]+'&lang='+window.siteLang);
  });
}
if(location.protocol==='file:')document.querySelectorAll('a[href^="app/"]').forEach(a=>a.href=a.getAttribute('href').replace('app/','app/index.html'));
applyLang(startLang,false);
})();

// --- Меню: подсвечиваем текущий раздел (одинаковое меню на всех страницах, включая страницы героев и матчей)
(function(){
  function mark(){
    var p=location.pathname.replace(/index\.html$/,''),d=location.hash==='#draft';
    document.querySelectorAll('#navLinks a').forEach(function(a){
      var u;try{u=new URL(a.getAttribute('href'),location.href)}catch(_){return}
      var on=u.pathname==='/meta.html'?(p==='/meta.html'&&(u.hash==='#draft')===d):((u.pathname==='/heroes/'||u.pathname==='/items/')?p.indexOf(u.pathname)===0:u.pathname===p);
      if(on)a.setAttribute('aria-current','page');else a.removeAttribute('aria-current');
    });
  }
  mark();window.addEventListener('hashchange',mark);
})();
