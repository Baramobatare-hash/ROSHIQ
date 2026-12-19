#!/usr/bin/env python3
"""ROSHIQ · сколько людей заходит на сайт — по журналу Caddy, без cookie и счётчиков в браузере.
Посетитель = хэш (IP + браузер) за день; роботы, служебные адреса и файлы (картинки, скрипты) не считаются."""
import collections, datetime, glob, gzip, hashlib, json, re, sys, urllib.parse

BOT = re.compile(r'bot|crawl|spider|slurp|yandex(?!browser)|google(?!.*chrome)|bing|curl|wget|python|httpx|go-http|java/|headless|preview|monitor|scan|lighthouse|facebookexternal|telegram|vkshare|whatsapp|discord|semrush|ahrefs|mj12|petal|dataprovider|uptime', re.I)
SKIP = ('/site/', '/event-api', '/od/', '/ai/', '/matches/logos/', '/heroes/img', '/favicon', '/robots.txt', '/sitemap', '/google', '/yandex_')
MSK = datetime.timezone(datetime.timedelta(hours=3))


def lines():
    for f in sorted(glob.glob('/var/log/caddy/site*.log*')):
        op = gzip.open if f.endswith('.gz') else open
        try:
            with op(f, 'rt', encoding='utf-8', errors='replace') as fh:
                yield from fh
        except OSError:
            pass


def is_page(path):
    if any(path.startswith(p) for p in SKIP): return False
    last = path.rsplit('/', 1)[-1]
    return last == '' or last.endswith('.html') or '.' not in last


days = collections.defaultdict(lambda: [set(), 0])
pages, refs, seen = collections.Counter(), collections.Counter(), set()
week_ago = datetime.datetime.now(MSK) - datetime.timedelta(days=7)
for ln in lines():
    try: e = json.loads(ln)
    except ValueError: continue
    rq = e.get('request') or {}
    if rq.get('method') != 'GET' or e.get('status') not in (200, 304): continue
    path = urllib.parse.urlsplit(rq.get('uri', '')).path
    if not is_page(path): continue
    h = rq.get('headers') or {}
    ua = (h.get('User-Agent') or [''])[0]
    if not ua or BOT.search(ua): continue
    ts = datetime.datetime.fromtimestamp(e.get('ts', 0), MSK)
    who = hashlib.sha256(f"{rq.get('client_ip') or rq.get('remote_ip')}|{ua}".encode()).hexdigest()[:16]
    d = days[ts.date()]; d[0].add(who); d[1] += 1
    if ts >= week_ago:
        pages[path] += 1
        ref = (h.get('Referer') or [''])[0]
        host = urllib.parse.urlsplit(ref).hostname or ''
        if host and not host.endswith('roshiq.ru') and (who, host) not in seen:
            seen.add((who, host)); refs[re.sub(r'^www\.', '', host)] += 1

if not days:
    print('Пока нет данных: журнал посещений только начал вестись.'); sys.exit()
print('День          Люди  Страниц')
for d in sorted(days)[-14:]:
    print(f"{d:%d.%m} {'пн вт ср чт пт сб вс'.split()[d.weekday()]}      {len(days[d][0]):5}  {days[d][1]:7}")
print('\nСтраницы за 7 дней:'); [print(f'  {n:5}  {p}') for p, n in pages.most_common(12)]
print('\nОткуда пришли за 7 дней (кроме прямых заходов):'); [print(f'  {n:5}  {h}') for h, n in refs.most_common(10)] or print('  —')
