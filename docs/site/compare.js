// ROSHIQ · сравнение двух игроков по прошедшим матчам (данные OpenDota, только публичные профили).
(() => {
  const $ = id => document.getElementById(id);
  const EN = () => document.documentElement.lang === 'en';
  const T = (ru, en) => EN() ? en : ru;
  const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const nf = (n, d = 0) => (Math.round(n * 10 ** d) / 10 ** d).toLocaleString(EN() ? 'en-GB' : 'ru-RU', { minimumFractionDigits: d, maximumFractionDigits: d });
  const API = 'https://api.opendota.com/api';
  const N = 50;
  const FIELDS = ['match_id', 'hero_id', 'kills', 'deaths', 'assists', 'gold_per_min', 'xp_per_min', 'last_hits', 'hero_damage', 'duration', 'player_slot', 'radiant_win', 'start_time'];
  let names = {}, last = null;

  document.addEventListener('error', e => { const i = e.target; if (!i.matches || !i.matches('img.av')) return; const s = document.createElement('span'); s.className = 'av'; s.textContent = i.dataset.l || '?'; i.replaceWith(s); }, true);
  function parseAccount(t) {
    t = (t || '').trim(); if (!t) return null;
    if (/steamcommunity\.com\/id\//i.test(t)) return { vanity: true };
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
  const win = g => (g.player_slot < 128) === g.radiant_win;
  const avg = (rows, f) => { const v = rows.map(f).filter(Number.isFinite); return v.length ? v.reduce((a, b) => a + b, 0) / v.length : NaN; };

  async function player(id) {
    const q = FIELDS.map(f => 'project=' + f).join('&');
    const [p, rows] = await Promise.all([get(`/players/${id}`).catch(() => ({})), get(`/players/${id}/matches?limit=${N}&${q}`)]);
    const games = (Array.isArray(rows) ? rows : []).filter(g => g.duration >= 600 && typeof g.radiant_win === 'boolean');
    const by = {};
    for (const g of games) { const h = by[g.hero_id] = by[g.hero_id] || { id: g.hero_id, n: 0, w: 0 }; h.n++; if (win(g)) h.w++; }
    return {
      id, name: (p.profile && p.profile.personaname) || (T('Игрок ', 'Player ') + id), avatar: p.profile && p.profile.avatarfull, rank: p.rank_tier,
      n: games.length,
      stats: {
        wr: games.length ? 100 * games.filter(win).length / games.length : NaN,
        kda: avg(games, g => (g.kills + g.assists) / Math.max(1, g.deaths)),
        k: avg(games, g => g.kills), d: avg(games, g => g.deaths), a: avg(games, g => g.assists),
        gpm: avg(games, g => g.gold_per_min), xpm: avg(games, g => g.xp_per_min),
        lh: avg(games, g => g.last_hits), dmg: avg(games, g => g.hero_damage),
      },
      heroes: Object.values(by).sort((a, b) => b.n - a.n || b.w - a.w).slice(0, 3),
    };
  }

  // [ключ, подпись, знаков после запятой, меньше — лучше]
  const ROWS = [['wr', ['Винрейт', 'Win rate'], 0, false, '%'], ['kda', ['KDA', 'KDA'], 1, false], ['k', ['Убийства', 'Kills'], 1, false], ['d', ['Смерти', 'Deaths'], 1, true], ['a', ['Помощь', 'Assists'], 1, false],
    ['gpm', ['Золото в минуту', 'Gold per minute'], 0, false], ['xpm', ['Опыт в минуту', 'Experience per minute'], 0, false], ['lh', ['Добивания', 'Last hits'], 0, false], ['dmg', ['Урон по героям', 'Hero damage'], 0, false]];
  const RANKS = ['Рекрут', 'Страж', 'Рыцарь', 'Герой', 'Легенда', 'Властелин', 'Божество', 'Титан'], RANKS_EN = ['Herald', 'Guardian', 'Crusader', 'Archon', 'Legend', 'Ancient', 'Divine', 'Immortal'];
  const rank = t => { if (!t) return ''; const m = Math.floor(t / 10) - 1, s = t % 10; const n = (EN() ? RANKS_EN : RANKS)[m]; return n ? n + (m < 7 && s ? ' ' + 'I II III IV V'.split(' ')[s - 1] : '') : ''; };
  const img = id => id ? `/site/portraits/${id}.png` : '/site/logo-orange.png';

  function head(p, cls) {
    const av = p.avatar ? `<img class="av" data-l="${esc((p.name || '?').slice(0, 1).toUpperCase())}" src="${esc(p.avatar)}" alt="" referrerpolicy="no-referrer">` : `<span class="av">${esc((p.name || '?').slice(0, 1).toUpperCase())}</span>`;
    return `<div class="who ${cls}">${av}<div><b>${esc(p.name)}</b><small>${esc(rank(p.rank))}${p.rank ? ' · ' : ''}${T(`${p.n} матчей`, `${p.n} matches`)}</small></div></div>`;
  }
  function render() {
    if (!last) return;
    const [A, B, peer] = last;
    let aw = 0, bw = 0;
    const rows = ROWS.map(([k, l, d, low, unit]) => {
      const a = A.stats[k], b = B.stats[k];
      if (!Number.isFinite(a) || !Number.isFinite(b)) return '';
      const aBetter = low ? a < b : a > b, bBetter = low ? b < a : b > a;
      if (aBetter) aw++; if (bBetter) bw++;
      const max = Math.max(a, b) || 1;
      return `<div class="crow"><span class="cv ${aBetter ? 'win' : ''}">${nf(a, d)}${unit || ''}</span><span class="cbar l"><i style="width:${Math.round(100 * a / max)}%"></i></span><span class="cl">${esc(T(l[0], l[1]))}</span><span class="cbar r"><i style="width:${Math.round(100 * b / max)}%"></i></span><span class="cv ${bBetter ? 'win' : ''}">${nf(b, d)}${unit || ''}</span></div>`;
    }).join('');
    const verdict = aw === bw ? T(`Ничья: по ${aw} показателям у каждого`, `A draw: ${aw} stats each`) : T(`${esc(aw > bw ? A.name : B.name)} лучше в ${Math.max(aw, bw)} из ${aw + bw} показателей`, `${esc(aw > bw ? A.name : B.name)} is ahead in ${Math.max(aw, bw)} of ${aw + bw} stats`);
    const heroes = p => p.heroes.map(h => `<div class="ch"><img src="${img(h.id)}" alt="" loading="lazy"><span><b>${esc(names[h.id] || '#' + h.id)}</b><small>${T(`${h.n} игр · ${Math.round(100 * h.w / h.n)}% побед`, `${h.n} games · ${Math.round(100 * h.w / h.n)}% won`)}</small></span></div>`).join('') || `<small>${T('нет данных', 'no data')}</small>`;
    let together = '';
    if (peer && (peer.with_games || peer.against_games)) {
      const wg = peer.with_games || 0, ww = peer.with_win || 0, ag = peer.against_games || 0, aww = peer.against_win || 0;
      together = `<div class="cbox"><h2>${T('Вы вместе', 'You together')}</h2><div class="tog">`
        + (wg ? `<div><b>${Math.round(100 * ww / wg)}%</b><small>${T(`побед в одной команде · ${wg} игр`, `wins on the same team · ${wg} games`)}</small></div>` : '')
        + (ag ? `<div><b>${aww}–${ag - aww}</b><small>${T(`друг против друга: победы ${esc(A.name)} — победы ${esc(B.name)}`, `head to head: ${esc(A.name)} wins — ${esc(B.name)} wins`)}</small></div>` : '')
        + `</div><p class="cnote">${T('За всё время по данным OpenDota.', 'All time, OpenDota data.')}</p></div>`;
    } else together = `<div class="cbox"><h2>${T('Вы вместе', 'You together')}</h2><p class="cnote">${T('Общих матчей в OpenDota не нашлось.', 'No shared matches found on OpenDota.')}</p></div>`;
    const share = location.origin + '/compare.html?a=' + A.id + '&b=' + B.id;
    $('result').innerHTML = `<div class="cbox"><div class="heads">${head(A, 'a')}<span class="vs">VS</span>${head(B, 'b')}</div><p class="verdict">${verdict}</p>${rows}<p class="cnote">${T(`Последние ${N} матчей каждого игрока, без матчей короче 10 минут. Средние значения за матч.`, `Each player's last ${N} matches, games under 10 minutes left out. Averages per match.`)}</p></div>`
      + together
      + `<div class="cbox"><h2>${T('Любимые герои', 'Favourite heroes')}</h2><div class="hh"><div><b class="hn">${esc(A.name)}</b>${heroes(A)}</div><div><b class="hn">${esc(B.name)}</b>${heroes(B)}</div></div></div>`
      + `<div class="cshare"><button class="btn" type="button" id="copyLink">${T('Скопировать ссылку на сравнение', 'Copy comparison link')}</button><a class="btn ghost" href="https://t.me/share/url?url=${encodeURIComponent(share)}&text=${encodeURIComponent(T('Сравнил нас в Dota 2 на ROSHIQ', 'Compared us in Dota 2 on ROSHIQ'))}" target="_blank" rel="noopener">${T('Отправить в Telegram', 'Send to Telegram')}</a></div>`;
    $('copyLink').onclick = async () => { try { await navigator.clipboard.writeText(share); $('copyLink').textContent = T('Ссылка скопирована', 'Link copied'); } catch (e) { prompt('', share); } };
  }

  async function run() {
    const a = parseAccount($('pa').value), b = parseAccount($('pb').value), st = $('status');
    if (!a || !b) { st.textContent = T('Вставьте два профиля: ссылку на Dotabuff, OpenDota, STRATZ или Steam либо ID в Dota.', 'Paste two profiles: a Dotabuff, OpenDota, STRATZ or Steam link, or a Dota ID.'); return; }
    if (a.vanity || b.vanity) { st.textContent = T('Ссылка вида steamcommunity.com/id/… не подходит — нужна ссылка с цифрами или ID в Dota.', 'A steamcommunity.com/id/… link won’t work — use a link with digits or the Dota ID.'); return; }
    if (a.id === b.id) { st.textContent = T('Это один и тот же профиль.', 'That is the same profile.'); return; }
    history.replaceState(null, '', '?a=' + a.id + '&b=' + b.id + (EN() ? '&lang=en' : ''));
    st.textContent = T('Загружаю матчи из OpenDota…', 'Loading matches from OpenDota…'); $('go').disabled = true; $('result').innerHTML = '';
    try {
      const [A, B, peers] = await Promise.all([player(a.id), player(b.id), get(`/players/${a.id}/peers`).catch(() => [])]);
      if (!A.n || !B.n) { st.textContent = T(`У ${!A.n ? A.name : B.name} нет открытых матчей. В Dota 2 нужно включить «Общедоступную историю матчей».`, `${!A.n ? A.name : B.name} has no public matches. Turn on “Expose public match data” in Dota 2.`); return; }
      last = [A, B, (Array.isArray(peers) ? peers : []).find(p => String(p.account_id) === b.id) || null];
      st.textContent = ''; render();
      if (window.ym) try { ym(114137127, 'reachGoal', 'compare'); } catch (e) { }
    } catch (e) { st.textContent = e.message || T('Не удалось загрузить данные.', 'Could not load data.'); }
    finally { $('go').disabled = false; }
  }

  function ph() { for (const i of document.querySelectorAll('[data-en-placeholder]')) { if (!i.dataset.ruPlaceholder) i.dataset.ruPlaceholder = i.placeholder; i.placeholder = EN() ? i.dataset.enPlaceholder : i.dataset.ruPlaceholder; } }
  ph(); document.addEventListener('langchange', ph);
  $('form').addEventListener('submit', e => { e.preventDefault(); run(); });
  document.addEventListener('langchange', render);
  fetch(API + '/constants/heroes').then(r => r.json()).then(j => { for (const k in j) names[j[k].id] = j[k].localized_name; render(); }).catch(() => { });
  const q = new URLSearchParams(location.search);
  (async () => {
    if (q.get('a')) $('pa').value = q.get('a');
    if (q.get('b')) $('pb').value = q.get('b');
    if (!$('pa').value) {
      try { const r = await fetch('/event-api/account', { cache: 'no-store' }); if (r.ok) { const u = await r.json(); if (/^[1-9]\d{0,9}$/.test(String(u.id))) $('pa').value = String(u.id); } } catch (e) { }
    }
    if ($('pa').value && $('pb').value) run();
  })();
})();
