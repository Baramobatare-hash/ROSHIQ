/* ROSHIQ: «Ваши напарники» в личном кабинете (account.html).
   С кем из друзей игрок выигрывает чаще всего — по его собственной истории матчей (OpenDota: /peers и /wl).
   Только прошедшие матчи и только тиммейты: никаких данных о соперниках до игры или во время неё.
   Друзья — это те, с кем сыграно в одной команде не меньше MIN игр: случайные тиммейты так отсеиваются сами. */
(function () {
  'use strict';
  var MIN = 10, MIN_SOFT = 5, SHOW = 8;
  var sec = document.getElementById('mates');
  if (!sec) return;
  var $ = function (s) { return sec.querySelector(s); };
  var en = function () { return document.documentElement.lang === 'en'; };
  var t = function (ru, eng) { return en() ? eng : ru; };
  var state = null, run = 0;

  function el(tag, cls, txt) { var n = document.createElement(tag); if (cls) n.className = cls; if (txt != null) n.textContent = txt; return n; }
  function pct(w, g) { return g ? Math.round(100 * w / g) : 0; }
  function games(n) {
    if (en()) return n + (n === 1 ? ' game' : ' games');
    var a = n % 10, b = n % 100;
    return n + (a === 1 && b !== 11 ? ' игра' : a >= 2 && a <= 4 && (b < 12 || b > 14) ? ' игры' : ' игр');
  }
  function signed(v) { return (v > 0 ? '+' : v < 0 ? '−' : '±') + Math.abs(v) + '%'; }
  function avatar(p) {
    var i = new Image(); i.alt = ''; i.loading = 'lazy'; i.referrerPolicy = 'no-referrer';
    i.src = p.avatarfull || p.avatar || '/site/logo-orange.png';
    i.onerror = function () { i.onerror = null; i.src = '/site/logo-orange.png'; };
    return i;
  }
  function name(p) { return p.personaname || t('Скрытый профиль', 'Private profile'); }
  function profileLink(p, child) {
    var a = el('a', 'mlink'); a.href = 'https://www.opendota.com/players/' + p.account_id; a.target = '_blank'; a.rel = 'noopener nofollow';
    a.appendChild(child); return a;
  }

  function card(kind, p, base) {
    var wr = pct(p.with_win, p.with_games), d = wr - base;
    var c = el('div', 'mcard ' + kind);
    c.appendChild(el('span', 'mtag', kind === 'best' ? t('Лучший напарник', 'Best teammate') : t('«Проклятый» напарник', '“Cursed” teammate')));
    var who = el('div', 'mwho'); who.appendChild(avatar(p)); var nb = el('b'); if (p.personaname) { var pa = el('a', null, name(p)); pa.href = '/player.html?id=' + p.account_id; pa.style.color = 'inherit'; nb.appendChild(pa); } else nb.textContent = name(p); who.appendChild(nb);
    c.appendChild(profileLink(p, who));
    var big = el('div', 'mbig'); big.appendChild(el('strong', null, wr + '%')); big.appendChild(el('span', null, t('побед вместе', 'wins together')));
    c.appendChild(big);
    c.appendChild(el('p', 'mnote', games(p.with_games) + ' · ' + signed(d) + ' ' + t('к вашему винрейту', 'vs your win rate')));
    return c;
  }

  function render() {
    if (!state) return;
    var list = $('#mateList'), top = $('#mateTop'), msg = $('#mateMsg'), share = $('#mateShare');
    list.replaceChildren(); top.replaceChildren(); msg.textContent = ''; share.hidden = true;
    if (state.error) { msg.textContent = state.error === 'limit' ? t('OpenDota просит подождать минуту. Затем нажмите «Обновить».', 'OpenDota asks to wait a minute. Then press Refresh.') : t('Не удалось загрузить напарников. Попробуйте обновить страницу.', 'Could not load teammates. Try refreshing the page.'); return; }
    var base = state.base, peers = state.peers;
    var min = peers.filter(function (p) { return p.with_games >= MIN; }).length >= 2 ? MIN : MIN_SOFT;
    var mates = peers.filter(function (p) { return p.with_games >= min; });
    if (!mates.length) {
      msg.textContent = t('Пока не с кем сравнить: нужно сыграть в одной команде с другом хотя бы ' + MIN_SOFT + ' игр. Если играете в пати, а здесь пусто, включите в Dota 2 «Общедоступные данные матчей».',
        'Nobody to compare yet: play at least ' + MIN_SOFT + ' games on the same team with a friend. If you do play in a party and this is empty, enable Expose Public Match Data in Dota 2.');
      return;
    }
    var byWr = mates.slice().sort(function (a, b) { return pct(b.with_win, b.with_games) - pct(a.with_win, a.with_games) || b.with_games - a.with_games; });
    var best = byWr[0], worst = byWr.length > 1 ? byWr[byWr.length - 1] : null;
    top.appendChild(card('best', best, base));
    if (worst && pct(worst.with_win, worst.with_games) < pct(best.with_win, best.with_games)) top.appendChild(card('worst', worst, base));

    var rows = mates.slice().sort(function (a, b) { return b.with_games - a.with_games; }).slice(0, SHOW);
    rows.forEach(function (p) {
      var wr = pct(p.with_win, p.with_games), d = wr - base;
      var li = el('li', 'mrow');
      var who = el('div', 'mwho'); who.appendChild(avatar(p)); var nb = el('b'); if (p.personaname) { var pa = el('a', null, name(p)); pa.href = '/player.html?id=' + p.account_id; pa.style.color = 'inherit'; nb.appendChild(pa); } else nb.textContent = name(p); who.appendChild(nb);
      li.appendChild(profileLink(p, who));
      var bar = el('div', 'mbar'), fill = el('i'); fill.style.width = Math.max(4, Math.min(100, wr)) + '%'; fill.className = wr >= 50 ? 'up' : 'down';
      bar.appendChild(fill); li.appendChild(bar);
      li.appendChild(el('strong', wr >= 50 ? 'up' : 'down', wr + '%'));
      li.appendChild(el('span', 'mgames', games(p.with_games)));
      li.appendChild(el('span', 'mdelta ' + (d > 0 ? 'up' : d < 0 ? 'down' : ''), signed(d)));
      list.appendChild(li);
    });
    $('#mateBase').textContent = t('Ваш общий винрейт — ' + base + '%. «+» и «−» показывают, насколько с этим другом вы играете лучше или хуже обычного.',
      'Your overall win rate is ' + base + '%. “+” and “−” show how much better or worse you do with this friend than usual.');

    var bn = best.personaname || t('мой друг', 'my friend');
    var text = t('Мой лучший напарник в Dota 2 — ' + bn + ': ' + pct(best.with_win, best.with_games) + '% побед вместе за ' + games(best.with_games) + '. А у тебя кто? Проверь в ROSHIQ',
      'My best Dota 2 teammate is ' + bn + ': ' + pct(best.with_win, best.with_games) + '% wins together over ' + games(best.with_games) + '. Who is yours? Check in ROSHIQ');
    share.href = 'https://t.me/share/url?url=' + encodeURIComponent('https://roshiq.ru/account.html') + '&text=' + encodeURIComponent(text);
    share.hidden = false;
  }

  async function load() {
    var n = ++run; sec.hidden = true; state = null;
    try {
      var r = await fetch('/event-api/account', { cache: 'no-store', signal: AbortSignal.timeout(10000) });
      if (!r.ok) return;                       // не вошёл — блок не показываем
      var user = await r.json();
      if (!/^[1-9]\d{0,9}$/.test(String(user.id))) return;
      sec.hidden = false; $('#mateMsg').textContent = t('Загружаем напарников…', 'Loading teammates…');
      var url = 'https://api.opendota.com/api/players/' + user.id;
      var get = async function (p) { var x = await fetch(url + p, { signal: AbortSignal.timeout(15000) }); if (x.status === 429) throw Error('limit'); if (!x.ok) throw Error('http'); return x.json(); };
      var res = await Promise.all([get('/peers'), get('/wl')]);
      if (n !== run) return;
      var peers = Array.isArray(res[0]) ? res[0].filter(function (p) { return p && Number.isInteger(p.account_id) && p.with_games > 0; }) : [];
      var wl = res[1] || {}, base = pct(wl.win || 0, (wl.win || 0) + (wl.lose || 0));
      state = { peers: peers, base: base };
    } catch (e) {
      if (n !== run) return;
      state = { error: e && e.message === 'limit' ? 'limit' : 'fail' }; sec.hidden = false;
    }
    render();
  }

  document.addEventListener('langchange', render);
  var reload = document.getElementById('reload'); if (reload) reload.addEventListener('click', function () { setTimeout(load, 300); });
  var exit = document.getElementById('exit'); if (exit) exit.addEventListener('click', function () { run++; sec.hidden = true; });
  load();
})();
