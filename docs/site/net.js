// ROSHIQ · OpenDota и ИИ-тренер через наш сервер (roshiq.ru/od/, /ai/), чтобы сайт работал без VPN.
// Если наш прокси не ответил или упёрся в лимит, запрос повторяется напрямую.
(() => {
  if (window.__rqNet) return; window.__rqNet = 1;
  const raw = window.fetch.bind(window);
  const routes = [[/^https:\/\/api\.opendota\.com\//, '/od/'], [/^https:\/\/roshiq-ai\.baramobatare\.workers\.dev\//, '/ai/']];
  const off = {};
  window.fetch = function (input, init) {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.href : null;
    if (!url) return raw(input, init);
    for (const [re, local] of routes) {
      if (!re.test(url)) continue;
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
