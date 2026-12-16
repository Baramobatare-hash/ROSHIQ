// ROSHIQ site — демонстрация подсказок: условный матч 0:00–45:00 за ~40 секунд.
(function(){
'use strict';
var screen=document.getElementById('screen');if(!screen)return;
var END=45*60, SPEED=68; // игровых секунд в реальную секунду
var EV=[
  {t:30,  ru:['Тяжёлая линия','Против этого героя линию чаще проигрывают. Играйте от вышки.'],en:['Tough lane','This lane is lost more often than won. Play near your tower.']},
  {t:252, ru:['Нет ТП в инвентаре','Ни в рюкзаке, ни на складе. Купите, пока не ушли на линию.'],en:['No TP in your inventory','Not in your bag or stash. Buy one before you head out.']},
  {t:600, ru:['Отстаёте на 8 добиваний','От своих же игр на этой роли, не от про-игроков.'],en:['8 last hits behind','Behind your own games on this role, not the pros.']},
  {t:1445,ru:['Драка выиграна','Союзники живы, а Рошан доступен. Можно идти всей командой.'],en:['Fight won','Allies are alive and Roshan is up. You can take it together.']},
  {t:1900,ru:['Не хватает 420 на выкуп','Есть время дофармить, пока команда не пошла драться.'],en:['420 short of buyback','You still have time to farm before the next fight.']},
];
var ITEMS=[[0,'Power Treads',1400],[540,'Maelstrom',2700],[1080,'Black King Bar',4050],[1800,'Daedalus',5150],[2400,'Satanic',5050]];
var NEXT=[[0,'Руны силы 6:00','Power runes 6:00'],[400,'Руна мудрости 7:00','Wisdom rune 7:00'],[460,'Ночь 10:00','Night 10:00'],[640,'Лотосы 12:00','Lotuses 12:00'],[800,'Рошан доступен','Roshan is up'],[1500,'Нейтралки 3 уровня','Tier 3 neutrals']];
var $=function(id){return document.getElementById(id)};
var clock=$('clock'),hint=$('hint'),hT=$('hintT'),hH=$('hintH'),hP=$('hintP'),done=$('done'),play=$('play'),icon=$('playIcon'),track=$('track'),fill=$('trackFill');
var wgItem=$('wgItem'),wgLbl=$('wgItemLbl'),wgBar=$('wgBar'),wgNext=$('wgNext');
var reduce=window.matchMedia&&matchMedia('(prefers-reduced-motion: reduce)').matches;
var frame=0;
var t=0,running=false,last=null,shown=-1,visible=false;

function fmt(s){s=Math.floor(s);return Math.floor(s/60)+':'+('0'+s%60).slice(-2)}
function lang(){return window.siteLang==='en'?'en':'ru'}

// точки событий на шкале
EV.forEach(function(e,i){
  var b=document.createElement('button');b.type='button';b.className='ev';b.style.left=(e.t/END*100)+'%';
  b.setAttribute('aria-label',fmt(e.t)+' — '+e.ru[0]);
  b.addEventListener('click',function(ev){ev.stopPropagation();seek(e.t+0.5);setRun(false)});
  track.appendChild(b);e.dot=b;
});
track.addEventListener('click',function(e){var r=track.getBoundingClientRect();seek((e.clientX-r.left)/r.width*END);setRun(false)});

function setRun(v){cancelAnimationFrame(frame);running=v;last=null;icon.setAttribute('d',v?'M4 3h3v10H4zM9 3h3v10H9z':'M4 2.5v11l9.5-5.5z');
  play.setAttribute('aria-label',v?(lang()==='en'?'Pause':'Пауза'):(lang()==='en'?'Play':'Запустить'));if(v)frame=requestAnimationFrame(tick)}
play.addEventListener('click',function(){if(t>=END)seek(0);setRun(!running)});

function current(){var k=-1;for(var i=0;i<EV.length;i++)if(t>=EV[i].t&&t<END)k=i;return k}
function render(){
  clock.textContent=fmt(Math.min(t,END));
  fill.style.width=(t/END*100)+'%';
  var k=current();
  EV.forEach(function(e){e.dot.classList.toggle('on',t>=e.t);e.dot.classList.toggle('current',EV[k]===e)});
  // виджет: золото до предмета
  var it=ITEMS[0];ITEMS.forEach(function(x){if(t>=x[0])it=x});
  var p=Math.min(1,(t-it[0])/600),left=Math.max(0,Math.round(it[2]*(1-p)/10)*10);
  wgLbl.textContent=(lang()==='en'?'To ':'До ')+it[1];wgItem.textContent=left.toLocaleString('ru-RU');wgBar.style.width=(8+p*92)+'%';
  var n=NEXT[0];NEXT.forEach(function(x){if(t>=x[0])n=x});wgNext.textContent=lang()==='en'?n[2]:n[1];
  // карточка-подсказка
  if(k!==shown){shown=k;
    if(k<0){hint.classList.add('off');visible=false}
    else{var e=EV[k],tx=e[lang()];hT.textContent=fmt(e.t);hH.textContent=tx[0];hP.textContent=tx[1];hint.classList.remove('off');visible=true}
  }
  done.hidden=t<END;
}
function seek(s){paused=false;t=Math.max(0,Math.min(END,s));shown=-2;render()}
function tick(now){
  if(!running)return;
  if(last!==null)t+=(now-last)/1000*SPEED;
  last=now;
  if(t>=END){t=END;render();setRun(false);setTimeout(function(){if(!running&&t>=END&&!document.hidden&&!reduce&&!paused){seek(0);setRun(true)}},4500);return}
  render();frame=requestAnimationFrame(tick);
}
function step(direction){
  var next=direction>0 ? EV.find(e=>e.t>t+1)||EV[0] : EV.slice().reverse().find(e=>e.t<t-1)||EV[EV.length-1];
  paused=false;setRun(false);seek(next.t);
}
$('prevHint').onclick=()=>step(-1);
$('nextHint').onclick=()=>step(1);
function labels(){
  var en=lang()==='en';
  $('prevHint').setAttribute('aria-label',en?'Previous tip':'Предыдущая подсказка');
  $('nextHint').setAttribute('aria-label',en?'Next tip':'Следующая подсказка');
  EV.forEach(e=>{e.dot.title=fmt(e.t)+' — '+e[lang()][0];e.dot.setAttribute('aria-label',e.dot.title)});
}
labels();document.addEventListener('langchange',labels);
// пауза, когда демо не видно
var paused=false;
if('IntersectionObserver' in window){new IntersectionObserver(function(es){es.forEach(function(e){
  if(!e.isIntersecting&&running){paused=true;setRun(false)}
  else if(e.isIntersecting&&paused){paused=false;setRun(true)}
})},{threshold:.2}).observe(screen)}
document.addEventListener('langchange',function(){shown=-2;render();play.setAttribute('aria-label',running?(lang()==='en'?'Pause':'Пауза'):(lang()==='en'?'Play':'Запустить'))});
if(reduce){seek(EV[1].t+1);setRun(false)}else{seek(EV[0].t);setRun(true)}
})();
