(() => {
  const $ = id => document.getElementById(id);
  const en = () => document.documentElement.lang === 'en';
  const two = n => String(n).padStart(2,'0');
  const end = Date.parse($('countdown').dateTime);
  const start = Date.parse('2026-12-15T15:00:00+03:00');
  let tick;
  function clock() {
    clearTimeout(tick);
    const now = Date.now();
    $('eventBar').hidden = now>=end;
    if (now>=end) return;
    const before=now<start;
    $('eventPhase').textContent=before?(en()?'Starts in':'До старта'):(en()?'Time left':'Осталось');
    const secs = Math.ceil(((before?start:end)-now)/1000);
    $('countdown').textContent = (secs>=86400?Math.floor(secs/86400)+(en()?'d ':' д '):'')+two(Math.floor(secs/3600)%24)+':'+two(Math.floor(secs/60)%60)+':'+two(secs%60);
    if(!document.hidden) tick=setTimeout(clock,1010-now%1000);
  }
  let games=[], position=-1, touched=false, feed;
  const card=document.querySelector('.scoreboard');
  const nav=card.querySelector('.switchMatch');
  const matchLink=card.querySelector('.scoretop a');
  const appPath=location.protocol==='file:'?'app/index.html':'app/';
  function labels(){
    $('nextGame').ariaLabel=en()?'Next match':'Следующий матч';
    $('prevGame').ariaLabel=en()?'Previous match':'Предыдущий матч';
    if(position>=0){
      card.querySelector('.scoretop strong').textContent=en()?'Pro match':'Про-матч';
      matchLink.setAttribute('aria-label',(en()?'Match ':'Матч ')+games[position].id+' ('+(position+1)+'/'+games.length+')');
    }
  }
  function show(index){
    position=(index+games.length)%games.length;
    const m=games[position], path=appPath+'?match='+m.id+'&lang='+(en()?'en':'ru');
    matchLink.href=path;
    matchLink.textContent='#'+m.id+' ↗';
    $('pdetail').href=path;
    const [rad,dire]=card.querySelectorAll('.teams strong');
    rad.textContent=m.r;dire.textContent=m.d;
    card.querySelector('time').textContent=Math.floor(m.duration/60)+':'+two(m.duration%60);
    let best=0;
    m.players.forEach((p,i)=>{
      const button=picks[i],img=button.querySelector('img');
      button.title=img.alt=p.name;
      img.src='site/portraits/'+p.hero+'.png';
      for(const key of ['slot','kda','lh','gpm','dmg'])button.dataset[key]=p[key];
      if(p.dmg>m.players[best].dmg)best=i;
    });
    selectHero(picks[best]);labels();
    try{sessionStorage.setItem('rq-example',String(m.id))}catch{}
  }
  card.addEventListener('pointerdown',()=>{touched=true});
  card.addEventListener('focusin',()=>{touched=true});
  $('prevGame').onclick=()=>show(position<0?games.length-1:position-1);
  $('nextGame').onclick=()=>show(position+1);
  function stats(){
    if(!feed)return;
    const fresh=t=>Number.isFinite(t)&&Math.abs(Date.now()/1000-t)<86400;
    const locale=en()?'en-US':'ru-RU';
    const values=[['buildNo',feed.version,feed.releaseAt],['totalDownloads',feed.downloads,feed.releaseAt],['activeWeek',feed.active,feed.activeAt]];
    const times=[];
    for(const [id,n,t] of values){
      const visible=fresh(t)&&n!=null;
      $(id).parentElement.hidden=!visible;
      if(visible){$(id).textContent=typeof n==='number'?n.toLocaleString(locale):'v'+n;times.push(t)}
    }
    const note=document.querySelector('.refreshNote');
    note.hidden=$('metrics').hidden=!times.length;
    if(times.length) note.textContent=(en()?'Updated ':'Обновлено ')+new Date(Math.min(...times)*1000).toLocaleString(locale,{day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'});
  }
  async function load(){
    if(document.hidden || location.protocol==='file:')return;
    try{
      const r=await fetch('site/pulse/summary.json',{cache:'no-cache'});
      if(!r.ok)return;
      const data=await r.json();
      feed=data;
      if(!games.length&&data.matches?.length>=2){
        games=data.matches;
        let last;
        try{last=sessionStorage.getItem('rq-example')}catch{}
        const startAt=games.findIndex(m=>String(m.id)===last);
        if(!touched)show(startAt<0?Math.floor(Math.random()*games.length):startAt+1);
        nav.hidden=false;
      }
    }catch{}finally{stats()}
  }
  document.addEventListener('langchange',()=>{labels();stats();clock()});
  document.addEventListener('visibilitychange',clock);
  window.addEventListener('pageshow',clock);
  labels();clock();load();
  setInterval(load,900000);
})();
