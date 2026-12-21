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
  let pendingLib;
  function loadLib() {
    return pendingLib ??= buildLib().catch(e=>{pendingLib=null;throw e});
  }
  async function buildLib() {
    if (lib) return lib;
    const [src, hs] = await Promise.all([fetch('/app/deep.js?v=review1').then(r => r.text()), fetch('https://api.opendota.com/api/constants/heroes').then(r => r.json()).catch(() => null)]);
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
  function getMatch(id) {
    if (!cache.has(id)) {
      const p = fetch('https://api.opendota.com/api/matches/' + id, { signal: AbortSignal.timeout(15000) })
        .then(r => { if (!r.ok) throw Error(r.status); return r.json(); });
      p.catch(() => {if(cache.get(id)===p)cache.delete(id)}); cache.set(id, p);
      if(cache.size>6)cache.delete(cache.keys().next().value);
    }
    return cache.get(id);
  }
  window.reviewMatchData=id=>getMatch(String(id));
  async function show() {
    const href = detail.getAttribute('href') || '', mm = href.match(/match=(\d+)/), ss = href.match(/slot=(\d+)/);
    if (!mm) { box.hidden = true; return; }
    const n = ++run, id = mm[1], slot = ss ? +ss[1] : null, en = EN();
    box.hidden = false; box.innerHTML = `<p class="verdict">${en ? 'Looking for the match ruiner…' : 'Ищу руинера матча…'}</p>`;
    try {
      const L = (await loadLib())(en);
      const m = await getMatch(id);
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
  // ---------- история матчей: отметки «MVP» и «руинер» у каждой игры и счётчик за последние матчи
  const rowsBox = document.getElementById('rows');
  if (rowsBox) {
    const KEY = 'rq-mr1', MAXKEEP = 400;
    let saved = {};
    try { saved = JSON.parse(localStorage.getItem('rq-mr1') || '{}') || {}; } catch (e) { saved = {}; }
    const keep = () => { try { const ids = Object.keys(saved); if (ids.length > MAXKEEP) ids.sort((a, b) => saved[a][2] - saved[b][2]).slice(0, ids.length - MAXKEEP).forEach(k => delete saved[k]); localStorage.setItem(KEY, JSON.stringify(saved)); } catch (e) { } };
    const st = document.createElement('style');
    st.textContent = `#rows .rqb{display:inline-block;margin-left:8px;font-style:normal;font-size:10.5px;font-weight:800;letter-spacing:.02em;border-radius:5px;padding:2px 6px;vertical-align:2px}
#rows .rqb.mvp{background:#6fcf8b;color:#06130a}#rows .rqb.ru{background:#f06a5a;color:#1a0603}
#rqStreak{display:flex;flex-wrap:wrap;align-items:center;gap:8px 14px;margin:0 0 12px;font-size:14px;color:var(--soft,#a0988f)}
#rqStreak b{color:var(--text);font-size:15px}#rqStreak .n{display:inline-flex;align-items:center;gap:7px;background:var(--surf2);border:1px solid var(--line);border-radius:10px;padding:6px 11px}
#rqStreak .n.mvp{border-color:color-mix(in srgb,#6fcf8b 55%,transparent)}#rqStreak .n.ru{border-color:color-mix(in srgb,#f06a5a 55%,transparent)}
#rqStreak .n i{font-style:normal;font-size:10.5px;font-weight:800;border-radius:5px;padding:1px 6px}#rqStreak .n.mvp i{background:#6fcf8b;color:#06130a}#rqStreak .n.ru i{background:#f06a5a;color:#1a0603}`;
    document.head.appendChild(st);
    const sum = document.createElement('div'); sum.id = 'rqStreak'; sum.hidden = true; rowsBox.before(sum);
    const times = n => { const a = n % 10, b = n % 100; return (a >= 2 && a <= 4 && (b < 12 || b > 14)) ? 'раза' : 'раз'; };
    const queue = new Set(); let busy = false;
    function verdict(row) { const v = saved[row.dataset.match]; return v && v[3] === +row.dataset.slot ? v : null; }
    function badge(row, v) {
      const b = row.querySelector('span b'); if (!b) return;
      const old = b.querySelector('.rqb'); if (old) old.remove();
      const slot = +row.dataset.slot, en = EN();
      if (v[1] === slot) { const i = document.createElement('i'); i.className = 'rqb ru'; i.textContent = en ? 'RUINER' : 'РУИНЕР'; i.title = en ? 'Match ruiner of your team' : 'Руинер твоей команды в этом матче'; b.append(i); }
      else if (v[0] === slot) { const i = document.createElement('i'); i.className = 'rqb mvp'; i.textContent = 'MVP'; i.title = en ? 'MVP of your team' : 'MVP твоей команды в этом матче'; b.append(i); }
    }
    function summary() {
      const rows = [...rowsBox.querySelectorAll('[data-match][data-fresh=true]')], en = EN();
      if (!rows.length) { sum.hidden = true; return; }
      const done = rows.map(verdict).filter(Boolean), slots = rows.filter(r => verdict(r));
      const mvp = slots.filter(r => verdict(r)[0] === +r.dataset.slot).length, ru = slots.filter(r => verdict(r)[1] === +r.dataset.slot).length;
      const wait = busy || queue.size;
      sum.hidden = !done.length && !wait;
      sum.innerHTML = '<span>'+(en?'Checked ':'Проверено ')+'<b>'+done.length+'</b>'+(en?' of ':' из ')+rows.length+'</span>'
        + `<span class="n mvp"><i>MVP</i><b>${mvp}</b>${en ? '' : ' ' + times(mvp)}</span><span class="n ru"><i>${en ? 'RUINER' : 'РУИНЕР'}</i><b>${ru}</b>${en ? '' : ' ' + times(ru)}</span>`
        + (wait ? `<span>${en ? 'checking…' : 'проверяю…'}</span>` : '');
    }
    async function work() {
      if (busy || document.hidden) return;
      busy = true;
      while (queue.size && !document.hidden) {
        const row = queue.values().next().value;
        queue.delete(row);
        if (!row.isConnected || verdict(row)) continue;
        const id = row.dataset.match, slot = +row.dataset.slot;
        summary();
        try {
          const [L, m] = await Promise.all([loadLib().then(f => f(EN())), getMatch(id)]);
          const me = (m.players || []).find(p => p.player_slot === slot);
          if (me) {
            const res = L.mvpRuiner(m, slot < 128);
            saved[id] = [res && res.mvp ? res.mvp.p.player_slot : -1, res && res.ruiner ? res.ruiner.p.player_slot : -1, Date.now(), slot];
            keep();
          }
        } catch (e) { }

        for (const r of rowsBox.querySelectorAll(`[data-match="${id}"]`)) { const v = verdict(r); if (v) badge(r, v); }
        summary();
        await new Promise(r => setTimeout(r, 1100));
      }
      busy=false;
      summary();
    }
    const near = new IntersectionObserver(entries=>{
      for(const {target,isIntersecting} of entries){
        if(isIntersecting && target.isConnected && !verdict(target))queue.add(target);
        else queue.delete(target);
      }
      work();
    },{rootMargin:'160px 0px'});
    function annotate() {
      near.disconnect();queue.clear();
      for(const row of rowsBox.querySelectorAll('[data-match][data-fresh=true]')){
        const v=verdict(row);
        if(v)badge(row,v);else near.observe(row);
      }
      summary();
    }
    document.addEventListener('visibilitychange',work);
    new MutationObserver(annotate).observe(rowsBox, { childList: true });
    document.addEventListener('langchange', annotate);
    if (rowsBox.children.length) annotate();
  }

  new MutationObserver(show).observe(detail, { attributes: true, attributeFilter: ['href'] });
  document.addEventListener('langchange', () => { if (!box.hidden) show(); });
  if (detail.getAttribute('href')) show();
})();
