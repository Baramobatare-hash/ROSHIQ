// ROSHIQ · углублённый разбор матча: MVP и руинер, норма героя, фазы игры, тайминги предметов,
// подробности и таблица всех игроков. Подключается после основного скрипта docs/app/index.html
// и пользуется его T, esc, clock, nf, heroName, heroes, get. Только сыгранные матчи — данные OpenDota.

// ---------- общее
const D_MIN_SEC = 10 * 60;           // короче — матч ничего не говорит об игроках (как в программе)
const RUIN_MAX = -0.15;              // вклад выше — игрок не провалился (RuinerPick.MaxScore)
const isRad = p => p.player_slot < 128;
const plural = (n, a, b, c) => { n = Math.abs(n) % 100; const d = n % 10; return EN ? '' : (n > 10 && n < 20) ? c : d === 1 ? a : d >= 2 && d <= 4 ? b : c; };
const pct0 = v => Math.round(v * 100);
const fx = v => (Math.round(v * 10) / 10).toLocaleString(LOCALE);
const npcOf = id => heroes && heroes[id] && heroes[id].npc;
const heroByNpc = npc => { for (const k in heroes || {}) if (heroes[k].npc === npc) return heroes[k].name; return npc.replace('npc_dota_hero_', ''); };
const who = p => p.personaname ? esc(p.personaname) : T('скрытый профиль', 'private profile');
function median(a) { const s = [...a].sort((x, y) => x - y), n = s.length; return n ? (n % 2 ? s[(n - 1) / 2] : (s[n / 2 - 1] + s[n / 2]) / 2) : 0; }
const clamp1 = v => Math.max(-1, Math.min(1, v));

// ---------- MVP и руинер: тот же расчёт, что RuinerPick в программе
const kdaOf = p => (p.kills + p.assists) / Math.max(1, p.deaths);
const wardsOf = p => p.obs_placed == null && p.sen_placed == null ? null : (p.obs_placed || 0) + (p.sen_placed || 0);
// [ключ, вес, больше — лучше, минимальный масштаб, значение]
const CORE_M = [
  ['deaths', 2, false, 4, p => p.deaths], ['kda', 1.5, true, 1, kdaOf], ['kp', 1, true, .2, (p, c) => c.tk(p) ? (p.kills + p.assists) / c.tk(p) : 0],
  ['damage', 1.5, true, 100, (p, c) => p.hero_damage / c.min], ['gpm', 1.5, true, 100, p => p.gold_per_min], ['xpm', .5, true, 100, p => p.xp_per_min],
  ['lh', 1, true, 1, (p, c) => p.last_hits / c.min], ['tower', .5, true, 500, p => p.tower_damage]];
const SUP_M = [
  ['deaths', 2, false, 4, p => p.deaths], ['kda', 1.5, true, 1, kdaOf], ['kp', 1.5, true, .2, (p, c) => c.tk(p) ? (p.kills + p.assists) / c.tk(p) : 0],
  ['assists', .5, true, 5, p => p.assists], ['xpm', .5, true, 100, p => p.xp_per_min], ['damage', .5, true, 100, (p, c) => p.hero_damage / c.min],
  ['heal', .5, true, 500, p => p.hero_healing], ['stuns', 1, true, 10, p => p.stuns == null ? null : p.stuns], ['wards', 1, true, 3, wardsOf]];
