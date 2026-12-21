// ROSHIQ · OpenDota и ИИ-тренер через наш сервер (roshiq.ru/od/, /ai/), чтобы сайт работал без VPN.
// Наш сервер не ответил быстро — параллельно спрашиваем напрямую и берём первый годный ответ.
// Уже идущий запрос при этом не обрываем: раньше медленный ответ сбрасывался и разбор матча грузился ~10 секунд.
(() => {
  if (window.__rqNet) return; window.__rqNet = 1;
  const raw = window.fetch.bind(window);
  const routes = [[/^https:\/\/api\.opendota\.com\//, '/od/'], [/^https:\/\/roshiq-ai\.baramobatare\.workers\.dev\//, '/ai/']];
  const LIMIT = 25000;

  function readStats(url, proxy, init) {
    const parent = init.signal, heroes = url.endsWith('/constants/heroes');
    const hedge = heroes ? 2500 : url.includes('/matches?') ? 7000 : 4500;
    return new Promise((resolve, reject) => {
      const running = new Set(), started = Date.now();
      let done = false, direct = false, again = false, last, err, timer;
      const finish = fn => {
        if (done) return; done = true;
        clearTimeout(timer); parent?.removeEventListener('abort', stop);
        for (const c of running) c.abort();
        fn();
      };
      const stop = () => finish(() => reject(parent.reason));
      if (parent?.aborted) return reject(parent.reason);
      parent?.addEventListener('abort', stop, { once: true });
      async function attempt(target) {
        const ctl = new AbortController(), cut = setTimeout(() => ctl.abort(), LIMIT);
        running.add(ctl);
        try {
          const res = await raw(target, { ...init, signal: ctl.signal });
          if (res.ok) {
            let data = await res.text();
            JSON.parse(data);
            if (heroes) data = data.replace('"Ring Master"', '"Ringmaster"');
            finish(() => resolve(new Response(data, { headers: { 'Content-Type': 'application/json' } })));
          } else if (res.status < 500 && ![403, 408, 429].includes(res.status)) finish(() => resolve(res));
          else last = res;
        } catch (e) { err = e; }
        finally { clearTimeout(cut); running.delete(ctl); }
        if (!done) next();
      }
      function next() {
        if (!direct) { direct = true; clearTimeout(timer); attempt(url); return; }
        if (running.size) return;
        // Обе попытки сорвались сразу — короткая пауза и ещё один заход через наш сервер.
        if (!again && last?.status !== 429 && Date.now() - started < 9000) { again = true; setTimeout(() => { if (!done) attempt(proxy); }, 900); return; }
        finish(() => last ? resolve(last) : reject(err));
      }
      timer = setTimeout(() => { if (!direct) { direct = true; attempt(url); } }, hedge);
      attempt(proxy);
    });
  }

  const off = {};
  window.fetch = function (input, init) {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.href : null;
    if (!url) return raw(input, init);
    for (const [re, local] of routes) {
      if (!re.test(url)) continue;
      if (local === '/od/' && (init?.method || 'GET').toUpperCase() === 'GET' && url.startsWith('https://api.opendota.com/api/'))
        return readStats(url, url.replace(re, local), init || {});
      if (off[local] > Date.now()) return raw(input, init);
      return raw(url.replace(re, local), init).then(r => {
        if (r.status === 429 || r.status >= 500) { off[local] = Date.now() + 120000; return raw(input, init); }
        return r;
      }, e => {
        if (init && init.signal && init.signal.aborted) throw e;
        off[local] = Date.now() + 120000; return raw(input, init);
      });
    }
    return raw(input, init);
  };
})();
