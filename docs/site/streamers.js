// ROSHIQ · блок шоу-турнира стримеров на странице матчей. Данные — /site/streamers.json (обновляем вручную:
// таких турниров нет в обычном расписании PandaScore). Время в файле московское, показываем во времени браузера.
(() => {
  const host = document.querySelector('.matches .hbody') || document.querySelector('.hbody');
  if (!host) return;
  const EN = () => document.documentElement.lang === 'en';
  const T = (ru, en) => EN() ? en : ru;
  const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const css = document.createElement('style');
  css.textContent = `.sbx{border:1px solid color-mix(in srgb,var(--lime) 45%,transparent);border-radius:16px;padding:22px 24px;margin:0 0 18px;background:linear-gradient(135deg,color-mix(in srgb,var(--lime) 10%,transparent),transparent 60%),color-mix(in srgb,var(--surf) 95%,transparent)}
.sbx .sb-top{display:flex;flex-wrap:wrap;align-items:baseline;gap:6px 14px;margin:0 0 4px}.sbx h2{margin:0;font-size:clamp(22px,2.2vw,30px)}
.sbx .sb-tag{font-size:12px;font-weight:800;letter-spacing:.06em;text-transform:uppercase;color:#090a0d;background:var(--lime);border-radius:6px;padding:3px 8px}
.sbx .sb-meta{margin:0 0 16px;color:var(--soft);font-size:14px}
.sbx h3{margin:16px 0 8px;font-size:16px}
.sbx ul.sb-m{list-style:none;margin:0;padding:0;display:grid;gap:6px}
.sbx .sb-m li{display:grid;grid-template-columns:120px 1fr auto 1fr 110px;align-items:center;gap:10px;padding:9px 12px;border-radius:10px;background:#ffffff08;border:1px solid #ffffff10;font-variant-numeric:tabular-nums}
.sbx .sb-m .tm{color:var(--soft);font-size:13px}.sbx .sb-m .a{text-align:right;font-weight:700}.sbx .sb-m .b{font-weight:700}.sbx .sb-m .vs{color:var(--soft);font-size:12px;font-weight:800}
.sbx .sb-m .w{color:var(--lime)}.sbx .sb-m .l{opacity:.55}.sbx .sb-m .st{font-size:12px;color:var(--soft);text-align:right}
.sbx .sb-m li.live{border-color:#ff4d4d}.sbx .sb-m li.live .tm{color:#ff6b6b;font-weight:800}
.sbx .sb-g{display:grid;grid-template-columns:1fr 1fr;gap:14px}.sbx .sb-g>div{display:grid;gap:6px;align-content:start}
.sbx .sb-t{padding:9px 12px;border-radius:10px;background:#ffffff08;border:1px solid #ffffff10}.sbx .sb-t b{display:flex;justify-content:space-between;font-size:15px}.sbx .sb-t b span{color:var(--lime);font-size:13px}
.sbx .sb-t small{display:block;color:var(--soft);font-size:12.5px;margin-top:3px;line-height:1.45}
.sbx .sb-src{margin:14px 0 0;font-size:12.5px;color:var(--soft)}.sbx .sb-src a{color:var(--lime)}
.sbx details summary{cursor:pointer;font-weight:700;margin-top:14px}
@media(max-width:720px){.sbx{padding:16px}.sbx .sb-m li{grid-template-columns:1fr auto 1fr;row-gap:4px}.sbx .sb-m .tm{grid-column:1/-1}.sbx .sb-m .st{grid-column:1/-1;text-align:left}.sbx .sb-g{grid-template-columns:1fr}}`;
  document.head.appendChild(css);
  const box = document.createElement('section'); box.className = 'sbx'; box.id = 'streamers';
  host.prepend(box);
  let D = null;
  const day = d => d.toLocaleDateString(EN() ? 'en-GB' : 'ru-RU', { day: 'numeric', month: 'long' });
  const hm = d => d.toLocaleTimeString(EN() ? 'en-GB' : 'ru-RU', { hour: '2-digit', minute: '2-digit' });
  function render() {
    if (!D) return;
    const now = Date.now(), team = k => k && D.teams[k] ? D.teams[k].name : T('пока неизвестно', 'TBD');
    const ms = D.matches.map(m => ({ ...m, t: new Date(m.at) }));
    const row = m => {
      const live = !m.winner && m.a && m.b && now >= m.t && now - m.t < 3 * 3600e3;
      const cls = k => m.winner ? (m.winner === k ? 'w' : 'l') : '';
      const when = live ? T('Идёт сейчас', 'Live now') : (m.no_time ? day(m.t) : day(m.t) + ', ' + hm(m.t));
      const st = m.stage === 'Плей-офф' ? T('Плей-офф', 'Playoffs') : m.stage.replace('Группа', EN() ? 'Group' : 'Группа');
      return `<li class="${live ? 'live' : ''}"><span class="tm">${esc(when)}</span><span class="a ${cls(m.a)}">${esc(team(m.a))}</span><span class="vs">VS</span><span class="b ${cls(m.b)}">${esc(team(m.b))}</span><span class="st">${esc(st)}</span></li>`;
    };
    const done = ms.filter(m => m.winner).sort((a, b) => b.t - a.t);
    const next = ms.filter(m => !m.winner && (now - m.t) < 3 * 3600e3).sort((a, b) => a.t - b.t);
    const wins = {}; for (const m of done) wins[m.winner] = (wins[m.winner] || 0) + 1;
    const games = {}; for (const m of done) { games[m.a] = (games[m.a] || 0) + 1; games[m.b] = (games[m.b] || 0) + 1; }
    const grp = g => Object.entries(D.teams).filter(([, v]) => v.group === g).sort((x, y) => (wins[y[0]] || 0) - (wins[x[0]] || 0))
      .map(([k, v]) => `<div class="sb-t"><b>${esc(v.name)}<span>${wins[k] || 0}–${(games[k] || 0) - (wins[k] || 0)}</span></b><small>${v.roster.map(esc).join(' · ')}</small></div>`).join('');
    box.innerHTML = `<div class="sb-top"><span class="sb-tag">${T('Шоу-турнир стримеров', 'Streamer show match')}</span><h2>${esc(D.title)}</h2></div>
<p class="sb-meta">${esc(T(D.dates_ru, D.dates_en))} · ${esc(D.prize)} · ${esc(T(D.format_ru, D.format_en))}</p>
<h3>${T('Ближайшие матчи', 'Upcoming matches')}</h3><ul class="sb-m">${next.slice(0, 6).map(row).join('') || `<li><span class="tm">${T('Турнир завершён', 'The tournament is over')}</span></li>`}</ul>
${done.length ? `<h3>${T('Результаты', 'Results')}</h3><ul class="sb-m">${done.map(row).join('')}</ul>` : ''}
<details open><summary>${T('Группы и составы', 'Groups and rosters')}</summary><div class="sb-g"><div><h3>${T('Группа A', 'Group A')}</h3>${grp('A')}</div><div><h3>${T('Группа B', 'Group B')}</h3>${grp('B')}</div></div></details>
<p class="sb-src">${T('Время — по часам вашего устройства. Расписание и составы', 'Times are in your local time zone. Schedule and rosters')}: <a href="${esc(D.source)}" target="_blank" rel="noopener">cybersport.ru</a>. ${T('Обновляем вручную, счёт может появляться с задержкой.', 'Updated by hand, scores may lag.')}</p>`;
  }
  fetch('/site/streamers.json?t=' + Math.floor(Date.now() / 300000), { cache: 'no-cache' }).then(r => r.ok ? r.json() : null).then(d => {
    if (!d || !d.matches) { box.remove(); return; }
    const end = Math.max(...d.matches.map(m => +new Date(m.at)));
    if (Date.now() - end > 2 * 86400e3) { box.remove(); return; }   // через двое суток после финала блок сам исчезает
    D = d; render();
  }).catch(() => box.remove());
  document.addEventListener('langchange', render);
  setInterval(render, 60000);
})();