function relative(v, group, hib, floor) {
  if (!group.length) return 0;
  const md = median(group), sc = Math.max(Math.abs(md), floor);
  return clamp1((v - md) / sc * (hib ? 1 : -1));
}
function coresOf(players) {
  const cores = new Set();
  for (const rad of [true, false]) {
    const team = players.filter(p => isRad(p) === rad);
    let by = [];
    if (team.every(p => p.lane_role >= 1 && p.lane_role <= 4))
      for (const lane of [1, 2, 3]) {
        const c = team.filter(p => p.lane_role === lane && !p.is_roaming).sort((a, b) => b.last_hits - a.last_hits)[0];
        if (c) by.push(c);
      }
    if (by.length !== 3) by = [...team].sort((a, b) => b.net_worth - a.net_worth || b.last_hits - a.last_hits).slice(0, 3);
    by.forEach(c => cores.add(c));
  }
  return cores;
}
function scoreTeam(m, rad) {
  const ps = m.players;
  if (ps.length !== 10 || m.duration < D_MIN_SEC) return [];
  const min = m.duration / 60;
  const tkR = ps.filter(isRad).reduce((s, p) => s + p.kills, 0), tkD = ps.filter(p => !isRad(p)).reduce((s, p) => s + p.kills, 0);
  const ctx = { min, tk: p => isRad(p) ? tkR : tkD };
  const cores = coresOf(ps);
  return ps.filter(p => isRad(p) === rad).map(p => {
    const core = cores.has(p), group = ps.filter(q => cores.has(q) === core);
    let sum = 0, w = 0; const parts = [];
    for (const [key, wt, hib, floor, get] of core ? CORE_M : SUP_M) {
      const v = get(p, ctx); if (v == null) continue;
      const vals = group.map(q => get(q, ctx)); if (vals.some(x => x == null)) continue;   // неразобранный матч: показателя нет у всех
      const r = relative(v, vals, hib, floor);
      sum += r * wt; w += wt; parts.push({ key, v, md: median(vals), c: r * wt });
    }
    return { p, core, score: w ? sum / w : 0, parts };
  }).sort((a, b) => a.score - b.score);
}
function mvpRuiner(m, rad) {
  const team = scoreTeam(m, rad);
  if (team.length < 2) return null;
  const worst = team[0], best = team[team.length - 1];
  const bad = worst.parts.filter(x => x.c < 0).sort((a, b) => a.c - b.c).slice(0, 2);
  const ruiner = worst !== best && worst.score <= RUIN_MAX && bad.length ? { ...worst, why: bad } : null;
  const good = best.parts.filter(x => x.c > 0).sort((a, b) => b.c - a.c).slice(0, 2);
  const mvp = best.score > 0 && good.length ? { ...best, why: good } : null;
  return { team, mvp, ruiner };
}
function reasonText(x, core) {
  const grp = core ? T('у коров в матче', 'for cores in the match') : T('у саппортов в матче', 'for supports in the match');
  const r = Math.round, typ = (s) => `${T('обычно', 'typical')} ${s} ${grp}`;
  switch (x.key) {
    case 'deaths': return `${x.v} ${EN ? 'deaths' : plural(x.v, 'смерть', 'смерти', 'смертей')} · ${typ(fx(x.md))}`;
    case 'kda': return `KDA ${fx(x.v)} · ${typ(fx(x.md))}`;
    case 'kp': return `${T('участие в убийствах', 'kill participation')} ${pct0(x.v)}% · ${typ(pct0(x.md) + '%')}`;
    case 'damage': return `${T('урон по героям', 'hero damage')} ${r(x.v)}/${T('мин', 'min')} · ${typ(r(x.md))}`;
    case 'gpm': return `GPM ${r(x.v)} · ${typ(r(x.md))}`;
    case 'xpm': return `XPM ${r(x.v)} · ${typ(r(x.md))}`;
    case 'lh': return `${fx(x.v)} ${T('добивания в минуту', 'last hits per minute')} · ${typ(fx(x.md))}`;
    case 'tower': return `${T('урон по строениям', 'building damage')} ${nf(r(x.v))} · ${typ(nf(r(x.md)))}`;
    case 'assists': return `${x.v} ${T('помощи', 'assists')} · ${typ(r(x.md))}`;
    case 'heal': return `${T('лечение', 'healing')} ${nf(r(x.v))} · ${typ(nf(r(x.md)))}`;
    case 'stuns': return `${T('станы', 'stuns')} ${r(x.v)} ${T('сек', 's')} · ${typ(r(x.md))}`;
    case 'wards': return `${x.v} ${T('вардов', 'wards')} · ${typ(r(x.md))}`;
  }
  return x.key;
}
function mvpHtml(m, me) {
  const res = mvpRuiner(m, isRad(me));
  if (!res) return m.duration < D_MIN_SEC ? `<div class="card"><h2>${T('MVP и руинер матча', 'Match MVP and ruiner')}</h2><p class="verdict">${T('Матч короче 10 минут — по нему нельзя судить об игроках.', 'The match is shorter than 10 minutes — it says nothing about the players.')}</p></div>` : '';
  const tile = (x, kind) => {
    if (!x) return `<div class="mr ${kind} none"><small>${kind === 'mvp' ? 'MVP' : T('Руинер', 'Ruiner')}</small><b>${kind === 'mvp' ? T('Нет явного лидера', 'No clear leader') : T('Руинера нет', 'No ruiner')}</b><p>${kind === 'mvp' ? T('Все сыграли примерно на уровне своей роли.', 'Everyone played about the level of their role.') : T('Никто в команде не провалился заметно хуже своей роли.', 'Nobody on the team was clearly worse than their role.')}</p></div>`;
    const self = x.p === me ? ` <em>${T('это ты', 'that’s you')}</em>` : '';
    return `<div class="mr ${kind}"><small>${kind === 'mvp' ? 'MVP' : T('Руинер', 'Ruiner')} · ${x.core ? T('кор', 'core') : T('саппорт', 'support')}</small>
      <b>${esc(heroName(x.p.hero_id))}${self}</b><span>${who(x.p)} · ${x.p.kills}/${x.p.deaths}/${x.p.assists}</span>
      <ul>${x.why.map(w => `<li>${esc(reasonText(w, x.core))}</li>`).join('')}</ul></div>`;
  };
  const bars = [...res.team].reverse().map(x => {
    const v = Math.round(x.score * 100), wdt = Math.min(50, Math.abs(v) / 2);
    const tag = res.mvp && x === res.mvp ? ' <i class="tg mvp">MVP</i>' : res.ruiner && x === res.ruiner ? ` <i class="tg ru">${T('руинер', 'ruiner')}</i>` : '';
    return `<div class="cb${x.p === me ? ' me' : ''}"><span>${esc(heroName(x.p.hero_id))}${tag}</span><div class="cbar"><i class="${v < 0 ? 'neg' : 'pos'}" style="${v < 0 ? 'right:50%' : 'left:50%'};width:${wdt}%"></i></div><em>${v > 0 ? '+' : ''}${v}</em></div>`;
  }).join('');
  return `<div class="card deep" id="mvpCard"><h2>${T('MVP и руинер твоей команды', 'MVP and ruiner of your team')}</h2>
    <div class="mrs">${tile(res.mvp, 'mvp')}${tile(res.ruiner, 'ru')}</div>
    <h3>${T('Вклад каждого', 'Everyone’s contribution')}</h3><div class="cbs">${bars}</div>
    <p class="legend">${T('Каждого сравниваем с типичным значением его роли в этом матче: коры — с корами обеих команд, саппорты — с саппортами. Смерти, KDA, участие в убийствах, урон, золото, опыт; у саппортов ещё помощь, лечение, станы и варды. 0 — на уровне роли, +100 — лучше всех во всём.', 'Each player is compared with the typical value for their role in this match: cores with the cores of both teams, supports with supports. Deaths, KDA, kill participation, damage, gold, XP; for supports also assists, healing, stuns and wards. 0 is on par with the role, +100 is best at everything.')}</p></div>`;
}

// ---------- норма героя: процентиль OpenDota среди игроков на этом же герое
const BM = [['gold_per_min', 'Золото в минуту', 'Gold per minute'], ['xp_per_min', 'Опыт в минуту', 'XP per minute'], ['last_hits_per_min', 'Добивания в минуту', 'Last hits per minute'],
  ['hero_damage_per_min', 'Урон по героям в минуту', 'Hero damage per minute'], ['kills_per_min', 'Убийства', 'Kills'], ['deaths_per_min', 'Мало смертей', 'Few deaths'],
  ['assists_per_min', 'Помощь в убийствах', 'Assists'], ['tower_damage', 'Урон по строениям', 'Building damage'], ['hero_healing_per_min', 'Лечение в минуту', 'Healing per minute']];
