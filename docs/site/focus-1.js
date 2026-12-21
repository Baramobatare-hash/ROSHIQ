(()=>{
 const q=s=>document.querySelector(s), lang=()=>document.documentElement.lang==='en';
 const tabs=[...document.querySelectorAll('.searchModes button')];
 function activate(tab,focus){
   for(const t of tabs){
     const panel=document.getElementById(t.getAttribute('aria-controls'));
     t.setAttribute('aria-pressed',String(t===tab));panel.hidden=t!==tab;
     if(focus&&t===tab)panel.querySelector('input').focus();
   }
 }
 tabs.forEach(t=>t.onclick=()=>activate(t,true));activate(tabs[0],false);
 const card=q('.scoreboard'),trend=q('#trend'),link=q('.scoretop a'),cache=new Map();
 let current='',timer,controller,values;
 function render(){
   const en=lang(),a=values;
   if(!a){trend.textContent=a===null?(en?'No gold history for this match':'Для этого матча нет истории золота'):(en?'Loading chart…':'Загрузка графика…');return}
   const w=trend.clientWidth,h=trend.clientHeight;
   if(!w)return;
   const fs=Math.min(16,Math.max(11,Math.round(w/47)));
   const pad=fs*4.6,end=w-fs*1.75;
   const peak=Math.max(1000,...a.map(Math.abs));
   const step=Math.ceil(peak/2000)*1000;
   const mid=(h-fs*1.6)/2,x=i=>pad+i*(end-pad)/(a.length-1),y=v=>mid-v*(mid-fs*.75)/(step*2);
   const pts=a.map((v,i)=>x(i)+','+y(v)).join(' ');
   const title=en?'Radiant gold advantage':'Преимущество Сил Света по золоту';
   let svg='<svg role="img" aria-label="'+title+'" viewBox="0 0 '+w+' '+h+'" font-size="'+fs+'"  fill="#afafb6"><title>'+title+'</title>';
   for(const v of (h>=125?[2,1,0,-1,-2]:[2,0,-2])){
     const py=y(v*step),label=(v*step).toLocaleString('ru-RU');
     svg+='<path d="M'+pad+' '+py+'H'+end+'" stroke="#ffffff" opacity="'+(v?.07:.35)+'"/><text text-anchor="end" x="'+(pad-10)+'" y="'+(py+fs*.35)+'">'+label+'</text>';
   }
   const last=a.length-1,interval=Math.max(1,Math.ceil(last/Math.max(3,Math.floor(w/115))));
   const tick=i=>'<text text-anchor="middle" x="'+x(i)+'" y="'+(h-2)+'">'+i+':00</text>';
   for(let i=0;i<last&&end-x(i)>fs*3.6;i+=interval)svg+=tick(i);
   svg+=tick(last);
   for(const [id,color,top] of [['up','#74e8a1',0],['down','#ff8072',mid]]){
     svg+='<clipPath id="gold-'+id+'"><rect width="'+w+'" height="'+mid+'" y="'+top+'"/></clipPath><g clip-path="url(#gold-'+id+')" fill="'+color+'"><polygon points="'+pad+','+mid+' '+pts+' '+end+','+mid+'" opacity=".14"/><polyline points="'+pts+'" fill="none" stroke="'+color+'" stroke-linejoin="round" stroke-width="2.4"/></g>';
   }
   trend.innerHTML=svg+'</svg>';
 }
 function sync(){
   const img=q('.pick[aria-pressed=true] img');
   if(img){
     q('#portrait').src=img.src;
     const strip=q('.picks'),box=strip.getBoundingClientRect(),rect=img.getBoundingClientRect();
     if(strip.scrollWidth>strip.clientWidth && (rect.left<box.left||rect.right>box.right))
       strip.scrollLeft+=rect.left-box.left-(box.width-rect.width)/2;
   }
   const id=new URL(link.href).searchParams.get('match');
   if(card.hidden||!id||id===current)return;
   clearTimeout(timer);controller?.abort();current=id;
   values=cache.get(id);render();
   if(values)return;
   timer=setTimeout(async()=>{
     const ctl=controller=new AbortController(),stop=setTimeout(()=>ctl.abort(),10000);
     try{
       const res=await fetch('/od/api/matches/'+encodeURIComponent(id),{signal:ctl.signal});
       if(!res.ok)throw Error();
       const m=await res.json(),a=m.radiant_gold_adv;
       if(String(m.match_id)!==id||!Array.isArray(a)||a.length<2||a.length>500||!a.every(Number.isFinite))throw Error();
       cache.set(id,a);if(current===id)values=a;
     }catch{if(current===id)values=null}
     finally{clearTimeout(stop);if(current===id)render()}
   },400);
 }
 function labels(){
   q('.winNav').title=lang()?'Download for Windows':'Скачать для Windows';
   const small=innerWidth<650;
   q('#matchId').placeholder=lang()?(small?'Match ID or link':'Enter a match ID or paste a link'):(small?'ID или ссылка':'Введите ID матча или вставьте ссылку');
   q('.helpTop').href='/help.html?lang='+document.documentElement.lang;
   const u=new URL(q('#pdetail').href);u.searchParams.set('lang',document.documentElement.lang);q('#pdetail').href=u;
   render();
 }
 new MutationObserver(sync).observe(card,{attributes:true,attributeFilter:['aria-pressed','href','hidden'],subtree:true});
 new ResizeObserver(render).observe(trend);
 document.addEventListener('langchange',labels);
 matchMedia('(max-width:649px)').addEventListener('change',labels);
 labels();sync();
})();
