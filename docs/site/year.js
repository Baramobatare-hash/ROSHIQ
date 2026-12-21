// ROSHIQ · «Итоги года»: сводка игрока за календарный год по открытым матчам OpenDota и карточка для друзей.
(() => {
'use strict';
const $ = id => document.getElementById(id), EN = () => document.documentElement.lang === 'en', T = (r, e) => EN() ? e : r;
const API = 'https://api.opendota.com/api', LOC = () => EN() ? 'en-GB' : 'ru-RU';
const today = new Date(), YEAR = today.getMonth() >= 10 ? today.getFullYear() : today.getFullYear() - 1;
const nf = n => Math.round(n).toLocaleString(LOC()), dec = n => n.toLocaleString(LOC(), { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const plural = (n, a, b, c) => { n = Math.abs(Math.round(n)); const x = n % 100, y = n % 10; return x > 10 && x < 20 ? c : y === 1 ? a : y > 1 && y < 5 ? b : c; };
const games = n => nf(n) + ' ' + T(plural(n, 'игра', 'игры', 'игр'), n === 1 ? 'game' : 'games');
const clock = s => Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0');
const el = (tag, cls = '', text = '') => { const n = document.createElement(tag); if (cls) n.className = cls; n.textContent = text; return n; };
const date = (ts, o) => new Date(ts * 1000).toLocaleDateString(LOC(), o || { day: 'numeric', month: 'long' });
let names = {}, now = null, run = 0, me = null, blob = null, hits = null;
const hero = id => names[id] || '#' + id;

async function get(path) {
  const r = await fetch(API + path, { signal: AbortSignal.timeout(28000) });
  if (r.status === 429) throw Error(T('OpenDota просит подождать минуту. Попробуй чуть позже.', 'OpenDota asks to wait a minute. Try again shortly.'));
  if (!r.ok) throw Error(T('OpenDota сейчас не отвечает. Попробуй чуть позже.', 'OpenDota is not responding. Try again shortly.'));
  return r.json();
}
function parse(t) {
  if (/steamcommunity\.com\/id\//i.test(t)) return { vanity: true };
  if (!/^\d[\d\s]*$/.test(t) && !/(dotabuff|opendota|stratz|steamcommunity)\./i.test(t)) return null;
  const d = (t.match(/\d+/g) || []).join(''); if (!d) return null;
  let id = BigInt(d); const base = 76561197960265728n; if (id >= base) id -= base;
  return id > 0n && id < 4294967296n ? { id: String(id) } : null;
}

// --- подсчёт
function stats(rows) {
  const win = g => (g.player_slot < 128) === g.radiant_win, sum = (a, f) => a.reduce((x, g) => x + (f(g) || 0), 0);
  const a = rows.sort((x, y) => x.start_time - y.start_time), n = a.length, w = a.filter(win).length;
  const heroes = new Map(), months = Array.from({ length: 12 }, () => [0, 0]), days = new Map(), week = Array(7).fill(0), part = Array(4).fill(0);
  let streak = 0, best = 0, bestEnd = null;
  for (const g of a) {
    const d = new Date(g.start_time * 1000), ok = win(g), h = heroes.get(g.hero_id) || [0, 0];
    h[0]++; h[1] += ok; heroes.set(g.hero_id, h);
    const m = months[d.getMonth()]; m[0]++; m[1] += ok;
    const key = d.toDateString(), x = days.get(key) || [0, 0, g.start_time]; x[0]++; x[1] += ok; days.set(key, x);
    week[d.getDay()]++; part[Math.floor(d.getHours() / 6)]++;
    if (ok) { if (++streak > best) { best = streak; bestEnd = g; } } else streak = 0;
  }
  const top = [...heroes].map(([id, v]) => ({ id, n: v[0], w: v[1] })).sort((x, y) => y.n - x.n || y.w - x.w);
  const max = f => a.reduce((x, g) => !x || f(g) > f(x) ? g : x, null), kda = g => (g.kills + g.assists) / Math.max(1, g.deaths);
  return { n, w, wr: w * 100 / n, hours: sum(a, g => g.duration) / 3600, avg: sum(a, g => g.duration) / n,
    k: sum(a, g => g.kills), d: sum(a, g => g.deaths), a: sum(a, g => g.assists), top, months, week, part,
    day: [...days.values()].reduce((x, v) => !x || v[0] > x[0] ? v : x, null), best, bestEnd,
    kills: max(g => g.kills), long: max(g => g.duration), clean: max(kda), assists: max(g => g.assists), win };
}
function style(s) {
  const n = s.n, top = s.top[0], h = hero(top.id), avg = x => x / n;
  if (n < 10) return [T('Разминка', 'Warming up'), T('В этом году ты только присматривался к Доте.', 'You only tested the waters this year.')];
  if (n >= 30 && top.n / n >= .3) return [T('Верность одному герою', 'One true love'), T(`${h} — ${Math.round(top.n * 100 / n)}% всех твоих игр.`, `${h}: ${Math.round(top.n * 100 / n)}% of all your games.`)];
  if (n >= 50 && s.wr >= 56) return [T('Машина побед', 'Winning machine'), T(`${dec(s.wr)}% побед на дистанции в ${games(n)}.`, `${dec(s.wr)}% wins over ${games(n)}.`)];
  if (s.top.length >= 80) return [T('Мастер на все руки', 'Jack of all trades'), T(`${s.top.length} разных героев за год.`, `${s.top.length} different heroes in a year.`)];
  if (n >= 1200) return [T('Дота — второй дом', 'Dota is home'), T(`В среднем ${dec(n / 365)} игры в день.`, `${dec(n / 365)} games a day on average.`)];
  if (avg(s.a) >= 14) return [T('Душа команды', 'Heart of the team'), T(`${dec(avg(s.a))} помощи в среднем за игру.`, `${dec(avg(s.a))} assists per game.`)];
  if (avg(s.k) >= 9) return [T('Охотник', 'Hunter'), T(`${dec(avg(s.k))} убийства в среднем за игру.`, `${dec(avg(s.k))} kills per game.`)];
  if (avg(s.d) <= 4.5) return [T('Неуловимый', 'Hard to catch'), T(`Всего ${dec(avg(s.d))} смерти в среднем за игру.`, `Only ${dec(avg(s.d))} deaths per game.`)];
  if (s.part[0] / n >= .3) return [T('Ночной игрок', 'Night owl'), T(`${Math.round(s.part[0] * 100 / n)}% игр начались после полуночи.`, `${Math.round(s.part[0] * 100 / n)}% of games started after midnight.`)];
  if (s.avg >= 2580) return [T('До последнего трона', 'To the last Ancient'), T(`Средняя игра — ${clock(Math.round(s.avg))}.`, `Average game: ${clock(Math.round(s.avg))}.`)];
  return [T('Крепкий боец', 'Solid fighter'), T(`${dec(s.wr)}% побед и ${s.top.length} героев за год.`, `${dec(s.wr)}% wins with ${s.top.length} heroes.`)];
}

// --- страница
function draw() {
  $('yFound').replaceChildren();
  if (hits) {
    const box = el('section', 'hcard'); box.append(el('h2', '', T('Кто из них ты?', 'Which one is you?')));
    const list = el('div', 'yHits');
    for (const p of hits) { const b = el('button'); b.type = 'button'; b.append(el('b', '', p.personaname || p.account_id), el('small', '', 'ID ' + p.account_id)); b.onclick = () => { hits = null; load(String(p.account_id)); }; list.append(b); }
    box.append(list); $('yFound').append(box);
  }
  const out = $('yOut'); out.replaceChildren(); if (!now) return;
  const { s, name, id } = now, st = style(s), kda = (s.k + s.a) / Math.max(1, s.d);
  const left = el('div', 'yCol'), right = el('div', 'yCol');
  const card = (title, cls = '', to = out) => { const c = el('section', 'hcard ' + cls); if (title) c.append(el('h2', '', title)); to.append(c); return c; };
  const link = g => { const a = el('a', '', T('Разбор →', 'Review →')); a.href = `/app/?match=${g.match_id}&slot=${g.player_slot}${EN() ? '&lang=en' : ''}`; return a; };

  const a = card('', 'yMain'); a.append(el('div', 'eyebrow', name + ' · ' + YEAR), el('h2', 'yStyle', st[0]), el('p', 'yWhy', st[1]));
  const nums = el('div', 'yNums');
  const days = s.hours / 24;
  for (const [v, l] of [[nf(s.n), T(plural(s.n, 'матч', 'матча', 'матчей'), s.n === 1 ? 'match' : 'matches')], [nf(s.hours), T(plural(s.hours, 'час', 'часа', 'часов') + ' в игре', 'hours played') + (days >= 2 ? T(` · ${nf(days)} ${plural(days, 'сутки', 'суток', 'суток')}`, ` · ${nf(days)} days`) : '')], [dec(s.wr) + '%', T('побед', 'win rate')], [dec(kda), 'KDA']]) { const d = el('div'); d.append(el('b', '', v), el('span', '', l)); nums.append(d); }
  a.append(nums); out.append(left, right);

  const sh = card(T('Карточка для друзей', 'Card for friends'), 'yShare', left), pic = el('div', 'yPic'), cv = el('canvas'), acts = el('div', 'yActs'), note = el('small', 'yNote');
  cv.width = 1080; cv.height = 1350; pic.append(cv); note.setAttribute('role', 'status');
  const btn = (t, fn, ghost) => { const b = el('button', 'btn' + (ghost ? ' ghost' : ''), t); b.type = 'button'; b.onclick = fn; acts.append(b); return b; };
  const share = btn(T('Поделиться', 'Share'), async () => { try { await navigator.share({ files: [new File([blob], `ROSHIQ-${YEAR}.png`, { type: 'image/png' })], text: url }); } catch { } }); share.hidden = true;
  btn(T('Скачать картинку', 'Download image'), () => { if (!blob) return; const l = el('a'); l.href = URL.createObjectURL(blob); l.download = `ROSHIQ-${YEAR}.png`; l.click(); setTimeout(() => URL.revokeObjectURL(l.href), 20000); });
  const url = location.origin + '/year/?id=' + id;
  btn(T('Скопировать ссылку', 'Copy link'), async () => { try { await navigator.clipboard.writeText(url); note.textContent = T('Ссылка скопирована', 'Link copied'); } catch { note.textContent = url; } }, true);
  sh.append(pic, acts, note); paint(cv, st).then(b => { blob = b; share.hidden = !b || !navigator.canShare?.({ files: [new File([b], 'a.png', { type: 'image/png' })] }); });

  const h = card(T('Герои года', 'Heroes of the year'), 'yHeroes', right);
  for (const [i, x] of s.top.slice(0, 5).entries()) {
    const r = el('div', 'yHero'), img = new Image(); img.src = `/site/portraits/${x.id}.png`; img.alt = ''; img.loading = 'lazy'; img.onerror = () => img.remove();
    const t = el('span'); t.append(el('b', '', hero(x.id)), el('small', '', games(x.n))); const bar = el('i'); bar.style.setProperty('--w', x.n * 100 / s.top[0].n + '%');
    const p = Math.round(x.w * 100 / x.n); r.append(el('em', '', String(i + 1)), img, t, bar, el('strong', p >= 50 ? 'up' : 'down', p + '%')); h.append(r);
  }
  h.append(el('small', 'yNote', T(`Всего разных героев: ${s.top.length}. Справа — винрейт.`, `Different heroes: ${s.top.length}. Win rate on the right.`)));

  const m = card(T('Год по месяцам', 'Month by month'), 'yMonths', left), mx = Math.max(...s.months.map(x => x[0]), 1), g = el('div', 'yBars');
  s.months.forEach(([n, w], i) => { const c = el('div'), full = new Date(YEAR, i, 1).toLocaleDateString(LOC(), { month: 'long' }), p = n ? Math.round(w * 100 / n) : 0;
    const b = el('i', n ? p >= 50 ? 'up' : 'down' : ''); b.style.height = Math.max(n ? 4 : 1, n * 100 / mx) + '%'; const wrap = el('span'); wrap.append(b);
    c.title = `${full}: ${games(n)}` + (n ? ` · ${p}%` : ''); c.setAttribute('role', 'img'); c.setAttribute('aria-label', c.title); c.append(el('small', '', n ? String(n) : ''), wrap, el('small', '', new Date(YEAR, i, 1).toLocaleDateString(LOC(), { month: 'narrow' }))); g.append(c); });
  m.append(g, el('small', 'yNote', T('Высота — число игр. Зелёный — побед половина или больше.', 'Height: games played. Green: half or more were wins.')));

  const r = card(T('Рекорды года', 'Records of the year'), 'yRecords', right);
  const rec = (label, v, sub, m) => { const d = el('div'), t = el('span'); t.append(el('small', '', label), el('b', '', v), el('small', '', sub)); d.append(t); if (m) d.append(link(m)); r.append(d); };
  const on = g => hero(g.hero_id) + ' · ' + date(g.start_time);
  rec(T('Больше всего убийств', 'Most kills'), nf(s.kills.kills), on(s.kills), s.kills);
  rec(T('Больше всего помощи', 'Most assists'), nf(s.assists.assists), on(s.assists), s.assists);
  rec(T('Лучшая игра по KDA', 'Best KDA game'), `${s.clean.kills}/${s.clean.deaths}/${s.clean.assists}`, on(s.clean), s.clean);
  rec(T('Самый долгий матч', 'Longest match'), clock(s.long.duration), on(s.long), s.long);
  if (s.best > 1) rec(T('Серия побед', 'Win streak'), T(`${s.best} подряд`, `${s.best} in a row`), T('закончилась ', 'ended ') + date(s.bestEnd.start_time));
  rec(T('Самый игровой день', 'Busiest day'), games(s.day[0]), date(s.day[2]) + T(` · побед ${s.day[1]}`, ` · ${s.day[1]} won`));

  const hb = card(T('Когда ты играешь', 'When you play'), 'yHabits', left), wd = s.week.indexOf(Math.max(...s.week)), pt = s.part.indexOf(Math.max(...s.part));
  const wn = new Date(2024, 0, 7 + wd).toLocaleDateString(LOC(), { weekday: 'long' });
  hb.append(el('p', '', T(`Любимый день — ${wn}: ${games(s.week[wd])}.`, `Favourite day: ${wn}, ${games(s.week[wd])}.`)),
    el('p', '', T(`Чаще всего ты начинаешь игры ${['ночью, с 00 до 06', 'утром, с 06 до 12', 'днём, с 12 до 18', 'вечером, с 18 до 24'][pt]}: ${Math.round(s.part[pt] * 100 / s.n)}%.`, `You mostly start games ${['at night, 00–06', 'in the morning, 06–12', 'in the afternoon, 12–18', 'in the evening, 18–24'][pt]}: ${Math.round(s.part[pt] * 100 / s.n)}%.`)));
  out.append(el('p', 'yNote yFoot', T(`Открытые матчи с 1 января ${YEAR} года по данным OpenDota, вместе с Turbo. Ивентовые игры не считаем. Время — твоего устройства.`, `Public matches since 1 January ${YEAR}, OpenDota data, Turbo included. Event games are excluded. Times are in your time zone.`)));
}

// --- картинка 1080×1350
const image = src => new Promise(ok => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => ok(null); i.src = src; });
async function paint(cv, st) {
  const { s, name } = now, c = cv.getContext('2d'), F = (w, px) => `${w} ${px}px Inter, system-ui, sans-serif`;
  const [bg, logo, ...por] = await Promise.all([image('/site/dota-heroes.jpg'), image('/site/logo-orange.png'), ...s.top.slice(0, 3).map(x => image(`/site/portraits/${x.id}.png`)), document.fonts?.load(F(900, 40)).catch(() => 0)]);
  const fit = (t, x, y, w, weight, px) => { while (px > 22) { c.font = F(weight, px); if (c.measureText(t).width <= w) break; px -= 2; } while (c.measureText(t).width > w && t.length > 2) t = t.replace(/…$/, '').slice(0, -1) + '…'; c.fillText(t, x, y); };
  const cover = (i, x, y, w, h) => { const k = Math.max(w / i.width, h / i.height), W = w / k, H = h / k; c.drawImage(i, (i.width - W) / 2, (i.height - H) / 2, W, H, x, y, w, h); };
  const box = (x, y, w, h, r) => { c.beginPath(); c.roundRect(x, y, w, h, r); };
  c.fillStyle = '#060606'; c.fillRect(0, 0, 1080, 1350);
  if (bg) { cover(bg, 0, 0, 1080, 620); const g = c.createLinearGradient(0, 0, 0, 620); g.addColorStop(0, '#060606b0'); g.addColorStop(1, '#060606'); c.fillStyle = g; c.fillRect(0, 0, 1080, 621); }
  if (logo) c.drawImage(logo, 64, 56, 64, 64);
  c.textBaseline = 'alphabetic'; c.fillStyle = '#fff'; c.font = F(900, 38); c.fillText('ROSHIQ', 144, 102);
  c.textAlign = 'right'; c.fillStyle = '#ff8a3d'; c.font = F(800, 34); c.fillText('Dota 2 · ' + YEAR, 1016, 101); c.textAlign = 'left';
  c.fillStyle = '#d8d5d2'; fit(name, 64, 208, 952, 700, 40);
  c.fillStyle = '#fff'; fit(st[0], 64, 292, 952, 900, 84);
  c.fillStyle = '#ff9d5c'; fit(st[1], 64, 350, 952, 600, 34);
  const kda = (s.k + s.a) / Math.max(1, s.d);
  [[nf(s.n), T(plural(s.n, 'матч', 'матча', 'матчей'), s.n === 1 ? 'match' : 'matches')], [nf(s.hours), T(plural(s.hours, 'час', 'часа', 'часов') + ' в игре', 'hours')], [dec(s.wr) + '%', T('побед', 'win rate')], [dec(kda), 'KDA']].forEach(([v, l], i) => {
    const x = 64 + i * 242; c.fillStyle = '#121214e6'; box(x, 400, 226, 158, 20); c.fill(); c.strokeStyle = '#ffffff1f'; c.lineWidth = 2; c.stroke();
    c.fillStyle = i === 2 ? s.wr >= 50 ? '#74e5aa' : '#ff897f' : '#fff'; fit(v, x + 22, 478, 184, 900, 56); c.fillStyle = '#b9b5b1'; fit(l, x + 22, 526, 184, 600, 26); });
  c.fillStyle = '#fff'; c.font = F(800, 34); c.fillText(T('Герои года', 'Heroes of the year'), 64, 632);
  s.top.slice(0, 3).forEach((x, i) => { const X = 64 + i * 323, W = 306; c.save(); box(X, 660, W, 172, 18); c.clip(); c.fillStyle = '#19191c'; c.fillRect(X, 660, W, 172); if (por[i]) cover(por[i], X, 660, W, 172); c.restore();
    c.fillStyle = '#fff'; fit(hero(x.id), X, 878, W, 800, 32); c.fillStyle = '#b9b5b1'; fit(games(x.n) + ' · ' + Math.round(x.w * 100 / x.n) + '%', X, 916, W, 600, 27); });
  const on = g => hero(g.hero_id);
  const list = [[T('Больше всего убийств', 'Most kills'), `${s.kills.kills} · ${on(s.kills)}`], [T('Лучшая игра', 'Best game'), `${s.clean.kills}/${s.clean.deaths}/${s.clean.assists} · ${on(s.clean)}`], [T('Самый долгий матч', 'Longest match'), `${clock(s.long.duration)} · ${on(s.long)}`], [T('Серия побед', 'Win streak'), T(`${s.best} подряд`, `${s.best} in a row`)]];
  c.fillStyle = '#121214'; box(64, 952, 952, 276, 22); c.fill(); c.strokeStyle = '#ffffff1a'; c.stroke();
  list.forEach(([l, v], i) => { const y = 1008 + i * 62; c.fillStyle = '#b9b5b1'; c.font = F(600, 29); c.fillText(l, 94, y); c.textAlign = 'right'; c.fillStyle = '#fff'; fit(v, 986, y, 520, 800, 31); c.textAlign = 'left'; });
  c.fillStyle = '#ff8a3d'; c.font = F(800, 34); c.fillText('roshiq.ru/year', 64, 1296);
  c.textAlign = 'right'; c.fillStyle = '#b9b5b1'; c.font = F(600, 28); c.fillText(T('Узнай свои итоги', 'Get your own recap'), 1016, 1295); c.textAlign = 'left';
  cv.setAttribute('role', 'img'); cv.setAttribute('aria-label', `${name}: ${st[0]}. ${games(s.n)}, ${dec(s.wr)}%`);
  return new Promise(ok => cv.toBlob(ok, 'image/png'));
}

async function load(id, push = true) {
  const n = ++run, st = $('yStatus'); now = null; blob = null; hits = null; draw();
  st.textContent = T('Собираю твой год…', 'Collecting your year…');
  if (push) history.pushState(null, '', '?id=' + id + (EN() ? '&lang=en' : ''));
  try {
    const from = new Date(YEAR, 0, 1).getTime() / 1000, to = new Date(YEAR + 1, 0, 1).getTime() / 1000, days = Math.ceil((Date.now() / 1000 - from) / 86400) + 1;
    const q = ['match_id', 'hero_id', 'kills', 'deaths', 'assists', 'duration', 'player_slot', 'radiant_win', 'start_time', 'game_mode', 'lobby_type'].map(f => 'project=' + f).join('&');
    const [p, rows] = await Promise.all([get('/players/' + id).catch(() => null), get(`/players/${id}/matches?significant=0&date=${days}&${q}`), heroes]);
    if (n !== run) return;
    const good = (Array.isArray(rows) ? rows : []).filter(g => g.game_mode !== 19 && g.lobby_type !== 12 && typeof g.radiant_win === 'boolean' && g.duration > 0 && g.hero_id && g.start_time >= from && g.start_time < to);
    if (!good.length) { st.textContent = T(`Открытых матчей за ${YEAR} год нет. В Dota 2 включи «Общедоступная история матчей» и загляни после пары игр.`, `No public matches in ${YEAR}. Turn on “Expose Public Match Data” in Dota 2 and come back after a few games.`); return; }
    now = { id, name: p?.profile?.personaname || T('Игрок ', 'Player ') + id, s: stats(good) }; st.textContent = ''; draw(); title();
    if (window.ym) try { ym(114137127, 'reachGoal', 'year'); } catch { }
    if (push) $('yOut').scrollIntoView({ behavior: matchMedia('(prefers-reduced-motion:reduce)').matches ? 'auto' : 'smooth', block: 'start' });
  } catch (e) { if (n === run) st.textContent = e.name === 'TimeoutError' ? T('OpenDota долго не отвечает. Попробуй ещё раз.', 'OpenDota is slow to respond. Try again.') : e.message; }
}
async function submit() {
  const t = $('yq').value.trim(), a = parse(t), st = $('yStatus');
  if (!t) return $('yq').focus();
  if (a?.vanity) { st.textContent = T('Нужна ссылка с цифрами, ID в Dota или ник.', 'Use a link with digits, a Dota ID or a nickname.'); return; }
  if (a) return load(a.id);
  if (t.length < 3) { st.textContent = T('Ник — минимум 3 символа.', 'Nickname: at least 3 characters.'); return; }
  const n = ++run; now = null; hits = null; draw(); st.textContent = T('Ищу игроков…', 'Searching players…');
  try { const r = await get('/search?q=' + encodeURIComponent(t)); if (n !== run) return; hits = r.filter(p => p.account_id).slice(0, 12); st.textContent = hits.length ? '' : T('Никого не нашлось. Вставь ID или ссылку.', 'Nobody found. Paste an ID or link.'); if (!hits.length) hits = null; draw(); }
  catch (e) { if (n === run) st.textContent = e.message; }
}
function title() { document.title = (now ? now.name + ' · ' : '') + T(`Итоги ${YEAR} года в Dota 2 · ROSHIQ`, `Dota 2 ${YEAR} in review · ROSHIQ`); }
function words() {
  $('yTitle').textContent = T(`Твой ${YEAR} год в Dota 2`, `Your ${YEAR} in Dota 2`);
  $('yq').placeholder = T('ID в Dota, ссылка на профиль или ник', 'Dota ID, profile link or nickname'); $('yq').setAttribute('aria-label', $('yq').placeholder);
  $('yMine').hidden = !me || now?.id === me; title(); draw();
}
const heroes = get('/constants/heroes').then(j => { for (const k in j) names[j[k].id] = j[k].localized_name; }).catch(() => { });
$('yForm').onsubmit = e => { e.preventDefault(); submit(); };
$('yMine').onclick = () => load(me);
document.addEventListener('langchange', words); words();
const fromUrl = () => { const id = new URLSearchParams(location.search).get('id'); return /^[1-9]\d{0,9}$/.test(id || '') ? id : null; };
window.addEventListener('popstate', () => { const id = fromUrl(); if (id) load(id, false); else { run++; now = null; hits = null; words(); $('yStatus').textContent = ''; } });
const first = fromUrl(); if (first) load(first, false);
if (location.search.includes('login=failed')) $('yStatus').textContent = T('Вход не завершён. Попробуй ещё раз или вставь ID.', 'Sign-in failed. Try again or paste your ID.');
fetch('/event-api/account', { cache: 'no-store' }).then(r => r.ok ? r.json() : null).then(u => { if (!u) return; me = u.id; $('yLogin').hidden = true; if (!first && !now) load(me, false); $('yMine').hidden = now?.id === me || !first; }).catch(() => { });
})();
