(()=>{
'use strict';
const num=Number.isFinite, arr=x=>Array.isArray(x)?x:[],time=s=>Math.floor(s/60)+':'+String(Math.floor(s%60)).padStart(2,'0');
const med=a=>{a=a.filter(num).sort((x,y)=>x-y);return a.length?(a[(a.length-1)>>1]+a[a.length>>1])/2:null};
const radiant=p=>p.player_slot<128;
const lh=p=>p.lh_t?.[10];
function role(p,duration,team=[]){
 if(p.is_roaming)return 'support';
 const rate=num(p.last_hits)&&duration>=600?p.last_hits*60/duration:null;
 const wards=(p.obs_placed||0)+(p.sen_placed||0);
 if(wards>=8&&p.obs_placed>=4||wards>=5&&(rate===null||rate<4)||p.obs_placed>=3&&rate!==null&&rate<3)return 'support';
 const lane=team.filter(q=>q!==p&&q.lane&&q.lane===p.lane&&num(lh(q)));
 if(num(lh(p))&&lane.some(q=>lh(q)>=lh(p)+15)&&lh(p)<28)return 'support';
 if(p.lane_role===2&&rate>=3)return 'mid';
 if(rate>=4||lh(p)>=36||lh(p)>=26&&lane.some(q=>lh(q)<lh(p)-14)){
  return ({1:'carry',2:'mid',3:'off'})[p.lane_role]||'core'
 }
 return 'unknown'
}
function review(m,p,history=[],en=false){
 const T=(r,e)=>en?e:r,players=arr(m.players),dur=m.duration,team=players.filter(q=>radiant(q)===radiant(p)),foes=players.filter(q=>radiant(q)!==radiant(p));
 const r=role(p,dur,team),support=r==='support',core=!support&&r!=='unknown',turbo=m.game_mode===23;
 const roleName={support:T('Поддержка','Support'),carry:T('Керри','Carry'),off:T('Кор сложной линии','Offlane core'),mid:T('Мид','Mid'),core:T('Кор','Core'),unknown:T('Роль не определена','Role unclear')}[r];
 const options=[],strengths=[];
 const add=(score,key,title,fact,check,goal)=>options.push({score,key,title,fact,check,goal});
 const plus=(score,text)=>strengths.push({score,text});
 const logs=arr(m.objectives).filter(x=>x&&num(x.time)),us=radiant(p)?2:3;
 function objective(o){
  if(o.type==='CHAT_MESSAGE_ROSHAN_KILL'&&+o.team===us)return T('Рошана','Roshan');
  if(o.type==='building_kill'&&String(o.key).startsWith(us===2?'npc_dota_badguys_':'npc_dota_goodguys_')){
   if(o.key.includes('tower'))return T('башню','a tower');
   if(o.key.includes('rax'))return T('барак','a barracks')
  }
 }
 const taken=logs.filter(objective).sort((a,b)=>a.time-b.time);
 // Teamfight arrays follow slot order, even if the input player list was reordered.
 const slots=[0,1,2,3,4,128,129,130,131,132],idx=slots.indexOf(p.player_slot),side=idx<5?0:5;
 const battles=[],missed=[],unused=[],quiet=[],conversions=[],gaps=[];
 const purchases=arr(p.purchase_log).filter(x=>num(x?.time));
 const bkb=purchases.find(x=>x.key==='black_king_bar');
 const fightLogs=arr(m.teamfights).filter(f=>num(f?.start)&&num(f.end)&&f.start>=0&&f.end>=f.start&&f.end<=dur+10&&Array.isArray(f.players)&&f.players.length===10).sort((a,b)=>a.start-b.start);
 const used=o=>Object.values(o||{}).some(n=>n>0);
 const active=q=>q.damage>0||q.healing>0||q.deaths>0||used(q.ability_uses)||used(q.item_uses);
 for(const f of fightLogs){
  if(idx<0||!slots.every(i=>players.some(q=>q.player_slot===i))||!f.players.every(q=>num(q?.deaths)))continue;
  const a=f.players.slice(side,side+5),b=f.players.slice(5-side,10-side);
  const sum=x=>x.reduce((v,q)=>v+q.deaths,0);
  const self=f.players[idx],loss=sum(a),kills=sum(b);
  if(f.start<480||kills+loss<3)continue;
  const stamp=time(f.start)+'–'+time(f.end);
  const obj=taken.find(o=>o.time>=f.start&&o.time<=f.end+75);
  const fight={stamp,kills,loss,self,obj,start:f.start,end:f.end};
  if(!active(self)){
   if(a.filter(active).length>=3&&loss>kills&&self.damage===0&&self.healing===0&&self.ability_uses&&self.item_uses)missed.push(fight);
   continue
  }
  battles.push(fight);
  if(self.deaths&&bkb&&bkb.time+45<f.start&&self.item_uses&&Object.keys(self.item_uses).length&&!self.item_uses.black_king_bar&&loss>kills)unused.push(fight);
  if(self.deaths&&loss>kills&&self.ability_uses&&!used(self.ability_uses)&&self.damage===0&&self.healing===0)quiet.push(fight);
  if(kills>=loss+2){
   if(obj)conversions.push(fight);
   else if(logs.some(o=>o.type==='building_kill')&&dur>=f.end+75&&f.start>=720)gaps.push(fight)
  }
 }
 const score=f=>f.kills+'–'+f.loss;
 const at=f=>f.stamp+' · '+T('размен ','trade ')+score(f)+'. ';
 if(conversions.length){
  const f=conversions.at(-1);
  plus(96,at(f)+T('К '+time(f.obj.time)+' команда забрала '+objective(f.obj)+'.','Your team took '+objective(f.obj)+' at '+time(f.obj.time)+'.'))
 }
 if(unused.length){
  const f=unused.at(-1);
  add(unused.length>1?99:85,'bkb',T('Окно для BKB','BKB timing'),at(f)+T('Покупка BKB в '+time(bkb.time)+'. В этой драке ты погиб, в журнале нет активации BKB.','BKB purchased at '+time(bkb.time)+'. You died in this fight with no BKB activation logged.'),
   T('В повторе проверь доставку, перезарядку и момент первого контроля. По журналу нельзя установить, была ли BKB доступна.','Check delivery, cooldown and the first disable in the replay. The log cannot establish availability.'),
   T('Перед первым заходом с BKB выбери одно вражеское заклинание, до которого нужно её нажать.','Before your first BKB fight, choose one enemy spell to activate it before.'))
 }
 if(quiet.length){
  const f=quiet.at(-1);
  add(quiet.length>1?97:79,'cast',T('Первое заклинание в драке','First cast in a fight'),at(f)+T('В этом окне есть смерть, но нет урона, лечения или применения способностей.','A death was logged with no damage, healing or ability casts in this window.'),
   T('Отмотай на 10 секунд до начала. Проверь, откуда тебя увидели и успел ли ты применить способность до начала этого отрезка.','Rewind 10 seconds. Check where you were spotted and whether you cast just before this window.'),
   support?T('Перед следующей дракой выбери союзника для прикрытия и займи позицию на дистанции своего заклинания.','Before the next fight, pick an ally to cover and stand within cast range.'):T('Перед следующей инициацией проверь, кто из союзников успеет дать второй контроль.','Before the next initiation check which ally can chain a disable.'))
 }
 if(missed.length){
  const f=missed.at(-1);
  add(missed.length>1?94:66,'join',T('Драка без твоего вклада в журнале','A fight with no logged contribution'),at(f)+T('У трёх или более союзников есть действия. У тебя в этом окне не записаны урон, лечение или применения.','At least three teammates logged activity. You had no damage, healing or uses recorded in this window.'),
   T('Проверь, был ли доступен телепорт и что дала игра на другой части карты. Отсутствие записи не доказывает ошибку.','Check TP availability and what you gained elsewhere. A quiet log alone does not prove a mistake.'),
   T('До следующего выхода команды под башню обозначь пингом, где подключишься или какую линию будешь продавливать.','Before the next tower move, ping where you will join or which lane you will push.'))
 }
 if(gaps.length){
  const f=gaps.at(-1);
  add(gaps.length>1?95:74,'objective',T('Что забрали после драки','Converting a fight'),at(f)+T('За следующие 75 секунд в журнале нет взятой вашей командой башни, барака или Рошана.','No allied tower takedown, barracks or Roshan kill was logged in the next 75 seconds.'),
   T('Посмотри, где была ближайшая волна и сколько здоровья осталось у команды. Если пуш был опасен, проверь возможность забрать обзор.','Check the nearest wave and team HP. If pushing was unsafe, consider vision instead.'),
   support?T('После первой выигранной драки отметь следующую цель и проверь подход к ней вместе с союзником.','After the first won fight, ping the next objective and scout its approach with an ally.'):T('После первой выигранной драки сразу отметь ближайшую волну, с которой можно выйти на башню.','After the first won fight, ping the nearest wave that can reach a tower.'))
 }

 const prev=arr(history).filter(g=>g&&g.start_time<m.start_time&&g.match_id!==m.match_id&&g.duration>=600&&num(m.game_mode)&&g.game_mode===m.game_mode&&!(g.leaver_status>1)).slice(0,100);
 const same=prev.filter(g=>g.hero_id===p.hero_id);
 const validRole=!['unknown','core'].includes(r);
 const similar=validRole?prev.filter(g=>role(g,g.duration)===r):[];
 const baseline=similar.length>=5?similar.slice(0,20):same.filter(g=>!validRole||role(g,g.duration)===r).slice(0,20);
 const personal=baseline.length>=5&&dur>=600;
 let context='';
 if(personal){
  const samples=baseline.map(g=>g.gold_per_min).filter(x=>num(x)&&x>0);
  if(samples.length>=5&&num(p.gold_per_min)&&p.gold_per_min>0){
   const typical=Math.round(med(samples));
   context=T('GPM '+p.gold_per_min+' · твоя медиана '+typical+' за '+samples.length+' игр '+(similar.length>=5?'на этой роли':'на этом герое')+' в том же режиме.','GPM '+p.gold_per_min+' · your median was '+typical+' across '+samples.length+' games '+(similar.length>=5?'in this role':'on this hero')+' in the same mode.');
   if(core&&p.gold_per_min<typical*.82)add(68,'personal',T('Отклонение от твоего темпа','Below your usual pace'),context,
    T('Сравни маршрут после первой башни с удачным матчем. Важно, сколько волн пришлось пропустить между драками.','Compare your route after the first tower with a strong game. Check waves missed between fights.'),
    T('После первой башни спланируй маршрут на две волны с ближайшим безопасным лагерем между ними.','After the first tower, plan two waves with a safe camp between them.'));
   if(core&&p.gold_per_min>typical*1.15)plus(70,context)
  }
 }
 const foe=core&&p.lane&&foes.filter(q=>q.lane===p.lane&&num(lh(q))&&['mid','carry','off','core'].includes(role(q,dur,foes))).sort((a,b)=>lh(b)-lh(a))[0];
 if(foe&&!turbo&&dur>=650&&num(lh(p))){
  const diff=lh(foe)-lh(p),gap=num(p.gold_t?.[10])&&num(foe.gold_t?.[10])?p.gold_t[10]-foe.gold_t[10]:NaN;
  const line=T('К 10:00 добивания на одной линии — '+lh(p)+' у тебя и '+lh(foe)+' у вражеского кора.','At 10:00 you had '+lh(p)+' last hits vs '+lh(foe)+' for the opposing core in your lane.');
  if(diff>=12&&gap<=-400){
   const early=num(p.lh_t?.[5])&&num(foe.lh_t?.[5])&&lh(foe)-foe.lh_t[5]-(lh(p)-p.lh_t[5])>=diff/2;
   add(diff>=22?93:81,'lane',T('Темп на линии','Lane tempo'),line+T(' Разница по накопленному золоту — '+Math.round(gap)+'.',' Gold earned difference: '+Math.round(gap)+'.'),
    early?T('Начни с 05:00. Во второй половине линии возникла как минимум половина разрыва по добиваниям. Проверь отводы и уходы с линии.','Start at 05:00. At least half the last-hit gap opened after that. Check pulls and rotations.'):T('На первых волнах посмотри, сколько крипов ты потерял во время разменов с героем.','Check how many early creeps you missed while trading with the opponent.'),
    T('На первых трёх волнах перед каждой атакой по герою проверяй здоровье дальнего крипа.','For the first three waves, check ranged creep HP before trading.'))
  }
  if(diff<=-10&&gap>=350)plus(82,line)
 }
 if(core&&dur>=1320&&num(p.lh_t?.[20])&&num(lh(p))&&lh(p)>=40&&!turbo){
  const after=p.lh_t[20]-lh(p);
  if(after>=0&&after<lh(p)*.6&&!battles.some(f=>f.start<1200&&f.end>=600))add(78,'rotation',T('Переход с линии','Leaving the lane'),
   T('Добивания за 00:00–10:00 — '+lh(p)+', за 10:00–20:00 — '+after+'.','Last hits from 00:00–10:00: '+lh(p)+', from 10:00–20:00: '+after+'.'),
   T('Проверь, принесли ли перемещения башни или убийства. Падение фарма само по себе не означает плохую игру.','Check whether rotations secured towers or kills before judging the farm slowdown.'),
   T('До первого долгого перехода после линии реши, кто заберёт следующую волну.','Before your first long rotation, arrange who will catch the next wave.'))
 }
 if(support&&dur>=1200&&!turbo&&team.length===5&&team.every(q=>Array.isArray(q.obs_log))){
  const vision=team.flatMap(q=>q.obs_log.map(e=>e.time)).filter(num).sort((a,b)=>a-b);
  const marks=[0,...vision.filter(x=>x>0&&x<dur),dur];
  const gap=marks.slice(1).map((end,i)=>({start:marks[i],end})).filter(g=>g.end-g.start>=480).sort((a,b)=>(b.end-b.start)-(a.end-a.start))[0];
  if(gap&&vision.length){
   const f=battles.find(f=>f.start>gap.start+360&&f.start<gap.end&&f.loss>f.kills);
   add(f?90:63,'vision',T('Подготовка обзора','Setting up vision'),T('С '+time(gap.start)+' до '+time(gap.end)+' между отметками нет новых Observer Ward команды.','No new team Observer Wards logged between '+time(gap.start)+' and '+time(gap.end)+'.')+(f?' '+at(f):''),
    T('Это не доказывает, что карта была тёмной. Проверь на повторе запасы в магазине и обзор у следующей цели.','This does not prove a lack of vision. Check shop stock and sight around the next objective.'),
    T('Перед следующей атакой на башню договорись со вторым саппортом, кто проверит фланг и поставит обзор.','Before the next tower push agree with the other support who will cover the flank and place vision.'))
  }
 }
 const kp=num(p.teamfight_participation)&&p.teamfight_participation>=0&&p.teamfight_participation<=1?Math.round(p.teamfight_participation*100):null;
 const total=radiant(p)?m.radiant_score:m.dire_score;
 if(kp!==null&&total>=12){
  const fact=T('Участие в убийствах команды — '+kp+'% при '+total+' убийствах.','Kill participation: '+kp+'% across '+total+' team kills.');
  if(kp>=70)plus(75,fact);
  if(kp<35&&support)add(64,'link',T('Связка с инициатором','Playing with the initiator'),fact,T('Проверь, где находился инициатор, пока ты ставил обзор или защищал другую линию.','Check the initiator’s position while you warded or covered another lane.'),T('Перед первым смоком выбери, за чьим контролем будешь давать свой.','Before the first smoke, choose which disable to follow up.'))
 }
 const stats=p.benchmarks||{};
 for(const [key,ru,eng] of [['hero_healing_per_min','Лечение в минуту','Healing per minute'],['tower_damage','Урон по строениям','Tower damage'],['hero_damage_per_min','Урон по героям в минуту','Hero damage per minute'],['assists_per_min','Помощь в минуту','Assists per minute']]){
  const x=stats[key];if(!turbo&&x?.raw>0&&x.pct>=.75&&x.pct<=1)plus(Math.round(x.pct*80),T(ru,eng)+' · '+T('выше, чем у '+Math.floor(x.pct*100)+'% в выборке OpenDota на этом герое.','above '+Math.floor(x.pct*100)+'% of OpenDota results for this hero.'))
 }
 const impact=battles.filter(f=>f.kills>f.loss&&f.self.damage>0).sort((a,b)=>b.self.damage-a.self.damage)[0];
 if(impact){
  const fact=at(impact)+T('Твой урон за отрезок — '+impact.self.damage+'.','Your damage in that window: '+impact.self.damage+'.');
  plus(65,fact);
  add(52,'impact',T('Удачное подключение','A strong fight'),fact,
   T('Пересмотри момент первого применения способности. Кто начал драку и сколько времени у тебя было на выбор цели?','Review your first cast. Who initiated and how long did you have to pick a target?'),
   support?T('На следующем выходе заранее назови союзника, за которым дашь второе заклинание.','Before the next move, call which ally you will follow up.'):T('Перед следующей дракой определи одну приоритетную цель и заклинание, которое нужно выждать.','Before the next fight, pick one priority target and one spell to wait out.'))
 }
// Even without a replay, totals let us pose a specific question. They cannot establish a cause.
 if(team.length===5&&num(p.kills)&&num(p.assists)&&total>=12&&dur>=900){
  const involved=p.kills+p.assists,share=Math.round(100*involved/total);
  const involvedFact=T('Участие в убийствах — '+involved+' из '+total+' ('+share+'%).','Involved in '+involved+' of '+total+' kills ('+share+'%).');
  if(share<=100&&share>=0){
   if(share>=65){
    add(43,'coordination',T('Игра с командой','Team coordination'),involvedFact,
      T('Выбери два удачных выхода. Что у них было общего — первый контроль, обзор или численное преимущество?','Compare two successful moves. Did they share the same opener, vision or numbers advantage?'),
      support?T('Перед следующим смоком договорись с инициатором о порядке первых двух заклинаний.','Before the next smoke, agree on the first two spells with your initiator.'):T('До первого общего выхода назови союзнику цель, которую вы можете быстро забрать вдвоём.','Before your first rotation together, name a target the two of you can burst.'))
   }else if(share<40&&num(p.tower_damage)){
    const push=p.tower_damage>=2000;
    add(46,'map',push?T('Обмен драки на давление','Trading fights for pressure'):T('Выбор момента для подключения','When to join'),
     involvedFact+T(' Урон строениям — '+p.tower_damage+'.',' Building damage: '+p.tower_damage+'.'),
     push?T('Цифры не говорят, совпал ли пуш с дракой. Проверь, заставил ли твой выход врага вернуться на защиту.','Totals do not tell us if your push coincided with a fight. Check whether it forced an enemy to defend.'):T('Найди первую драку без твоего участия. Был ли путь к команде и что ты получил взамен на своей линии?','Find the first fight you missed. Could you reach the team, and what did you gain on your lane?'),
     push?T('При следующем сплитпуше сообщи команде, когда защитник покажется у твоей волны.','When split pushing, tell your team as soon as a defender shows on your wave.'):T('Перед первым уходом на дальнюю линию отметь команде, готов ли у тебя телепорт.','Before going to the far lane, ping your TP status.'))
   }
  }
 }
 if(support&&num(p.obs_placed)&&num(p.sen_placed)&&dur>=900){
  add(38,'coverage',T('Распределение обзора','Vision coverage'),T('Ты поставил Observer Ward — '+p.obs_placed+', Sentry Ward — '+p.sen_placed+'.','Wards placed: '+p.obs_placed+' Observer, '+p.sen_placed+' Sentry.'),
   T('Количество не показывает качество. В повторе проверь, что было видно у первой башни, которую команда решила атаковать.','Counts alone do not establish quality. Check vision around the first tower your team tried to take.'),
   T('Перед первым пушем проверь один путь, откуда соперник может зайти в спину.','Before the first push, check one potential enemy flank.'))
 }
 if(core&&dur>=900&&team.length===5&&team.every(q=>num(q.hero_damage)&&num(q.net_worth))&&!turbo){
  const sum=k=>team.reduce((s,q)=>s+q[k],0);
  if(sum('net_worth')>0&&sum('hero_damage')>0){
   const money=Math.round(100*p.net_worth/sum('net_worth')),damage=Math.round(100*p.hero_damage/sum('hero_damage'));
   if(money>=25&&money-damage>=10&&p.tower_damage<2000)add(49,'resources',T('Ресурсы и вклад в драки','Resources and fight impact'),
    T('На конец игры у тебя '+money+'% ценности команды и '+damage+'% её урона по героям за матч.','You finished with '+money+'% of team net worth and dealt '+damage+'% of team hero damage.'),
    T('Это разные показатели. Если твоя задача была дать контроль или принять удар, урон может быть вторичным. Проверь первую драку после крупной покупки.','These measure different things. Control or frontlining may matter more than damage. Check the first engagement after a major purchase.'),
    T('После первого ключевого предмета предложи команде конкретную цель до следующего цикла фарма.','After your first key item, call one objective before another farming cycle.'))
  }
 }

if(support){
  const short=[];
  for(const placed of arr(p.obs_log)){
   if(!num(placed?.time)||!num(placed.ehandle))continue;
   const end=arr(p.obs_left_log).find(e=>e.ehandle===placed.ehandle&&e.time>placed.time&&e.time<=placed.time+90);
   if(end)short.push([placed.time,end.time-placed.time])
  }
  if(short.length>=2){
   const marks=short.slice(-2).map(([s,d])=>time(Math.max(0,s))+' · '+d+T(' с','s')).join(', ');
   add(91,'wardLife',T('Как долго держался обзор','How long your vision lasted'),T('Два твоих Observer Ward исчезли за полторы минуты или быстрее. Время установки и срок жизни — ','Two of your Observer Wards disappeared within 90 seconds. Placement and lifetime: ')+marks+'.',
    T('Проверь, видел ли соперник подход к точке. Быстро снятый вард мог окупиться, если показал начало атаки.','Check whether the enemy saw you approach. Even short-lived vision can be valuable if it reveals an initiation.'),
    T('Следующий вард после снятия поставь с другого подхода и проверь через 90 секунд, остался ли обзор.','After the next deward, use a different approach and check whether the ward lasts 90 seconds.'))
  }
 }
 for(const buy of arr(p.buyback_log)){
  if(!num(buy?.time)||buy.time<900)continue;
  const next=taken.find(o=>o.time>buy.time&&o.time-buy.time<=75);
  const lost=logs.find(o=>o.time>buy.time&&o.time-buy.time<=75&&o.type==='building_kill'&&String(o.key).startsWith(us===2?'npc_dota_goodguys_':'npc_dota_badguys_')&&/tower3|tower4|rax|fort/.test(o.key));
  if(!lost&&!next)continue;
  const fact=T('Выкуп в '+time(buy.time)+'. ','Buyback at '+time(buy.time)+'. ')+(lost?T('В '+time(lost.time)+' команда потеряла строение на базе.','At '+time(lost.time)+' your team lost a base structure.'):T('В '+time(next.time)+' команда забрала '+objective(next)+'.','Your team took '+objective(next)+' at '+time(next.time)+'.'));
  add(lost?83:58,'buyback',T('Решение о выкупе','Buyback decision'),fact,T('Это не оценка самого выкупа. Сверь оставшееся время возрождения, точку телепорта и готовность ключевой способности.','This does not grade the buyback. Compare respawn time, TP destination and your key spell cooldown.'),
   T('Перед выкупом назови конкретную цель возврата и проверь, успеешь ли к ней до конца драки.','Before buying back, identify the objective and check whether you can reach it before the fight ends.'));
  break
 }
 const dmgFight=battles.filter(f=>f.self.damage>0&&f.loss>f.kills&&f.kills+f.loss>=4).sort((a,b)=>b.self.damage-a.self.damage)[0];
 if(dmgFight&&core){
  const f=dmgFight,start=f.start;
  const shift=arr(m.radiant_gold_adv),s=Math.floor(start/60),e=Math.ceil(f.end/60);
  const gold=num(shift[s])&&num(shift[e])?(shift[e]-shift[s])*(radiant(p)?1:-1):null;
  if(gold!==null&&gold<=-1800){
   add(77,'costly',T('Дорогая для команды драка','A costly fight'),at(f)+T('Твой урон — '+f.self.damage+'. С '+s+':00 до '+e+':00 баланс команды изменился на '+gold+' золота.','You dealt '+f.self.damage+' damage. From '+s+':00 to '+e+':00 your team’s gold balance changed by '+gold+'.'),
    T('Золото учитывает всю карту. В начале драки сверь свою первую цель с целью союзников. Успели ли вы добить одного героя до смены фокуса?','Gold reflects the whole map. Compare your first target with your allies’ target. Did you finish one enemy before switching?'),
    T('До следующего врыва отметь пингом первую цель, до которой дотягиваются хотя бы два союзника.','Before the next initiation, ping a target at least two allies can reach.'))
  }
 }
 const combo=battles.filter(f=>f.kills>f.loss&&f.self.item_uses?.blink&&used(f.self.ability_uses)).sort((a,b)=>b.self.item_uses.blink-a.self.item_uses.blink)[0];
 if(combo){
  const f=combo;
  add(57,'blink',T('Позиция с Blink Dagger','Blink positioning'),at(f)+T('Применений Blink Dagger в драке — '+f.self.item_uses.blink+'.','Blink Dagger uses in this fight: '+f.self.item_uses.blink+'.'),
   T('Проверь в повторе точку первого прыжка. Кто мог сразу помочь, а кому пришлось догонять?','Check your first landing point. Who could follow up immediately and who had to catch up?'),
   support?T('Перед первым прыжком на помощь выбери точку, из которой достанешь до союзника, оставаясь вне центра драки.','Before blinking to help, pick a spot within reach of your ally but outside the center of the fight.'):T('Перед первым прыжком проверь, хватает ли ближайшему союзнику дальности для продолжения.','Before your first jump, check whether your closest ally is in follow-up range.'))
 }

// Cross-check purchases against actions, without assuming inventory delivery or cooldown.
 for(const [key,title] of [['blink','Blink Dagger'],['force_staff','Force Staff'],['glimmer_cape','Glimmer Cape'],['black_king_bar','BKB'],['pipe','Pipe of Insight'],['mekansm','Mekansm']]){
  const buy=purchases.find(x=>x.key===key);
  if(!buy||buy.time<=0)continue;
  const next=battles.find(f=>f.start>=buy.time&&f.start<=buy.time+240);
  if(!next||!(next.self.item_uses?.[key]>0)||next.kills<=next.loss)continue;
  const fact=T(title+' куплен в '+time(buy.time)+', применение записано в драке '+next.stamp+' с разменом '+score(next)+'.',title+' bought at '+time(buy.time)+', used in the '+next.stamp+' fight with a '+score(next)+' trade.');
  plus(88,fact);
  add(61,'timing',T('Выход под '+title,'Playing around '+title),fact,
   T('Сравни позицию команды до покупки и при первом контакте. Успели ли союзники продолжить твоё действие?','Compare team positioning before the purchase and at first contact. Could allies follow up?'),
   T('В следующей игре за минуту до покупки ключевого предмета отметь его команде и предложи место сбора.','One minute before your next key item, ping it and suggest a meeting point.'));
  break
 }
 if(support&&battles.length){
  const heal=battles.filter(f=>f.self.healing>=300).sort((a,b)=>b.self.healing-a.self.healing)[0];
  if(heal){
   const fact=at(heal)+T('За этот отрезок у тебя '+heal.self.healing+' лечения.','You recorded '+heal.self.healing+' healing in that window.');
   if(heal.kills>heal.loss)plus(72,fact);
   add(56,'save',T('Окно для спасения','A window to save'),fact,T('Проверь, кто первым попал под фокус и был ли он в радиусе твоей помощи.','Check who was focused first and whether they were within reach.'),
    T('Перед первым большим боем определи, кому в команде нужна помощь сразу после врыва.','Before the first big fight, pick an ally to cover as soon as they go in.'))
  }
 }
 if(core&&num(p.tower_damage)&&p.tower_damage>=2000&&team.length===5&&team.every(q=>num(q.tower_damage))){
  const share=Math.round(100*p.tower_damage/team.reduce((s,q)=>s+q.tower_damage,0));
  if(share>=40){
   const fact=T('Ты нанёс '+p.tower_damage+' урона строениям — '+share+'% от суммы игроков команды.','Your '+p.tower_damage+' building damage was '+share+'% of your team’s player total.');
   plus(89,fact);add(54,'pressure',T('Давление на строения','Building pressure'),fact,T('Проверь по повтору, какое перемещение соперника открыло тебе подход к башне.','Review which enemy rotation opened a route to the tower.'),
    T('После первого вражеского телепорта на другую линию проверь, можно ли довести свою волну до башни.','After the first opposing TP away, check if you can bring your wave to the tower.'))
  }
 }

 const biggest=arr(m.radiant_gold_adv).map((v,i,a)=>({i,d:num(v)&&num(a[i-3])?(v-a[i-3])*(radiant(p)?1:-1):0})).filter(x=>x.i>=6&&x.i*60<dur-60&&x.d<=-2500).sort((a,b)=>a.d-b.d)[0];
 if(biggest)add(60,'swing',T('Изменение баланса золота','Gold swing'),T('С '+(biggest.i-3)+':00 до '+biggest.i+':00 баланс команды изменился на '+biggest.d+' золота.','Team gold balance shifted by '+biggest.d+' from '+(biggest.i-3)+':00 to '+biggest.i+':00.'),
  T('Это командная цифра. Проследи, с какого перемещения начался отрезок и какую линию оставили без защиты.','This is a team figure. Review which rotation opened the window and which lane was left exposed.'),
  T('До следующего выхода впятером проверь, какая из боковых линий первой дойдёт до вашей башни.','Before the next five-player move, check which side lane will reach your tower first.'));
 const light=!(num(dur)&&dur>=600)||p.leaver_status>1;
 const first=options.sort((a,b)=>b.score-a.score)[0];
 const fallback={key:'review',title:T('Что проверить в повторе','Replay check'),fact:T('Данных для уверенного вывода об ошибке недостаточно.','Not enough evidence to identify a clear mistake.'),
 check:T('Возьми первый выход команды с линии. Что было видно на карте до решения и что команда получила после?','Review your team’s first rotation. What was visible before it and what did the team gain?'),
 goal:support?T('Перед первым выходом с линии сообщи кору, куда и зачем уходишь.','Tell your core where and why you are rotating before leaving lane.'):core?T('Перед первым телепортом на другую линию проверь, кто заберёт оставшуюся волну.','Before your first cross-map TP, check who can catch the next wave.'):T('Перед первым сбором команды назови одну цель, ради которой стоит покинуть линию.','Before the first team move, name one objective worth leaving lane for.')};
 const focus=light?{...fallback,goal:'',check:T('Короткий матч или выход из игры. Сравнение с обычными играми ненадёжно.','Short match or abandonment. Regular comparisons are unreliable.')}:(first||fallback);
if(!light&&focus.key==='swing'){
  if(support)focus.goal=T('Перед следующим выходом через реку позови одного союзника и проверьте обзор на маршруте к цели.','Before the next river crossing, bring one ally and check vision on the route to the objective.');
  if(r==='mid')focus.goal=T('Перед первой ротацией с мида проверь положение волны и предупреди союзника о своём выходе.','Before your first mid rotation, check the wave and alert the teammate you are joining.');
  if(r==='off')focus.goal=T('До следующего захода на территорию врага отметь, за каким союзником будет второй контроль.','Before entering enemy territory, call who will provide the follow-up disable.')
 }
 if(!light&&focus.key==='lane'&&r==='mid')focus.goal=T('Перед первой борьбой за руну отметь, сколько крипов потеряешь при уходе, и заранее подготовь волну.','Before the first rune contest, count the creeps you would miss and set up the wave first.');
 if(!light&&focus.key==='lane'&&r==='off')focus.goal=T('В первые три минуты проверь, куда двигается волна. Если она уходит к чужой башне, согласуй с четвёркой отвод.','In the first three minutes, track the wave. If it drifts toward the enemy tower, coordinate a pull with your support.');

 const good=light?'':strengths.sort((a,b)=>b.score-a.score).find(x=>x.text!==focus.fact)?.text||'';
 return {...focus,good,role:r,roleName,context:!light&&context!==focus.fact&&context!==good?context:''}
}

function summary(r,en=false){
 return [r.title,r.fact,r.context,r.check,r.good&&(en?'What worked · ':'Что получилось · ')+r.good,r.goal&&(en?'Next game · ':'Цель на игру · ')+r.goal].filter(Boolean).join('\n\n')
}
// The remote explainer is supplementary. Keep evidence from it, not a second competing assignment.
function extra(text,r,en=false){
 const used=new Set(),lines=[];
 for(let line of String(text||'').split(/\n+/)){
  line=line.replace(/[*#]/g,'').replace(/^\s*[-•]\s*/,'').trim();
  if(/^(?:задание|задача|цель|task|goal|next game|next match)/i.test(line))break;
  if(!line||line.endsWith(':')||!/\d/.test(line)||line.length>420||used.has(line))continue;
  if(/смерт|умира|умер|гибел|погиб|мёртв|мертв|\bdeath|\bdied?\b|\bdying|\bdead\b|выживай|играй безопаснее|play safe/i.test(line))continue;
  if(!['core','mid','carry','off'].includes(r.role)&&/добиван|крип|фарм|last.hit|farm|gpm|золот.*минут/i.test(line))continue;
  if([r.fact,r.context,r.good].includes(line))continue;
  used.add(line);lines.push('- '+line)
 }
 return lines.slice(0,2).join('\n')||(en?'No additional observations beyond the review above.':'Дополнительных наблюдений к разбору выше нет.')
}
window.RQReview={review,summary,extra};
})();
