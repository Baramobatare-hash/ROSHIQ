// ROSHIQ · личный кабинет: руинер, MVP и карточка матча прямо в панели «ИИ-тренер · выбранный матч».
// Расчёт тот же, что на странице разбора (app/deep.js): файл загружается и выполняется в своей области,
// чтобы его имена не пересекались с переменными кабинета.
(() => {
  const detail = document.getElementById('detail'), desc = document.getElementById('description');
  if (!detail || !desc) return;
  const box = document.createElement('div'); box.id = 'rqRuin'; box.hidden = true;
  desc.after(box);
  const css = document.createElement('style');
  css.textContent = `#rqRuin{margin:14px 0 4px}
#rqRuin .top3{display:flex;flex-wrap:wrap;gap:8px;margin:0 0 12px}
#rqRuin .top3 a{display:flex;align-items:center;gap:8px;text-decoration:none;color:var(--text);background:var(--surf2);border:1px solid var(--line);border-radius:10px;padding:7px 11px;font-size:13.5px}
#rqRuin .top3 a.ru{border-color:color-mix(in srgb,#f06a5a 60%,transparent)}#rqRuin .top3 a.mvp{border-color:color-mix(in srgb,#6fcf8b 60%,transparent)}
#rqRuin .top3 a i{font-style:normal;font-size:10.5px;font-weight:800;border-radius:5px;padding:1px 6px}
#rqRuin .top3 a.ru i{background:#f06a5a;color:#1a0603}#rqRuin .top3 a.mvp i{background:#6fcf8b;color:#06130a}
#rqRuin .why{margin:-4px 0 12px;font-size:13px;color:var(--soft,#a0988f);line-height:1.45}
#rqRuin #shareCard{background:none;border:0;padding:0;margin:0}#rqRuin #shareCard h2{font-size:15px;margin:0 0 8px}
#rqRuin .scWrap img{width:100%;height:auto;display:block;border-radius:10px;border:1px solid var(--line)}
#rqRuin .cta{display:flex;gap:8px;flex-wrap:wrap;margin-top:10px}
#rqRuin .cta .btn{min-height:38px;padding:0 14px;font-size:13.5px;display:inline-flex;align-items:center;cursor:pointer}
#rqRuin .cta .btn.ghost{background:var(--surf2);color:var(--text);border:1px solid var(--line)}
#rqRuin .legend{font-size:12px;color:var(--soft,#a0988f);margin:8px 0 0}#rqRuin .verdict{font-size:13.5px;color:var(--soft,#a0988f);margin:0}`;
  document.head.appendChild(css);

  const EN = () => document.documentElement.lang === 'en';
  let lib = null, names = null, cache = new Map(), run = 0;
  async function loadLib() {
    if (lib) return lib;
    const [src, hs] = await Promise.all([fetch('/app/deep.js?v=5').then(r => r.text()), fetch('https://api.opendota.com/api/constants/heroes').then(r => r.json()).catch(() => null)]);
    names = {};
    if (hs) for (const k in hs) names[hs[k].id] = { name: hs[k].localized_name, npc: hs[k].name };
    // T, EN, LOCALE, esc, clock, nf, heroName, heroes, get — те же помощники, что на странице разбора
    const make = new Function('T', 'EN', 'LOCALE', 'esc', 'clock', 'nf', 'heroName', 'heroes', 'get', 'out',
      src + '\nreturn { mvpRuiner, topLine, cardShell, fillCard, reasonShort };');
    lib = (en) => {
      const T = (ru, e) => en ? e : ru, LOCALE = en ? 'en-GB' : 'ru-RU';
      const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
      const clock = s => { const n = s < 0, a = Math.abs(s); return (n ? '-' : '') + Math.floor(a / 60) + ':' + String(a % 60).padStart(2, '0'); };
      const nf = n => Math.abs(n).toLocaleString(LOCALE);
      const heroName = id => (names[id] && names[id].name) || '?';
      const get = path => fetch('https://api.opendota.com/api' + path).then(r => { if (!r.ok) throw Error(r.status); return r.json(); });
      return make(T, en, LOCALE, esc, clock, nf, heroName, names, get, box);
    };
    return lib;
  }
  async function show() {
    const href = detail.getAttribute('href') || '', mm = href.match(/match=(\d+)/), ss = href.match(/slot=(\d+)/);
    if (!mm) { box.hidden = true; return; }
    const n = ++run, id = mm[1], slot = ss ? +ss[1] : null, en = EN();
    box.hidden = false; box.innerHTML = `<p class="verdict">${en ? 'Looking for the match ruiner…' : 'Ищу руинера матча…'}</p>`;
    try {
      const L = (await loadLib())(en);
      let m = cache.get(id);
      if (!m) { const r = await fetch('https://api.opendota.com/api/matches/' + id, { signal: AbortSignal.timeout(15000) }); if (!r.ok) throw Error(r.status); m = await r.json(); cache.set(id, m); }
      if (n !== run) return;
      const me = (m.players || []).find(p => p.player_slot === slot);
      if (!me) throw Error('slot');
      const res = L.mvpRuiner(m, me.player_slot < 128);
      let why = '';
      if (res && res.ruiner) why = `<p class="why">${en ? 'Ruiner' : 'Руинер'}: ${res.ruiner.p === me ? (en ? 'you' : 'ты') : (res.ruiner.p.personaname ? res.ruiner.p.personaname.replace(/[<>&]/g, '') : (en ? 'private profile' : 'скрытый профиль'))} — ${res.ruiner.why.map(L.reasonShort).join(', ')}</p>`;
      else if (res) why = `<p class="why">${en ? 'No ruiner: all five played at least as well as usual for their role.' : 'Руинера нет: все пятеро сыграли не хуже обычного для своей роли.'}</p>`;
      else why = `<p class="why">${en ? 'No ruiner: the match is shorter than 10 minutes.' : 'Руинера нет: матч короче 10 минут.'}</p>`;
      box.innerHTML = (res ? L.topLine(res, me).replace(/href="#mvpCard"/g, `href="${href}"`) : '') + why + L.cardShell();
      await L.fillCard(m, me, res, null);
    } catch (e) {
      if (n !== run) return;
      box.innerHTML = `<p class="verdict">${en ? 'Could not load the match from OpenDota — open the full review.' : 'Не удалось загрузить матч из OpenDota — откройте полный разбор.'}</p>`;
    }
  }
  new MutationObserver(show).observe(detail, { attributes: true, attributeFilter: ['href'] });
  document.addEventListener('langchange', () => { if (!box.hidden) show(); });
  if (detail.getAttribute('href')) show();
})();