function benchHtml(me) {
  const b = me.benchmarks; if (!b) return '';
  const rows = BM.filter(([k]) => b[k] && b[k].pct != null && !(k === 'hero_healing_per_min' && !(b[k].raw > 0)));
  if (rows.length < 3) return '';
  const hero = esc(heroName(me.hero_id));
  const sorted = rows.filter(([k]) => !['hero_healing_per_min', 'tower_damage', 'assists_per_min'].includes(k)).sort((x, y) => b[y[0]].pct - b[x[0]].pct);
  const best = sorted[0], worst = sorted[sorted.length - 1];
  const raw = (k, v) => k === 'deaths_per_min' ? `${fx(v * 10)} ${T('за 10 мин', 'per 10 min')}` : k === 'kills_per_min' || k === 'assists_per_min' ? `${fx(v * 10)} ${T('за 10 мин', 'per 10 min')}` : k === 'tower_damage' ? nf(Math.round(v)) : k === 'last_hits_per_min' ? fx(v) : nf(Math.round(v));
  return `<div class="card deep"><h2>${T('Сравнение с нормой героя', 'Compared with the hero norm')}</h2>
    <p class="verdict">${EN ? `Your strongest side is <span class="g">${best[2].toLowerCase()}</span> — better than ${pct0(b[best[0]].pct)}% of ${hero} players. Weakest — <span class="r">${worst[2].toLowerCase()}</span> (${pct0(b[worst[0]].pct)}%).`
      : `Сильнее всего — <span class="g">${best[1].toLowerCase()}</span>: лучше, чем у ${pct0(b[best[0]].pct)}% игроков на ${hero}. Слабее всего — <span class="r">${worst[1].toLowerCase()}</span> (${pct0(b[worst[0]].pct)}%).`}</p>
    <div class="bms">${rows.map(([k, ru, en]) => { const p = b[k].pct, c = p >= .66 ? 'good' : p <= .33 ? 'bad' : '';
      return `<div class="bm ${c}"><span>${T(ru, en)}<small>${raw(k, b[k].raw)}</small></span><div class="bbar"><i style="width:${Math.max(2, pct0(p))}%"></i><u style="left:50%"></u></div><em>${pct0(p)}%</em></div>`; }).join('')}</div>
    <p class="legend">${T(`Процент — доля игроков на ${hero}, у которых этот показатель хуже, чем у тебя в этом матче (данные OpenDota). Черта посередине — средний игрок.`, `The percentage is the share of ${hero} players whose number is worse than yours in this match (OpenDota data). The mark in the middle is an average player.`)}</p></div>`;
}

// ---------- фазы игры (нужен разобранный матч)
function deathTimes(m, p) { const npc = npcOf(p.hero_id), t = []; for (const q of m.players) if (isRad(q) !== isRad(p)) for (const k of q.kills_log || []) if (k.key === npc) t.push(k.time); return t.sort((a, b) => a - b); }
function laneFoes(m, me, cores) {
  const foes = m.players.filter(p => isRad(p) !== isRad(me) && p.lane === me.lane);
  if (!foes.length) return null;
  const same = foes.filter(p => cores.has(p) === cores.has(me));
  return (same.length ? same : foes).sort((a, b) => b.last_hits - a.last_hits)[0];
}
function phasesHtml(m, me, tl) {
  if (!(me.gold_t && me.gold_t.length > 10 && me.lh_t)) return '';
  const end = me.gold_t.length - 1, cores = coresOf(m.players), core = cores.has(me), group = m.players.filter(q => cores.has(q) === core);
  const myDeaths = deathTimes(m, me), sign = isRad(me) ? 1 : -1, adv = (m.radiant_gold_adv || []).map(x => x * sign);
  const ph = [[0, 10, 'Линия', 'Laning', '0–10'], [10, Math.min(25, end), 'Середина игры', 'Mid game', `10–${Math.min(25, end)}`]];
  if (end > 27) ph.push([25, end, 'Поздняя игра', 'Late game', `25–${end}`]);
  const tiles = ph.map(([s, e, ru, en, lab]) => {
    const len = Math.max(1, e - s), rate = q => q.gold_t && q.gold_t.length > e ? (q.gold_t[e] - q.gold_t[s]) / len : null;
    const myRate = rate(me), rates = group.map(rate).filter(v => v != null);
    const dIn = myDeaths.filter(t => t >= s * 60 && t < e * 60).length;
    const dGroup = group.map(q => deathTimes(m, q).filter(t => t >= s * 60 && t < e * 60).length);
    const kIn = (me.kills_log || []).filter(k => k.time >= s * 60 && k.time < e * 60 && /^npc_dota_hero_/.test(k.key)).length;
    const advD = adv.length > e ? adv[e] - adv[s] : null;
    const score = .5 * relative(myRate, rates, true, 80) + .3 * relative(dIn, dGroup, false, 2) + .2 * (advD == null ? 0 : clamp1(advD / (300 * len)));
    const grade = score >= .35 ? ['top', T('Отлично', 'Great')] : score >= .1 ? ['ok', T('Хорошо', 'Good')] : score > -.15 ? ['mid', T('Средне', 'Average')] : ['low', T('Плохо', 'Poor')];
    const facts = [];
    facts.push(`${T('Золото', 'Gold')}: ${Math.round(myRate)}/${T('мин', 'min')} · ${T('типично для роли', 'typical for the role')} ${Math.round(median(rates))}`);
    facts.push(`${T('Убийства', 'Kills')}: ${kIn} · ${T('смерти', 'deaths')}: ${dIn}`);
    if (s === 0) {
      const lh = me.lh_t[10], dn = me.dn_t ? me.dn_t[10] : null, foe = laneFoes(m, me, cores);
      facts.unshift(`${T('К 10:00', 'By 10:00')}: ${lh} ${T('добиваний', 'last hits')}${dn != null ? ' / ' + dn + ' ' + T('не отдал', 'denies') : ''}`);
      if (foe && foe.gold_t && foe.gold_t.length > 10) { const d = me.gold_t[10] - foe.gold_t[10];
        facts.push(`${T('Против', 'Vs')} ${esc(heroName(foe.hero_id))} ${T('на линии', 'on the lane')}: <b class="${d >= 0 ? 'g' : 'r'}">${d >= 0 ? '+' : '−'}${nf(d)}</b> ${T('золота', 'gold')}`); }
      if (me.lane_efficiency_pct != null) facts.push(`${T('Эффективность линии', 'Lane efficiency')}: ${me.lane_efficiency_pct}%`);
    }
    if (advD != null) facts.push(`${T('Перевес команды', 'Team gold lead')}: <b class="${advD >= 0 ? 'g' : 'r'}">${advD >= 0 ? '+' : '−'}${nf(advD)}</b> ${T('за фазу', 'over the phase')}`);
    return `<div class="ph ${grade[0]}"><div class="phh"><b>${T(ru, en)}</b><small>${lab} ${T('мин', 'min')}</small><i>${grade[1]}</i></div><ul>${facts.map(f => `<li>${f}</li>`).join('')}</ul></div>`;
  }).join('');
  return `<div class="card deep"><h2>${T('Оценка по фазам игры', 'Rating by game phase')}</h2><div class="phs">${tiles}</div>
    <p class="legend">${T('Оценка складывается из скорости фарма по сравнению с игроками твоей роли в этом матче, смертей в эту фазу и того, как менялся перевес команды.', 'The rating combines your farm speed compared with players of your role in this match, deaths in that phase and how the team’s gold lead changed.')}</p></div>`;
}

