// ROSHIQ · личный кабинет: личные рекорды за всё время (по данным OpenDota).
// Один запрос /players/{id}/matches с нужными полями; посчитанные рекорды запоминаем в браузере на 3 часа.
(() => {
  const fav = document.getElementById('favourites');
  if (!fav) return;
  const sec = document.createElement('section'); sec.id = 'records'; sec.hidden = true; fav.after(sec);
  const css = document.createElement('style');
  css.textContent = `#records{border:1px solid #ffffff1c;border-radius:15px;background:linear-gradient(135deg,#ffffff06,transparent),color-mix(in srgb,var(--surf) 95%,transparent);padding:25px}
#records h2{margin:0 0 4px}#records .rsub{margin:0 0 16px;font-size:13px;color:var(--soft,#a0988f);line-height:1.45}
#records .rlist{display:grid;gap:8px}
#records a.rec{display:grid;grid-template-columns:42px minmax(0,1fr) auto;align-items:center;gap:12px;text-decoration:none;color:var(--text);padding:8px 10px;border-radius:10px;border:1px solid transparent;transition:background .15s,border-color .15s}
#records a.rec:hover{background:var(--surf2);border-color:var(--line)}
#records a.rec img{width:42px;height:42px;border-radius:9px;object-fit:cover}
#records .rl{min-width:0}#records .rl b{display:block;font-size:14px}#records .rl small{display:block;font-size:12px;color:var(--soft,#a0988f);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
#records .rv{font-size:20px;font-weight:800;color:var(--lime);font-variant-numeric:tabular-nums;text-align:right}
#records .rmsg{font-size:13.5px;color:var(--soft,#a0988f);margin:0}
@media(max-width:640px){#records{padding:18px}#records .rv{font-size:18px}}`;
  document.head.appendChild(css);

  const EN = () => document.documentElement.lang === 'en';
  const T = (ru, en) => EN() ? en : ru;
  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const nf = n => Math.round(n).toLocaleString(EN() ? 'en-GB' : 'ru-RU');
  const day = t => { const d = new Date(t * 1000), o = { day: 'numeric', month: 'long' }; if (d.getFullYear() !== new Date().getFullYear()) o.year = 'numeric'; return d.toLocaleDateString(EN() ? 'en-GB' : 'ru-RU', o).replace(/\s?г\.$/, ''); };
  const clock = s => Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0');
  const KEY = 'rq-records1', TTL = 3 * 3600 * 1000;
  const FIELDS = ['match_id', 'hero_id', 'kills', 'deaths', 'assists', 'gold_per_min', 'xp_per_min', 'last_hits', 'hero_damage', 'duration', 'start_time', 'player_slot', 'radiant_win'];
  let names = null, data = null;

  // рекорд: [ключ, подпись, значение по матчу, формат значения]
  const KINDS = [
    ['kills', ['Больше всего убийств', 'Most kills'], g => g.kills, v => nf(v)],
    ['kda', ['Лучший KDA', 'Best KDA'], g => g.duration >= 900 ? (g.kills + g.assists) / Math.max(1, g.deaths) : null, v => v.toFixed(1).replace('.', EN() ? '.' : ',')],
    ['gpm', ['Золото в минуту', 'Gold per minute'], g => g.gold_per_min, v => nf(v)],
    ['xpm', ['Опыт в минуту', 'Experience per minute'], g => g.xp_per_min, v => nf(v)],
    ['lh', ['Добивания', 'Last hits'], g => g.last_hits, v => nf(v)],
    ['dmg', ['Урон по героям', 'Hero damage'], g => g.hero_damage, v => nf(v)],
    ['long', ['Самый долгий матч', 'Longest match'], g => g.duration, v => clock(v)],
  ];

  function compute(rows) {
    const ok = rows.filter(g => g && g.match_id && g.duration >= 600 && Number.isFinite(g.kills));
    const out = { n: ok.length, rec: {} };
    for (const [k, , f] of KINDS) {
      let best = null, bv = -Infinity;
      for (const g of ok) { const v = f(g); if (Number.isFinite(v) && v > bv) { bv = v; best = g; } }
      if (best && bv > 0) out.rec[k] = { v: bv, m: best.match_id, s: best.player_slot, h: best.hero_id, t: best.start_time, k: best.kills, d: best.deaths, a: best.assists };
    }
    // самая длинная серия побед подряд
    const seq = ok.filter(g => typeof g.radiant_win === 'boolean').sort((a, b) => a.start_time - b.start_time);
    let run = 0, bestRun = 0, end = null, start = null, cur = null;
    for (const g of seq) {
      const won = (g.player_slot < 128) === g.radiant_win;
      if (won) { if (!run) cur = g; run++; if (run > bestRun) { bestRun = run; end = g; start = cur; } } else run = 0;
    }
    if (bestRun >= 2) out.rec.streak = { v: bestRun, m: end.match_id, s: end.player_slot, h: end.hero_id, t: end.start_time, t0: start.start_time };
    return out;
  }

  function heroName(id) { return (names && names[id]) || '#' + id; }
  function img(id) { return id && id !== 150 ? `/site/portraits/${id}.png` : '/site/logo-orange.png'; }
  function wins(n) { if (EN()) return n === 1 ? 'win' : 'wins'; const a = n % 10, b = n % 100; return a === 1 && b !== 11 ? 'победа' : a >= 2 && a <= 4 && (b < 12 || b > 14) ? 'победы' : 'побед'; }

  function render() {
    if (!data) return;
    if (!data.n) { sec.hidden = false; sec.innerHTML = `<h2>${T('Личные рекорды', 'Personal records')}</h2><p class="rmsg">${T('OpenDota пока не знает ваших матчей. Включите в Dota 2 «Общедоступную историю матчей».', 'OpenDota does not know your matches yet. Turn on “Expose public match data” in Dota 2.')}</p>`; return; }
    const items = [];
    const s = data.rec.streak;
    if (s) items.push(`<a class="rec" href="/app/?match=${s.m}&amp;slot=${s.s}"><img src="${img(s.h)}" alt="" loading="lazy"><span class="rl"><b>${T('Серия побед подряд', 'Win streak')}</b><small>${day(s.t0) === day(s.t) ? esc(day(s.t)) : esc(day(s.t0)) + ' — ' + esc(day(s.t))}</small></span><span class="rv">${s.v} ${wins(s.v)}</span></a>`);
    for (const [k, label, , fmt] of KINDS) {
      const r = data.rec[k]; if (!r) continue;
      items.push(`<a class="rec" href="/app/?match=${r.m}&amp;slot=${r.s}"><img src="${img(r.h)}" alt="" loading="lazy"><span class="rl"><b>${esc(T(label[0], label[1]))}</b><small>${esc(heroName(r.h))} · ${r.k}/${r.d}/${r.a} · ${esc(day(r.t))}</small></span><span class="rv">${esc(fmt(r.v))}</span></a>`);
    }
    sec.hidden = false;
    sec.innerHTML = `<h2>${T('Личные рекорды', 'Personal records')}</h2><p class="rsub">${T(`За всё время · ${nf(data.n)} матчей в OpenDota. Нажмите, чтобы открыть разбор матча.`, `All time · ${nf(data.n)} matches on OpenDota. Click to open the match review.`)}</p><div class="rlist">${items.join('')}</div>`;
  }

  async function load() {
    let id = null;
    try { const r = await fetch('/event-api/account', { cache: 'no-store' }); if (r.ok) { const u = await r.json(); if (/^[1-9]\d{0,9}$/.test(String(u.id))) id = String(u.id); } } catch (e) { }
    if (!id) return;
    try { const c = JSON.parse(localStorage.getItem(KEY) || 'null'); if (c && c.id === id && Date.now() - c.at < TTL) data = c.data; } catch (e) { }
    const hs = fetch('https://api.opendota.com/api/constants/heroes').then(r => r.json()).then(j => { names = {}; for (const k in j) names[j[k].id] = j[k].localized_name; }).catch(() => { names = {}; });
    if (!data) {
      sec.hidden = false; sec.innerHTML = `<h2>${T('Личные рекорды', 'Personal records')}</h2><p class="rmsg">${T('Считаю рекорды по всем вашим матчам…', 'Counting records over all your matches…')}</p>`;
      try {
        const q = FIELDS.map(f => 'project=' + f).join('&');
        const r = await fetch(`https://api.opendota.com/api/players/${id}/matches?${q}`, { signal: AbortSignal.timeout(25000) });
        if (!r.ok) throw Error(r.status);
        data = compute(await r.json());
        try { localStorage.setItem(KEY, JSON.stringify({ id, at: Date.now(), data })); } catch (e) { }
      } catch (e) { sec.innerHTML = `<h2>${T('Личные рекорды', 'Personal records')}</h2><p class="rmsg">${T('Не удалось получить матчи из OpenDota. Обновите страницу чуть позже.', 'Could not load matches from OpenDota. Refresh a bit later.')}</p>`; return; }
    }
    await hs; render();
  }
  document.addEventListener('langchange', render);
  load();
})();
