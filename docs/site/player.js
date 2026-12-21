// ROSHIQ · поиск игрока и публичный профиль: только прошедшие матчи открытых профилей (данные OpenDota).
(() => {
  const $ = id => document.getElementById(id);
  const EN = () => document.documentElement.lang === 'en';
  const T = (ru, en) => EN() ? en : ru;
  const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const API = 'https://api.opendota.com/api';
  const AV = /^https:\/\/(?:avatars(?:\.(?:akamai|fastly))?\.steamstatic\.com|avatars\.steamusercontent\.com|steamcdn-a\.akamaihd\.net|cdn\.cloudflare\.steamstatic\.com)\//i;
  const RANKS = ['Рекрут', 'Страж', 'Рыцарь', 'Герой', 'Легенда', 'Властелин', 'Божество', 'Титан'], RANKS_EN = ['Herald', 'Guardian', 'Crusader', 'Archon', 'Legend', 'Ancient', 'Divine', 'Immortal'];
  let names = {}, slugs = {}, found = null, prof = null, run = 0;

  const rank = (t, lb) => { if (!t) return ''; const m = Math.floor(t / 10) - 1, s = t % 10; const n = (EN() ? RANKS_EN : RANKS)[m]; return n ? n + (m === 7 ? (lb ? ' #' + lb : '') : s ? ' ' + 'I II III IV V'.split(' ')[s - 1] : '') : ''; };
  const img = id => id ? `/site/portraits/${id}.png` : '/site/logo-orange.png';
  const hn = id => names[id] || '#' + id;
  const win = g => (g.player_slot < 128) === g.radiant_win;
  const av = (src, name) => src && AV.test(src) ? `<img class="av" data-l="${esc((Array.from(name || '?')[0] || '?').toUpperCase())}" src="${esc(src)}" alt="" referrerpolicy="no-referrer" loading="lazy">` : `<span class="av">${esc((Array.from(name || '?')[0] || '?').toUpperCase())}</span>`;
  const ago = ts => { if (!ts) return ''; const d = Math.floor((Date.now() / 1000 - ts) / 86400); if (d < 1) return T('сегодня', 'today'); if (d < 2) return T('вчера', 'yesterday'); if (d < 31) return T(d + ' дн. назад', d + ' days ago'); return new Date(ts * 1000).toLocaleDateString(EN() ? 'en-GB' : 'ru-RU', { day: 'numeric', month: 'long', year: 'numeric' }); };
  const dur = s => Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0');

  document.addEventListener('error', e => { const i = e.target; if (!i.matches || !i.matches('img.av')) return; const s = document.createElement('span'); s.className = 'av'; s.textContent = i.dataset.l || '?'; i.replaceWith(s); }, true);

  function parseAccount(t) {
    t = (t || '').trim(); if (!t) return null;
    if (/steamcommunity\.com\/id\//i.test(t)) return { vanity: true };
    if (!/^\d[\d\s]*$/.test(t) && !/(dotabuff|opendota|stratz|steamcommunity)\./i.test(t)) return null;
    const d = (t.match(/\d+/g) || []).join(''); if (!d) return null;
    let id = BigInt(d); const base = 76561197960265728n; if (id >= base) id -= base;
    return id > 0n && id < 4294967296n ? { id: id.toString() } : null;
  }
  async function get(path) {
    const r = await fetch(API + path, { signal: AbortSignal.timeout(20000) });
    if (r.status === 429) throw Error(T('OpenDota просит подождать минуту — слишком много запросов.', 'OpenDota asks to wait a minute — too many requests.'));
    if (!r.ok) throw Error(T('OpenDota ответила ошибкой ', 'OpenDota returned error ') + r.status);
    return r.json();
  }

  function drawFound() {
    if (!found) { $('found').innerHTML = ''; return; }
    $('found').innerHTML = `<div class="cbox"><h2>${T('Найденные игроки', 'Players found')}</h2><div class="flist">` + found.map(p =>
      `<a class="fitem" href="?id=${p.account_id}" data-id="${p.account_id}">${av(p.avatarfull, p.personaname)}<span><b>${esc(p.personaname || p.account_id)}</b><small>ID ${p.account_id}${p.last_match_time ? ' · ' + T('играл ', 'played ') + ago(Date.parse(p.last_match_time) / 1000) : ''}</small></span></a>`).join('') +
      `</div><p class="cnote">${T('Ник в Dota может быть у многих. Сверь аватар и дату последней игры.', 'Many players can share a nickname. Check the avatar and last game date.')}</p></div>`;
    for (const a of $('found').querySelectorAll('.fitem')) a.onclick = e => { e.preventDefault(); open(a.dataset.id); };
  }

  function drawProfile() {
    if (!prof) { $('result').innerHTML = ''; return; }
    const { id, p, wl, rows, heroes } = prof, name = (p.profile && p.profile.personaname) || T('Игрок ', 'Player ') + id;
    const total = (wl.win || 0) + (wl.lose || 0), wr = total ? Math.round(100 * wl.win / total) : null;
    const r20 = rows.length ? Math.round(100 * rows.filter(win).length / rows.length) : null;
    const kda = rows.length ? (rows.reduce((a, g) => a + g.kills + g.assists, 0) / Math.max(1, rows.reduce((a, g) => a + g.deaths, 0))).toFixed(1) : '—';
    const r = rank(p.rank_tier, p.leaderboard_rank);
    const share = location.origin + '/player.html?id=' + id;
    let html = `<div class="cbox"><div class="ph">${av(p.profile && p.profile.avatarfull, name)}<div><h2>${esc(name)}</h2><small>${esc(r || T('Ранг скрыт или неизвестен', 'Rank hidden or unknown'))} · ID ${id}${rows[0] ? ' · ' + T('последняя игра ', 'last game ') + ago(rows[0].start_time) : ''}</small></div></div>
<div class="kp"><div><b>${total ? total.toLocaleString(EN() ? 'en-GB' : 'ru-RU') : '—'}</b><small>${T('матчей всего', 'matches total')}</small></div><div><b class="${wr >= 50 ? 'g' : ''}">${wr == null ? '—' : wr + '%'}</b><small>${T('винрейт за всё время', 'all-time win rate')}</small></div><div><b class="${r20 >= 50 ? 'g' : ''}">${r20 == null ? '—' : r20 + '%'}</b><small>${T(`побед в последних ${rows.length}`, `wins in last ${rows.length}`)}</small></div><div><b>${kda}</b><small>${T('KDA в последних матчах', 'KDA in recent games')}</small></div></div>
<div class="pacts"><a class="btn" href="/compare.html?b=${id}${EN() ? '&lang=en' : ''}">${T('Сравнить со мной', 'Compare with me')}</a><a class="btn ghost" href="/year/?id=${id}${EN() ? '&lang=en' : ''}">${T('Итоги года', 'Year in review')}</a><a class="btn ghost" href="https://www.dotabuff.com/players/${id}" target="_blank" rel="noopener">Dotabuff</a><button class="btn ghost" type="button" id="copyP">${T('Скопировать ссылку', 'Copy link')}</button></div></div>`;
    if (heroes.length) html += `<div class="cbox"><h2>${T('Любимые герои', 'Favourite heroes')}</h2><div class="ph-heroes">` + heroes.map(h => {
      const s = slugs[h.hero_id], inner = `<img src="${img(h.hero_id)}" alt="" loading="lazy"><span><b>${esc(hn(h.hero_id))}</b><small>${T(`${h.games} игр · ${Math.round(100 * h.win / h.games)}% побед`, `${h.games} games · ${Math.round(100 * h.win / h.games)}% wins`)}</small></span>`;
      return s ? `<a class="ch" href="/heroes/${s}/">${inner}</a>` : `<div class="ch">${inner}</div>`;
    }).join('') + `</div><p class="cnote">${T('За всё время, по числу сыгранных матчей.', 'All time, by matches played.')}</p></div>`;
    if (rows.length) html += `<div class="cbox"><h2>${T('Последние матчи', 'Recent matches')}</h2><div class="mtw"><table class="mt"><thead><tr><th>${T('Герой', 'Hero')}</th><th>${T('Итог', 'Result')}</th><th>K/D/A</th><th class="hide">${T('Длительность', 'Duration')}</th><th class="hide">${T('Когда', 'When')}</th><th></th></tr></thead><tbody>` + rows.map(g =>
      `<tr><td><span class="h"><img src="${img(g.hero_id)}" alt="${esc(hn(g.hero_id))}" loading="lazy"><span class="hnm">${esc(hn(g.hero_id))}</span></span></td><td class="${win(g) ? 'w' : 'l'}">${win(g) ? T('Победа', 'Win') : T('Поражение', 'Loss')}</td><td>${g.kills}/${g.deaths}/${g.assists}</td><td class="hide">${dur(g.duration)}</td><td class="hide"><small>${ago(g.start_time)}</small></td><td><a href="/app/?match=${g.match_id}&amp;slot=${g.player_slot}${EN() ? '&amp;lang=en' : ''}">${T('Разбор', 'Review')}</a></td></tr>`).join('') +
      `</tbody></table></div></div>`;
    else html += `<div class="cbox"><p class="cnote">${T('Открытых матчей нет. Игроку нужно включить в Dota 2 «Общедоступную историю матчей».', 'No public matches. The player needs to turn on “Expose Public Match Data” in Dota 2.')}</p></div>`;
    $('result').innerHTML = html;
    $('copyP').onclick = async () => { try { await navigator.clipboard.writeText(share); $('copyP').textContent = T('Ссылка скопирована', 'Link copied'); } catch (e) { prompt('', share); } };
  }

  async function open(id, push = true) {
    const n = ++run, st = $('status');
    if (push) { found = null; drawFound(); }
    if (push) history.pushState(null, '', '?id=' + id + (EN() ? '&lang=en' : ''));
    st.textContent = T('Загружаю профиль из OpenDota…', 'Loading the profile from OpenDota…'); $('result').innerHTML = '';
    try {
      const [p, wl, rows, hs] = await Promise.all([get(`/players/${id}`), get(`/players/${id}/wl`).catch(() => ({})), get(`/players/${id}/matches?limit=20&${['match_id','hero_id','kills','deaths','assists','duration','player_slot','radiant_win','start_time'].map(f => 'project=' + f).join('&')}`).catch(() => []), get(`/players/${id}/heroes`).catch(() => [])]);
      if (n !== run) return;
      if (!p || !p.profile) { st.textContent = T('Такого профиля нет в OpenDota или он закрыт.', 'This profile is not on OpenDota or is private.'); return; }
      prof = { id, p, wl: wl || {}, rows: (Array.isArray(rows) ? rows : []).filter(g => typeof g.radiant_win === 'boolean' && g.duration).sort((a, b) => b.start_time - a.start_time).slice(0, 20), heroes: (Array.isArray(hs) ? hs : []).filter(h => h.games > 0).sort((a, b) => b.games - a.games).slice(0, 8) };
      st.textContent = ''; drawProfile();
      document.title = (p.profile.personaname || id) + ' — ' + T('профиль Dota 2', 'Dota 2 profile') + ' · ROSHIQ';
      if (window.ym) try { ym(114137127, 'reachGoal', 'player'); } catch (e) { }
    } catch (e) { if (n === run) st.textContent = e.message || T('Не удалось загрузить данные.', 'Could not load data.'); }
  }

  async function search() {
    const q = $('q').value.trim(), st = $('status'), a = parseAccount(q);
    if (!q) { st.textContent = T('Введи ник, ID в Dota или ссылку на профиль.', 'Enter a nickname, Dota ID or profile link.'); return; }
    if (a && a.vanity) { st.textContent = T('Ссылка вида steamcommunity.com/id/… не подходит — нужна ссылка с цифрами, ID в Dota или ник.', 'A steamcommunity.com/id/… link won’t work — use a link with digits, a Dota ID or a nickname.'); return; }
    found = null; drawFound();
    if (a) return open(a.id);
    if (q.length < 3) { st.textContent = T('Ник — минимум 3 символа.', 'Nickname: at least 3 characters.'); return; }
    const n = ++run; prof = null; drawProfile(); $('go').disabled = true; st.textContent = T('Ищу игроков…', 'Searching players…');
    try {
      const r = await get('/search?q=' + encodeURIComponent(q));
      if (n !== run) return;
      found = (Array.isArray(r) ? r : []).filter(p => p.account_id).slice(0, 24);
      st.textContent = found.length ? '' : T('Никого не нашлось. Попробуй точный ник или вставь ID.', 'Nobody found. Try the exact nickname or paste an ID.');
      if (!found.length) found = null; drawFound();
    } catch (e) { if (n === run) st.textContent = e.message || T('Поиск не удался.', 'Search failed.'); }
    finally { $('go').disabled = false; }
  }

  function ph() { for (const i of document.querySelectorAll('[data-en-placeholder]')) { if (!i.dataset.ruPlaceholder) i.dataset.ruPlaceholder = i.placeholder; i.placeholder = EN() ? i.dataset.enPlaceholder : i.dataset.ruPlaceholder; } }
  ph(); document.addEventListener('langchange', () => { ph(); drawFound(); drawProfile(); });
  $('form').addEventListener('submit', e => { e.preventDefault(); search(); });
  fetch(API + '/constants/heroes').then(r => r.json()).then(j => { for (const k in j) { names[j[k].id] = j[k].localized_name; slugs[j[k].id] = String(j[k].localized_name).toLowerCase().replace(/['’]/g, '').replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, ''); } drawProfile(); }).catch(() => { });
  const fromUrl = () => { const id = new URLSearchParams(location.search).get('id'); if (/^[1-9]\d{0,9}$/.test(id || '')) { $('q').value = id; open(id, false); } else { prof = null; drawProfile(); const q = new URLSearchParams(location.search).get('q'); if (q && !$('q').value) { $('q').value = q.slice(0, 200); search(); } } };
  window.addEventListener('popstate', fromUrl); fromUrl();
})();