// ---------- тайминги ключевых предметов против всех игроков на этом герое (OpenDota scenarios)
const KEY_ITEMS = 'abyssal_blade aeon_disk aether_lens ancient_janggo arcane_blink armlet assault basher bfury black_king_bar blade_mail blink bloodstone bloodthorn butterfly cyclone dagon desolator diffusal_blade disperser dragon_lance echo_sabre ethereal_blade force_staff glimmer_cape greater_crit guardian_greaves gungir hand_of_midas harpoon heart heavens_halberd helm_of_the_dominator holy_locket hurricane_pike invis_sword kaya kaya_and_sange lesser_crit lotus_orb maelstrom mage_slayer manta mask_of_madness mekansm meteor_hammer mjollnir monkey_king_bar moon_shard nullifier octarine_core orchid overwhelming_blink pavise phylactery pipe radiance rapier refresher rod_of_atos sange sange_and_yasha satanic sheepstick shivas_guard silver_edge skadi solar_crest sphere spirit_vessel swift_blink travel_boots ultimate_scepter vladmir wind_waker witch_blade yasha yasha_and_kaya devastator'.split(' ');
const ITEM_NAME = { bfury: 'Battle Fury', black_king_bar: 'Black King Bar', blink: 'Blink Dagger', greater_crit: 'Daedalus', lesser_crit: 'Crystalys', invis_sword: 'Shadow Blade', ultimate_scepter: 'Aghanim’s Scepter', sheepstick: 'Scythe of Vyse', assault: 'Assault Cuirass', heart: 'Heart of Tarrasque', skadi: 'Eye of Skadi', sphere: 'Linken’s Sphere', cyclone: 'Eul’s Scepter', basher: 'Skull Basher', travel_boots: 'Boots of Travel', mjollnir: 'Mjollnir', gungir: 'Gleipnir', vladmir: 'Vladmir’s Offering', ancient_janggo: 'Drum of Endurance', monkey_king_bar: 'Monkey King Bar', shivas_guard: 'Shiva’s Guard', helm_of_the_dominator: 'Helm of the Dominator', rod_of_atos: 'Rod of Atos', moon_shard: 'Moon Shard', mask_of_madness: 'Mask of Madness', meteor_hammer: 'Meteor Hammer', devastator: 'Parasma' };
const itemName = k => ITEM_NAME[k] || k.split('_').map(w => w[0].toUpperCase() + w.slice(1)).join(' ');
function keyBuys(me) {
  const seen = new Set(), out = [];
  for (const b of me.purchase_log || []) if (b.time > 0 && KEY_ITEMS.includes(b.key) && !seen.has(b.key)) { seen.add(b.key); out.push(b); }
  return out.slice(0, 6);
}
function itemsShell(me) {
  const list = keyBuys(me);
  if (!list.length) return '';
  return `<div class="card deep" id="itemsCard"><h2>${T('Тайминги предметов', 'Item timings')}</h2>
    <div class="its">${list.map(b => `<div class="it" data-k="${b.key}" data-t="${b.time}"><img src="../site/items/${b.key}.png" alt="" width="44" height="32" loading="lazy" onerror="this.style.visibility='hidden'"><div><b>${esc(itemName(b.key))} · ${clock(b.time)}</b><p>${T('Сравниваю с другими игроками…', 'Comparing with other players…')}</p></div></div>`).join('')}</div>
    <p class="legend">${T('Сравнение с публичными матчами на этом герое за последнее время (OpenDota). Тайминги сгруппированы по 5 минут.', 'Compared with recent public matches on this hero (OpenDota). Timings are grouped into 5-minute buckets.')}</p></div>`;
}
async function fillItems(me) {
  const card = document.getElementById('itemsCard'); if (!card) return;
  const hero = esc(heroName(me.hero_id));
  for (const el of card.querySelectorAll('.it')) {
    const k = el.dataset.k, t = +el.dataset.t, p = el.querySelector('p');
    try {
      const rows = (await get(`/scenarios/itemTimings?item=${k}&hero_id=${me.hero_id}`)).map(r => ({ b: +r.time, g: +r.games, w: +r.wins })).filter(r => r.g > 0).sort((a, b) => a.b - b.b);
      const total = rows.reduce((s, r) => s + r.g, 0);
      if (total < 30) { p.textContent = T('Мало данных по этому предмету на герое.', 'Not enough data for this item on the hero.'); continue; }
      const my = Math.max(300, Math.ceil(t / 300) * 300);
      const later = rows.filter(r => r.b > my).reduce((s, r) => s + r.g, 0), same = rows.filter(r => r.b === my).reduce((s, r) => s + r.g, 0);
      const earlier = Math.round((later + same / 2) / total * 100);   // доля игроков, собравших позже
      const wAll = rows.reduce((s, r) => s + r.w, 0) / total, cell = rows.find(r => r.b === my);
      const typ = rows.reduce((best, r) => r.g > best.g ? r : best, rows[0]);
      const win = cell && cell.g >= 20 ? cell.w / cell.g : null;
      const fast = earlier >= 50;
      const share = fast ? earlier : 100 - earlier, most = share >= 97;
      let s = EN ? `${fast ? 'Faster' : 'Slower'} than ${most ? 'almost all' : share + '% of'} ${hero} players. Most get it around ${(typ.b - 300) / 60}–${typ.b / 60} min.`
        : `${fast ? 'Быстрее' : 'Медленнее'}, чем ${most ? 'почти у всех' : 'у ' + share + '%'} игроков на ${hero}. Чаще всего собирают на ${(typ.b - 300) / 60}–${typ.b / 60} мин.`;
      if (win != null) s += EN ? ` With this timing they win ${pct0(win)}% (overall ${pct0(wAll)}%).` : ` С таким таймингом побеждают ${pct0(win)}% (в среднем ${pct0(wAll)}%).`;
      p.innerHTML = esc(s); el.classList.add(fast ? 'fast' : 'slow');
    } catch (e) { p.textContent = T('Не удалось сравнить: OpenDota не ответила.', 'Could not compare: OpenDota did not answer.'); }
  }
}

// ---------- подробности игрока
function detailsHtml(m, me) {
  const ls = me.life_state || {}, dead = ls['2'] != null ? +ls['2'] : null, tot = Object.values(ls).reduce((s, v) => s + +v, 0) || m.duration;
  const cells = [];
  const add = (ru, en, v, sub) => { if (v != null && v !== '') cells.push(`<div><small>${T(ru, en)}</small><b>${v}</b>${sub ? `<em>${sub}</em>` : ''}</div>`); };
  if (dead != null) add('Был мёртв', 'Time dead', clock(dead), `${Math.round(dead / tot * 100)}% ${T('матча', 'of the match')}`);
  if (me.teamfight_participation != null) add('Участие в драках', 'Teamfight participation', Math.round(me.teamfight_participation * 100) + '%');
  if (me.obs_placed != null) add('Варды', 'Wards', `${me.obs_placed} / ${me.sen_placed ?? 0}`, T('обзорные / сентри', 'observer / sentry'));
  if (me.observer_kills != null) add('Сбил вардов', 'Wards destroyed', (me.observer_kills || 0) + (me.sentry_kills || 0));
  if (me.camps_stacked != null) add('Стаки', 'Stacks', me.camps_stacked);
  if (me.rune_pickups != null) add('Руны', 'Runes', me.rune_pickups);
  if (me.stuns != null) add('Станы', 'Stuns', Math.round(me.stuns) + ' ' + T('сек', 's'));
  add('Урон по строениям', 'Building damage', nf(me.tower_damage || 0));
  if (me.hero_healing) add('Лечение', 'Healing', nf(me.hero_healing));
  if (me.buyback_log) add('Байбэки', 'Buybacks', me.buyback_log.length);
  if (me.actions_per_min) add('Действий в минуту', 'APM', me.actions_per_min);
  add('Добивания / не отдал', 'Last hits / denies', `${me.last_hits} / ${me.denies}`);
  let killers = '';
  if (me.killed_by) {
    const top = Object.entries(me.killed_by).filter(([k]) => /^npc_dota_hero_/.test(k)).sort((a, b) => b[1] - a[1]).slice(0, 3);
    if (top.length) killers = `<p class="verdict small">${T('Чаще всего тебя убивал', 'Killed you most often')}: ${top.map(([k, n]) => `<b class="r">${esc(heroByNpc(k))}</b> ×${n}`).join(', ')}</p>`;
  }
  if (cells.length < 3) return '';
  return `<div class="card deep"><h2>${T('Подробности', 'Details')}</h2><div class="dts">${cells.join('')}</div>${killers}</div>`;
}

// ---------- все игроки матча
function playersHtml(m, me, res) {
  const maxNw = Math.max(...m.players.map(p => p.net_worth || 0), 1);
  const tag = p => res && res.mvp && res.mvp.p === p ? ' <i class="tg mvp">MVP</i>' : res && res.ruiner && res.ruiner.p === p ? ` <i class="tg ru">${T('руинер', 'ruiner')}</i>` : '';
  const team = (rad) => {
    const ps = m.players.filter(p => isRad(p) === rad).sort((a, b) => (b.net_worth || 0) - (a.net_worth || 0)), won = m.radiant_win == null ? null : m.radiant_win === rad;
    return `<div class="tm"><h3>${rad ? T('Силы Света', 'Radiant') : T('Силы Тьмы', 'Dire')}${won ? ` <i class="tg win">${T('победа', 'won')}</i>` : ''}${isRad(me) === rad ? ` <small>${T('твоя команда', 'your team')}</small>` : ''}</h3>
      ${ps.map(p => `<button class="pl${p === me ? ' me' : ''}" data-s="${p.player_slot}"><span><b>${esc(heroName(p.hero_id))}${tag(p)}</b><small>${who(p)}</small></span>
        <em>${p.kills}/${p.deaths}/${p.assists}</em><span class="nw"><i style="width:${Math.round((p.net_worth || 0) / maxNw * 100)}%"></i><small>${nf(p.net_worth || 0)}</small></span></button>`).join('')}</div>`;
  };
  return `<div class="card deep"><h2>${T('Все игроки', 'All players')}</h2><div class="tms">${team(isRad(me))}${team(!isRad(me))}</div>
    <p class="legend">${T('Полоса — ценность героя (золото + предметы) в конце. Нажми на игрока, чтобы открыть его разбор.', 'The bar is net worth at the end. Tap a player to open their review.')}</p></div>`;
}

// ---------- золото героев по минутам (вкладка графика «Ход матча»)
function goldLines(m, me) {
  const ps = m.players.filter(p => p.gold_t && p.gold_t.length > 2);
  if (ps.length < 10) return '';
  const compact = matchMedia('(max-width:640px)').matches, W = compact ? 390 : 700, H = compact ? 220 : 235, L = 46, B = 28, top = 10, pw = W - L - 12, ph = H - B - top;
  const n = Math.max(...ps.map(p => p.gold_t.length)), max = Math.ceil(Math.max(...ps.map(p => p.gold_t[p.gold_t.length - 1])) / 5000) * 5000 || 5000;
  const X = i => L + pw * i / Math.max(1, n - 1), Y = v => top + ph - v / max * ph;
  let s = `<svg viewBox="0 0 ${W} ${H}" role="img" aria-label="${T('Заработанное золото каждого героя по минутам', 'Gold earned by each hero by minute')}">`;
  for (let v = 0; v <= max; v += max / 4) s += `<line x1="${L}" x2="${W - 8}" y1="${Y(v)}" y2="${Y(v)}" stroke="var(--line)"/><text x="${L - 6}" y="${Y(v)}" fill="var(--faint)" font-size="13" text-anchor="end" dominant-baseline="middle">${v / 1000}k</text>`;
  const order = [...ps].sort((a, b) => (a === me) - (b === me));
  for (const p of order) {
    const ally = isRad(p) === isRad(me), col = p === me ? 'var(--acc)' : ally ? 'var(--good)' : 'var(--bad)';
    s += `<path d="${p.gold_t.map((v, i) => (i ? 'L' : 'M') + X(i).toFixed(1) + ',' + Y(v).toFixed(1)).join(' ')}" fill="none" stroke="${col}" stroke-width="${p === me ? 3 : 1.4}" opacity="${p === me ? 1 : .55}"/>`;
  }
  const interval = Math.max(10, Math.ceil(n / (compact ? 5 : 9) / 10) * 10);
  for (let i = 0; i < n; i += interval) s += `<text x="${X(i)}" y="${H - 8}" fill="var(--faint)" font-size="13" text-anchor="middle">${i}:00</text>`;
  s += '</svg>';
  const rank = [...ps].sort((a, b) => b.gold_t[b.gold_t.length - 1] - a.gold_t[a.gold_t.length - 1]);
  const place = rank.indexOf(me) + 1;
  return s + `<p class="legend"><b style="color:var(--acc)">${T('Оранжевая', 'Orange')}</b> — ${T('ты', 'you')}, <b class="g">${T('зелёные', 'green')}</b> — ${T('союзники', 'allies')}, <b class="r">${T('красные', 'red')}</b> — ${T('враги', 'enemies')}. ${T(`По заработанному золоту ты ${place}-й из 10.`, `You are #${place} of 10 by gold earned.`)}</p>`;
}

// короткая строка в первой карточке: руинер и MVP сразу на виду
function topLine(res, me) {
  if (!res) return '';
  const one = (x, kind) => x ? `<a href="#mvpCard" class="${kind}"><i>${kind === 'mvp' ? 'MVP' : T('РУИНЕР', 'RUINER')}</i>${esc(heroName(x.p.hero_id))}${x.p === me ? ' (' + T('ты', 'you') + ')' : ''}</a>` : '';
  const html = one(res.ruiner, 'ru') + one(res.mvp, 'mvp');
  return html ? `<div class="top3">${html}${res.ruiner ? '' : `<a href="#mvpCard">${T('Руинера нет', 'No ruiner')}</a>`}</div>` : '';
}

// ---------- карточка матча как в программе (ShareCard 1200×630): оценка, цифры, главное исправить, руинер
const CARD = { bg: '#161412', panel: '#221f1c', line: '#332e29', acc: '#ff8a3d', text: '#f4efe9', muted: '#a0988f', good: '#6fcf8b', bad: '#f06a5a' };
function cardScore(me) {
  const b = me.benchmarks || {}, W = { gold_per_min: .3, deaths_per_min: .3, xp_per_min: .2, last_hits_per_min: .2 };
  const used = Object.keys(W).filter(k => b[k] && b[k].pct != null);
  if (used.length < 3) return null;
  const w = used.reduce((s, k) => s + W[k], 0);
  return Math.round(used.reduce((s, k) => s + W[k] * b[k].pct * 100, 0) / w);
}
function cardNotes(m, me, tl) {
  const b = me.benchmarks || {}, hero = heroName(me.hero_id);
  const lab = { gold_per_min: ['GPM', 'GPM'], xp_per_min: ['XPM', 'XPM'], last_hits_per_min: ['Добивания в минуту', 'Last hits per minute'], deaths_per_min: ['Смертей за 10 минут', 'Deaths per 10 minutes'], hero_damage_per_min: ['Урон по героям в минуту', 'Hero damage per minute'] };
  const mins = Math.max(1, m.duration / 60);
  const val = k => k === 'deaths_per_min' ? fx(me.deaths / mins * 10) : k === 'last_hits_per_min' ? fx(me.last_hits / mins) : k === 'gold_per_min' ? String(me.gold_per_min) : k === 'xp_per_min' ? String(me.xp_per_min) : String(Math.round(me.hero_damage / mins));
  const rows = Object.keys(lab).filter(k => b[k] && b[k].pct != null).map(k => ({ k, p: pct0(b[k].pct) }));
  let mistake = null, good = null;
  // 1) проигранная линия
  if (me.gold_t && me.gold_t.length > 10) {
    const foe = laneFoes(m, me, coresOf(m.players));
    if (foe && foe.gold_t && foe.gold_t.length > 10) { const d = me.gold_t[10] - foe.gold_t[10];
      if (d <= -800) mistake = T(`Проиграл линию: −${nf(d)} золота против ${heroName(foe.hero_id)} к 10:00.`, `Lost the lane: −${nf(d)} gold vs ${heroName(foe.hero_id)} by 10:00.`); }
  }
  // 2) смерти без размена
  if (!mistake && tl && tl.deaths.length) { const u = tl.deaths.filter(d => d.s < 0).length;
    if (u >= 5) mistake = T(`${u} ${plural(u, 'смерть', 'смерти', 'смертей')} без размена из ${tl.deaths.length} — команда ничего не получила взамен.`, `${u} of ${tl.deaths.length} deaths without a trade — the team got nothing back.`); }
  // 3) самый слабый показатель против игроков на герое
  const weak = rows.filter(r => r.p < 33).sort((a, b2) => a.p - b2.p)[0];
  if (!mistake && weak) mistake = T(`${lab[weak.k][0]} ${val(weak.k)} — хуже, чем у ${100 - weak.p}% игроков на ${hero}.`, `${lab[weak.k][1]} ${val(weak.k)} — worse than ${100 - weak.p}% of ${hero} players.`);
  const strong = rows.filter(r => r.p >= 60).sort((a, b2) => b2.p - a.p)[0];
  if (strong) good = T(`${lab[strong.k][0]} ${val(strong.k)} — лучше, чем у ${strong.p}% игроков на ${hero}.`, `${lab[strong.k][1]} ${val(strong.k)} — better than ${strong.p}% of ${hero} players.`);
  return { mistake, good };
}
function loadImg(src) { return new Promise(r => { if (!src) return r(null); const i = new Image(); i.onload = () => r(i); i.onerror = () => r(null); i.src = src; }); }
const portraitSrc = id => id && id !== 150 ? `../site/portraits/${id}.png` : null;
function rr(c, x, y, w, h, r) { c.beginPath(); c.moveTo(x + r, y); c.arcTo(x + w, y, x + w, y + h, r); c.arcTo(x + w, y + h, x, y + h, r); c.arcTo(x, y + h, x, y, r); c.arcTo(x, y, x + w, y, r); c.closePath(); }
function wrapText(c, text, x, y, maxW, lh, maxLines) {
  const words = String(text).split(' '); let line = '', n = 0;
  for (let i = 0; i < words.length; i++) {
    const t = line ? line + ' ' + words[i] : words[i];
    if (c.measureText(t).width > maxW && line) {
      if (n === maxLines - 1) { while (c.measureText(line + '…').width > maxW && line.length) line = line.slice(0, -1); c.fillText(line + '…', x, y + n * lh); return n + 1; }
      c.fillText(line, x, y + n * lh); n++; line = words[i];
    } else line = t;
  }
  if (line) { c.fillText(line, x, y + n * lh); n++; }
  return n;
}
function drawPortrait(c, img, x, y, s, r, letter, col) {
  c.save(); rr(c, x, y, s, s, r); c.clip();
  if (img) { const sc = Math.max(s / img.width, s / img.height), w = img.width * sc, h = img.height * sc; c.drawImage(img, x + (s - w) / 2, y + (s - h) / 2, w, h); }
  else { c.fillStyle = col; c.fillRect(x, y, s, s); c.fillStyle = '#fff'; c.font = `900 ${Math.round(s * .45)}px Inter`; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText(letter, x + s / 2, y + s / 2 + 2); c.textAlign = 'left'; c.textBaseline = 'alphabetic'; }
  c.restore();
}
async function drawCard(m, me, res, tl) {
  try { await Promise.all(['900 64px Inter', '700 30px Inter', '400 24px Inter', '600 20px Inter'].map(f => document.fonts.load(f))); } catch (e) { }
  const S = 2, cv = document.createElement('canvas'); cv.width = 1200 * S; cv.height = 630 * S;
  const c = cv.getContext('2d'); c.scale(S, S);
  // фон и свечение
  c.fillStyle = CARD.bg; c.fillRect(0, 0, 1200, 630);
  const g = c.createRadialGradient(150, 60, 10, 150, 60, 640); g.addColorStop(0, 'rgba(255,138,61,.22)'); g.addColorStop(1, 'rgba(255,138,61,0)'); c.fillStyle = g; c.fillRect(0, 0, 1200, 630);
  c.fillStyle = CARD.acc; c.fillRect(0, 0, 1200, 6);
  const ruiner = res && res.ruiner, withR = !!res;
  const [pm, pr, logo] = await Promise.all([loadImg(portraitSrc(me.hero_id)), loadImg(ruiner ? portraitSrc(ruiner.p.hero_id) : null), loadImg('../site/logo-orange.png')]);
  const hero = heroName(me.hero_id), P = 48, ps = withR ? 140 : 168;
  drawPortrait(c, pm, P, 44, ps, 18, hero[0] || '?', '#b44a33');
  // заголовок
  const tx = P + ps + 32;
  c.fillStyle = CARD.acc; c.font = '700 18px Inter'; c.fillText(T('МОЙ МАТЧ В DOTA 2', 'MY DOTA 2 MATCH'), tx, 70);
  c.fillStyle = CARD.text; let hs = 64; c.font = `900 ${hs}px Inter`; while (c.measureText(hero).width > 640 && hs > 36) { hs -= 4; c.font = `900 ${hs}px Inter`; } c.fillText(hero, tx, 70 + hs + 4);
  const rad = isRad(me), won = m.radiant_win == null ? null : m.radiant_win === rad;
  c.font = '700 24px Inter'; c.fillStyle = won ? CARD.good : won === false ? CARD.bad : CARD.muted;
  const resTxt = won ? T('ПОБЕДА', 'WIN') : won === false ? T('ПОРАЖЕНИЕ', 'LOSS') : '—'; c.fillText(resTxt, tx, 70 + hs + 46);
  const dt = new Date((m.start_time || 0) * 1000), date = m.start_time ? dt.toLocaleDateString(LOCALE, { day: 'numeric', month: 'long', year: 'numeric' }) : '';
  c.font = '400 24px Inter'; c.fillStyle = CARD.muted; c.fillText(`  ·  ${T('Длительность', 'Duration')} ${clock(m.duration)}${date ? ' · ' + date : ''}`, tx + c.measureText(resTxt).width + 6, 70 + hs + 46);
  // оценка
  const sc = cardScore(me);
  if (sc != null) {
    c.textAlign = 'right'; c.font = '600 28px Inter'; c.fillStyle = CARD.muted; const tail = ' / 100', tw2 = c.measureText(tail).width;
    c.fillText(tail, 1200 - P, 130); c.font = '900 96px Inter'; c.fillStyle = CARD.acc; c.fillText(String(sc), 1200 - P - tw2, 130);
    c.font = '400 22px Inter'; c.fillStyle = CARD.text; c.fillText(sc >= 70 ? T('сильный матч', 'strong game') : sc >= 40 ? T('средний матч', 'average game') : T('слабый матч', 'weak game'), 1200 - P, 166); c.textAlign = 'left';
  }
  // цифры
  const top = withR ? 220 : 250, boxH = withR ? 230 : 270;
  c.fillStyle = CARD.panel; rr(c, P, top, 300, boxH, 16); c.fill();
  const stats = [['K / D / A', `${me.kills} / ${me.deaths} / ${me.assists}`], ['GPM', String(me.gold_per_min || '—')], ['XPM', String(me.xp_per_min || '—')], ['LH', String(me.last_hits || '—')]];
  stats.forEach(([l, v], i) => { const y = top + 44 + i * (boxH - 50) / 3.2; c.font = '400 20px Inter'; c.fillStyle = CARD.muted; c.fillText(l, P + 24, y); c.font = '700 30px Inter'; c.fillStyle = CARD.text; c.textAlign = 'right'; c.fillText(v, P + 276, y + 2); c.textAlign = 'left'; });
  // главное исправить / что получилось
  const notes = cardNotes(m, me, tl), nx = P + 300 + 28, nw = 1200 - P - nx;
  let ny = top + 8;
  const note = (txt, title, col) => {
    if (!txt) return; c.font = '700 17px Inter'; c.fillStyle = col; c.fillText(title, nx + 18, ny + 16);
    c.font = '400 23px Inter'; c.fillStyle = CARD.text; const n = wrapText(c, txt, nx + 18, ny + 48, nw - 24, 30, 2);
    c.fillStyle = col; c.fillRect(nx, ny, 4, 30 + n * 30); ny += 52 + n * 30;
  };
  note(notes.mistake, T('ГЛАВНОЕ ИСПРАВИТЬ', 'MAIN THING TO FIX'), CARD.bad);
  note(notes.good, T('ЧТО ПОЛУЧИЛОСЬ', 'WHAT WENT WELL'), CARD.good);
  if (!notes.mistake && !notes.good) { c.font = '400 24px Inter'; c.fillStyle = CARD.muted; wrapText(c, T('Чистый матч — главной ошибки не нашлось.', 'Clean game — no main mistake found.'), nx, ny + 30, nw, 30, 2); }
  // руинер
  if (withR) {
    const y = top + boxH + 18, h = 86;
    c.fillStyle = CARD.panel; rr(c, P, y, 1200 - 2 * P, h, 14); c.fill();
    if (ruiner) {
      c.fillStyle = CARD.bad; c.fillRect(P, y, 4, h);
      const rp = ruiner.p, rh = heroName(rp.hero_id); drawPortrait(c, pr, P + 22, y + 14, 58, 10, rh[0] || '?', '#5b7f45');
      const x0 = P + 22 + 58 + 18; c.font = '700 17px Inter'; c.fillStyle = CARD.bad; const t1 = T('РУИНЕР МАТЧА', 'MATCH RUINER') + '   '; c.fillText(t1, x0, y + 40);
      let x1 = x0 + c.measureText(t1).width; const nm = rp === me ? T('Вы', 'You') : (rp.personaname ? rp.personaname.trim() : T('Скрытый профиль', 'Private profile'));
      c.font = '900 28px Inter'; c.fillStyle = CARD.text; let nm2 = nm; while (c.measureText(nm2).width > 300 && nm2.length > 3) nm2 = nm2.slice(0, -2); if (nm2 !== nm) nm2 += '…'; c.fillText(nm2, x1, y + 40); x1 += c.measureText(nm2).width;
      c.font = '400 26px Inter'; c.fillStyle = CARD.muted; c.fillText('  ·  ' + rh, x1, y + 40);
      const why = ruiner.why.map(w => reasonShort(w)).join('  ·  '); c.font = '400 21px Inter'; c.fillStyle = CARD.muted; wrapText(c, why, x0, y + 70, 720, 26, 1);
      c.font = '900 40px Inter'; c.fillStyle = CARD.bad; c.textAlign = 'right'; c.fillText(`${rp.kills} / ${rp.deaths} / ${rp.assists}`, 1200 - P - 24, y + 58); c.textAlign = 'left';
    } else {
      c.fillStyle = CARD.good; c.fillRect(P, y, 4, h);
      c.font = '700 17px Inter'; c.fillStyle = CARD.good; const t1 = T('РУИНЕРА НЕТ', 'NO RUINER') + '   '; c.fillText(t1, P + 24, y + 52);
      c.font = '400 22px Inter'; c.fillStyle = CARD.muted; c.fillText(T('все пятеро сыграли не хуже обычного для своей роли', 'all five played at least as well as usual for their role'), P + 24 + c.measureText(t1).width + 30, y + 52);
    }
  }
  // подвал
  const fy = 600; if (logo) c.drawImage(logo, P, fy - 26, 34, 34);
  c.font = '900 24px Inter'; c.fillStyle = CARD.text; c.fillText('ROSHIQ', P + 44, fy); const lw = c.measureText('ROSHIQ').width;
  c.font = '400 19px Inter'; c.fillStyle = CARD.muted; c.fillText('  ·  ' + T('бесплатный помощник для Dota 2', 'free Dota 2 assistant'), P + 44 + lw, fy);
  c.textAlign = 'right'; c.font = '600 20px Inter'; c.fillStyle = CARD.acc; c.fillText('roshiq.ru', 1200 - P, fy); c.textAlign = 'left';
  return cv;
}
function reasonShort(x) {
  const r = Math.round;
  switch (x.key) {
    case 'deaths': return EN ? `${x.v} deaths` : `${x.v} ${plural(x.v, 'смерть', 'смерти', 'смертей')}`;
    case 'kda': return `KDA ${fx(x.v)}`;
    case 'kp': return `${T('участие в убийствах', 'kill participation')} ${pct0(x.v)}%`;
    case 'damage': return `${T('урон по героям', 'hero damage')} ${r(x.v)}/${T('мин', 'min')}`;
    case 'gpm': return `GPM ${r(x.v)}`;
    case 'xpm': return `XPM ${r(x.v)}`;
    case 'lh': return `${fx(x.v)} ${T('добиваний в минуту', 'last hits per minute')}`;
    case 'tower': return `${T('урон по строениям', 'building damage')} ${nf(r(x.v))}`;
    case 'assists': return `${x.v} ${T('помощи', 'assists')}`;
    case 'heal': return `${T('лечение', 'healing')} ${nf(r(x.v))}`;
    case 'stuns': return `${T('станы', 'stuns')} ${r(x.v)} ${T('сек', 's')}`;
    case 'wards': return `${x.v} ${T('вардов', 'wards')}`;
  }
  return x.key;
}
function cardShell() {
  return `<div class="card deep" id="shareCard"><h2>${T('Карточка матча', 'Match card')}</h2><div class="scWrap"><p class="verdict">${T('Рисую карточку…', 'Drawing the card…')}</p></div>
    <div class="cta"><button class="btn" id="scShare" type="button" hidden>${T('Поделиться', 'Share')}</button><button class="btn ghost" id="scCopy" type="button" hidden>${T('Скопировать', 'Copy')}</button><a class="btn ghost" id="scSave" hidden download>${T('Скачать', 'Download')}</a></div>
    <p class="legend">${T('Как кнопка «Поделиться» в программе ROSHIQ: оценка матча, главное, что исправить, и руинер твоей команды. Отправь в Telegram или Discord.', 'Like the Share button in the ROSHIQ app: match score, the main thing to fix and the ruiner of your team. Send it to Telegram or Discord.')}</p></div>`;
}
async function fillCard(m, me, res, tl) {
  const box = document.querySelector('#shareCard .scWrap'); if (!box) return;
  try {
    const cv = await drawCard(m, me, res, tl);
    const blob = await new Promise(r => cv.toBlob(r, 'image/png'));
    const url = URL.createObjectURL(blob), name = `roshiq-match-${m.match_id}.png`;
    box.innerHTML = `<img src="${url}" alt="${esc(T('Карточка матча', 'Match card'))}" width="1200" height="630">`;
    const save = document.getElementById('scSave'); save.href = url; save.download = name; save.hidden = false;
    const file = new File([blob], name, { type: 'image/png' });
    const sh = document.getElementById('scShare');
    if (navigator.canShare && navigator.canShare({ files: [file] })) { sh.hidden = false; sh.onclick = () => navigator.share({ files: [file], text: 'roshiq.ru' }).catch(() => { }); }
    const cp = document.getElementById('scCopy');
    if (window.ClipboardItem && navigator.clipboard && navigator.clipboard.write) { cp.hidden = false; cp.onclick = async () => { try { await navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]); cp.textContent = T('Скопировано — вставь в чат (Ctrl+V)', 'Copied — paste it into a chat (Ctrl+V)'); } catch (e) { cp.textContent = T('Не получилось, скачай картинку', 'Didn’t work, download the picture'); } }; }
  } catch (e) { box.innerHTML = `<p class="verdict">${T('Не получилось нарисовать карточку.', 'Could not draw the card.')}</p>`; }
}
