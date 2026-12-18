#!/usr/bin/env python3
"""ROSHIQ: страницы героев для roshiq.ru (раздел /heroes/).

Берёт meta.json, который уже собирает meta-update.py (статистика STRATZ + сборки + матчапы на линии),
и пишет статические страницы:
  <site>/heroes/index.html            — список всех героев
  <site>/heroes/<key>/index.html      — страница героя (роли, винрейт по рангам, сборки, лёгкие и тяжёлые линии)
  <site>/heroes/sitemap.xml           — карта этих страниц для Яндекса и Bing
Шапку и подвал берёт из <site>/meta.html, чтобы раздел выглядел как остальной сайт.

Блок «Что изменилось в патче»: официальный список изменений Valve (dota2.com/datafeed, ru + en)
и винрейт героя по неделям. История винрейта копится в <site>/heroes/_data/winrate.json
(при первом запуске берётся tools/server/hero-winrate-seed.json, если лежит рядом со скриптом).

Запуск: python3 hero-pages.py /var/lib/roshiq-meta/meta.json /var/www/roshiq [--only juggernaut] [--patch 7.42a] [--offline]
Тексты свои, сгенерированные из цифр; изменения патча — из официального списка Valve со ссылкой на него.
"""
import argparse, html, json, re, sys, os, datetime, shutil, urllib.request
from pathlib import Path

SITE = 'https://roshiq.ru'
POS = {'1': ('Керри', 'Carry'), '2': ('Мид', 'Mid'), '3': ('Оффлейн', 'Offlane'), '4': ('Саппорт 4', 'Soft support'), '5': ('Саппорт 5', 'Hard support')}
RANKS = [('HG', 'Рекрут – Страж', 'Herald – Guardian'), ('CA', 'Рыцарь – Герой', 'Crusader – Archon'),
         ('LA', 'Легенда – Властелин', 'Legend – Ancient'), ('DI', 'Божество – Титан', 'Divine – Immortal')]
ATTR = {'S': ('Сила', 'Strength'), 'A': ('Ловкость', 'Agility'), 'I': ('Интеллект', 'Intelligence'), 'U': ('Универсальный', 'Universal')}
PHASE = [('early', 'Начало игры', 'Early game'), ('mid', 'Середина', 'Mid game'), ('late', 'Поздняя игра', 'Late game')]
MIN_GAMES = 300      # меньше матчей на позиции — позицию не показываем
MIN_LANES = 150
VALVE = 'https://www.dota2.com/datafeed/'
ABIL_ICON = 'https://cdn.cloudflare.steamstatic.com/apps/dota2/images/dota_react/abilities/'
MSK = datetime.timezone(datetime.timedelta(hours=3))
MON_RU = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря']
MON_RU_S = ['янв', 'фев', 'мар', 'апр', 'мая', 'июн', 'июл', 'авг', 'сен', 'окт', 'ноя', 'дек']
MON_EN = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']
PATCH_SHOW = 10      # столько строк изменений видно сразу, остальное — под «Показать все»


def esc(s): return html.escape(str(s), quote=True)
def pct(w, g): return 100.0 * w / g if g else 0.0
def fmt(p): return f'{p:.1f}'.replace('.', ',')
def num(n): return f'{n:,}'.replace(',', ' ')


def t(ru, en, tag='span', cls=''):
    c = f' class="{cls}"' if cls else ''
    return f'<{tag}{c} data-en="{esc(en)}">{esc(ru)}</{tag}>'


def frame(site: Path):
    """Шапка и подвал из meta.html; относительные ссылки делаем абсолютными (страницы лежат в подпапках)."""
    src = (site / 'meta.html').read_text(encoding='utf-8')
    head_end = src.index('<body')
    body_start = src.index('>', head_end) + 1
    main_start = src.index('<main')
    foot_start = src.index('</main>') + len('</main>')
    nav = src[body_start:main_start]
    foot = src[foot_start:]
    foot = re.sub(r'<script src="site/meta\.js[^"]*"></script>', '', foot)

    def absolutize(s):
        s = re.sub(r'(href|src)="site/', r'\1="/site/', s)
        s = s.replace('href="./"', 'href="/"').replace('href="app/"', 'href="/app/"')
        s = re.sub(r'href="([a-z]+\.html)"', r'href="/\1"', s)
        return s
    nav, foot = absolutize(nav), absolutize(foot)
    if 'href="/heroes/"' not in nav:
        nav = nav.replace('<a href="/contest.html"', '<a href="/heroes/" data-en="Heroes">Герои</a>\n<a href="/contest.html"', 1)
    if 'href="/items/"' not in nav:
        nav = nav.replace('<a href="/heroes/" data-en="Heroes">Герои</a>', '<a href="/heroes/" data-en="Heroes">Герои</a><a href="/items/" data-en="Items">Предметы</a>', 1)
    # из <head> берём только стили сайта
    css = re.findall(r'<link rel="stylesheet" href="site/[^"]+">', src[:head_end])
    css = [c.replace('href="site/', 'href="/site/') for c in css if 'meta.css' not in c and 'player-1' not in c]
    theme = re.search(r'<script>try\{var a=localStorage.*?</script>', src[:head_end])
    # счётчик Яндекс Метрики — тот же, что на главной (он сам проверяет домен)
    idx = (site / 'index.html').read_text(encoding='utf-8')
    ym = re.search(r'<!-- Yandex\.Metrika counter -->.*?<!-- /Yandex\.Metrika counter -->', idx, re.S)
    theme_html = (theme.group(0) if theme else '') + ('\n' + ym.group(0) if ym else '')
    return nav, foot, '\n'.join(css), theme_html


def page(title, desc, canonical, body, frame_parts, ld=None):
    nav, foot, css, theme = frame_parts
    ldj = f'<script type="application/ld+json">{json.dumps(ld, ensure_ascii=False)}</script>' if ld else ''
    return f'''<!doctype html><html lang="ru"><head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>{esc(title)}</title>
<meta name="description" content="{esc(desc)}">
<link rel="canonical" href="{canonical}">
<meta property="og:type" content="article"><meta property="og:title" content="{esc(title)}"><meta property="og:description" content="{esc(desc)}">
<meta property="og:url" content="{canonical}"><meta property="og:image" content="{SITE}/site/og.png"><meta property="og:locale" content="ru_RU">
<meta name="referrer" content="no-referrer">
<link rel="icon" href="/site/favicon.png">
{theme}
{css}
<link rel="stylesheet" href="/site/heroes.css?v=7">
{ldj}
</head>
<body class="inner heroes">
{nav}<main id="main">
{body}
</main>{foot}'''


def portrait(h):
    return f'/site/portraits/{h["id"]}.png' if h['id'] != 150 else 'https://cdn.cloudflare.steamstatic.com/apps/dota2/images/dota_react/heroes/bex.png'


def item_chip(key, items):
    it = items.get(key)
    name_en, name_ru, why = (it[0], it[1], it[5]) if it else (key[5:].replace('_', ' ').title(),) * 2 + ('',)
    why_en = it[6] if it else ''
    inner = f'<img src="/site/items/{esc(key[5:])}.png" alt="" width="44" height="32" loading="lazy"><span>{esc(name_en)}</span>'
    if it: inner = f'<a href="/items/{esc(key[5:].replace("_", "-"))}/">{inner}</a>'   # страница есть у всех предметов из meta.json
    return f'<li class="it" title="{esc(why)}" data-en-title="{esc(why_en)}">{inner}</li>'   # названия предметов — только английские


def hero_positions(h):
    allr = h['stats'].get('ALL', {})
    tot = sum(g for g, w in allr.values()) or 1
    out = [(p, g, w, g / tot) for p, (g, w) in allr.items() if g >= MIN_GAMES]
    out.sort(key=lambda x: -x[1])
    return out, tot


def lanes(h, by_id):
    rows = []
    for vid, (g, w, d, l) in h['lanes'].items():
        v = by_id.get(int(vid))
        if not v or g < MIN_LANES: continue
        rows.append((v, g, w / g, l / g, (w - l) / g))
    rows.sort(key=lambda r: -r[4])
    return rows[:6], list(reversed(rows[-6:])) if len(rows) >= 12 else rows[::-1][:6]


def overall(h):
    """Общая сила героя за неделю: поправка на винрейт с учётом объёма выборки (как в meta.js)."""
    g = sum(x[0] for x in h['stats'].get('ALL', {}).values()); w = sum(x[1] for x in h['stats'].get('ALL', {}).values())
    return (100 * w / g - 50) * .18 * g / (g + 1500) if g else 0.0


def short_why(text, name):
    """«…против: Juggernaut» → «…»: имя героя на его же странице не нужно."""
    text = re.sub(r':\s*' + re.escape(name) + r'$', '', text)
    return re.sub(r'\s+(против|vs|of|from)$', '', text)


def rule_hits(rules, enemy, cand):
    """Как matches() в meta.js: правило срабатывает, если у врага есть признак a, а у кандидата — признак b."""
    out = []
    for a, b, w, ru, en in rules:
        if b in cand['tags'] and a in enemy['tags']:
            out.append((float(w), ru.replace('{e}', enemy['name']).replace('{a}', enemy['name']),
                        en.replace('{e}', enemy['name']).replace('{a}', enemy['name'])))
    return sorted(out, key=lambda r: -r[0])


def top_sum(hits):
    return sum(r[0] / (i + 1) for i, r in enumerate(hits[:3]))


def lane_edge(h, v):
    """(w - l) / (n + 350) — линия героя h против v, как в meta.js; плюс доля выигранных линий."""
    r = h['lanes'].get(str(v['id'])) or h['lanes'].get(v['id'])
    if not r: return 0.0, None
    n, w, d_, l = r
    return (w - l) / (n + 350), (w / n if n >= MIN_LANES else None)


def counters(h, heroes, d):
    """Кто контрит героя, кого контрит он и с кем он хорошо играет — по правилам признаков и статистике линий."""
    vs_him, him_vs, allies = [], [], []
    for c in heroes:
        if c is h: continue
        # c против h
        hit = rule_hits(d['counter'], h, c); back = rule_hits(d['counter'], c, h)
        le, lw = lane_edge(c, h)
        val = top_sum(hit) - .65 * top_sum(back) + 2.4 * le + .25 * overall(c)
        if hit or (lw and lw > .5): vs_him.append((val, c, hit, lw))
        # h против c
        hit2 = rule_hits(d['counter'], c, h)
        le2, lw2 = lane_edge(h, c)
        val2 = top_sum(hit2) - .65 * top_sum(rule_hits(d['counter'], h, c)) + 2.4 * le2 + .25 * overall(c)
        if hit2 or (lw2 and lw2 > .5): him_vs.append((val2, c, hit2, lw2))
        # союзники: правила синергии в обе стороны
        syn = rule_hits(d['synergy'], c, h) + rule_hits(d['synergy'], h, c)
        syn.sort(key=lambda r: -r[0])
        if syn: allies.append((top_sum(syn) + .25 * overall(c), c, syn, None))
    key = lambda r: -r[0]
    return (sorted([r for r in vs_him if r[0] > 0], key=key)[:6],
            sorted([r for r in him_vs if r[0] > 0], key=key)[:6],
            sorted(allies, key=key)[:6])


# ---------- изменения патча (официальный список Valve) и винрейт по неделям ----------

def fetch_cached(url, cache: Path, offline=False):
    """JSON с сайта Valve; если сайт не ответил — последняя сохранённая копия."""
    if not offline:
        try:
            req = urllib.request.Request(url, headers={'User-Agent': 'ROSHIQ-heroes/1.0 (+https://roshiq.ru)'})
            with urllib.request.urlopen(req, timeout=25) as r:
                raw = r.read()
            data = json.loads(raw.decode('utf-8-sig'))
            cache.parent.mkdir(parents=True, exist_ok=True)
            tmp = cache.with_suffix('.tmp'); tmp.write_bytes(raw); tmp.replace(cache)
            return data
        except Exception as e:
            print('valve fetch failed:', url, e, file=sys.stderr)
    try:
        return json.loads(cache.read_text(encoding='utf-8-sig'))
    except Exception:
        return None


def clean_note(s):
    s = re.sub(r'<br\s*/?>', ' ', str(s or ''), flags=re.I)
    s = html.unescape(re.sub(r'<[^>]+>', '', s))
    return re.sub(r'\s+', ' ', s).strip()


def note_list(x):
    if not isinstance(x, list): return []
    out = [(int(n.get('indent_level') or 0), clean_note(n['note'])) for n in x
           if isinstance(n, dict) and clean_note(n.get('note'))]
    base = min((lv for lv, _ in out), default=0)      # у Valve основные пункты часто идут с отступом 1
    return [(lv - base, txt) for lv, txt in out]


def hero_groups(e, abil):
    """Запись героя из patchnotes → [(ключ, заголовок ru, заголовок en, иконка, [(отступ, текст)])]."""
    out = []
    for key, val in e.items():
        if key == 'hero_notes':
            n = note_list(val)
            if n: out.append(('g', 'Общее', 'General', None, n))
        elif key == 'abilities' and isinstance(val, list):
            for ab in val:
                if not isinstance(ab, dict): continue
                n = note_list(ab.get('ability_notes'))
                if not n: continue
                aid = ab.get('ability_id')
                internal, name = abil.get(aid, ('', ''))
                name = name or ab.get('ability_name') or 'Способность'
                out.append((f'a{aid}', name, name, ABIL_ICON + internal + '.png' if internal else None, n))
        elif key == 'talent_notes':
            n = note_list(val)
            if n: out.append(('t', 'Таланты', 'Talents', None, n))
        elif isinstance(val, list) and val and all(isinstance(x, dict) for x in val):
            n = note_list(val)
            if n:
                out.append((key, 'Прочее', 'Other', None, n)); continue
            for j, f in enumerate(val):   # аспекты и всё, что Valve добавит позже: заголовок + вложенные списки заметок
                notes = [x for k2, v2 in f.items() if isinstance(v2, list) for x in note_list(v2)]
                if not notes: continue
                title = next((clean_note(v2) for k2, v2 in f.items() if isinstance(v2, str) and ('title' in k2 or 'name' in k2) and clean_note(v2)), '')
                out.append((f'{key}{j}', title or 'Аспект', title or 'Facet', None, notes))
    return out


def load_patches(site: Path, patch: str, offline=False):
    """Все версии текущей линейки (7.42, 7.42a, …): {ver, ts, ru:{hero_id: группы}, en:{…}}; новые сверху."""
    cache = site / 'heroes' / '_data'
    plist = fetch_cached(VALVE + 'patchnoteslist?language=english', cache / 'patchlist.json', offline) or []
    plist = plist.get('patches', plist) if isinstance(plist, dict) else plist
    all_ts = sorted((int(p.get('patch_timestamp') or 0), str(p.get('patch_number') or '')) for p in plist if isinstance(p, dict))
    m = re.match(r'\d+\.\d+', patch or '')
    line = [(ts, v) for ts, v in all_ts if m and re.fullmatch(re.escape(m.group(0)) + r'[a-z]?', v)]
    if not line: return [], all_ts
    ab = fetch_cached(VALVE + 'abilitylist?language=english', cache / 'abilities.json', offline) or {}
    rows = (((ab.get('result') or {}).get('data') or {}).get('itemabilities')) or []
    abil = {r.get('id'): (r.get('name') or '', r.get('name_english_loc') or r.get('name_loc') or '') for r in rows if isinstance(r, dict)}
    out = []
    for ts, ver in reversed(line):
        one = {'ver': ver, 'ts': ts}
        for lang, valve_lang in (('ru', 'russian'), ('en', 'english')):
            d = fetch_cached(f'{VALVE}patchnotes?version={ver}&language={valve_lang}', cache / f'pn-{ver}-{lang}.json', offline) or {}
            one[lang] = {int(e['hero_id']): hero_groups(e, abil) for e in (d.get('heroes') or [])
                         if isinstance(e, dict) and str(e.get('hero_id', '')).isdigit()}
        out.append(one)
    return out, all_ts


def winrate_history(site: Path, d):
    """История винрейта по неделям; дописывает свежую неделю из meta.json."""
    f = site / 'heroes' / '_data' / 'winrate.json'
    seed = Path(__file__).with_name('hero-winrate-seed.json')
    try:
        hist = json.loads(f.read_text(encoding='utf-8'))
    except Exception:
        try: hist = json.loads(seed.read_text(encoding='utf-8'))
        except Exception: hist = {'dates': [], 'h': {}}
    date = d.get('date') or ''
    fresh = date and (not hist['dates'] or date > hist['dates'][-1])
    if fresh:
        n = len(hist['dates'])
        hist['dates'].append(date)
        for h in d['heroes']:
            g = sum(x[0] for x in h['stats'].get('ALL', {}).values()); w = sum(x[1] for x in h['stats'].get('ALL', {}).values())
            row = hist['h'].setdefault(str(h['id']), [])
            row += [[0, 0]] * (n - len(row))
            row.append([g, w])
        for row in hist['h'].values():
            row += [[0, 0]] * (len(hist['dates']) - len(row))
    if fresh or not f.exists():
        f.parent.mkdir(parents=True, exist_ok=True)
        tmp = f.with_suffix('.tmp'); tmp.write_text(json.dumps(hist, separators=(',', ':')), encoding='utf-8'); tmp.replace(f)
    return hist


def live_patch(date_s, all_ts):
    """Какой патч шёл бóльшую часть недели перед датой обновления статистики."""
    try:
        mid = datetime.datetime.fromisoformat(date_s).replace(tzinfo=MSK) - datetime.timedelta(days=3.5)
    except Exception:
        return ''
    cur = ''
    for ts, v in all_ts:
        if ts <= mid.timestamp(): cur = v
    return cur


def chart(pts, marks):
    """Винрейт по неделям: линия с заливкой выше/ниже 50%, подписи на точках, отметки патчей.
    pts — [(timestamp, винрейт, матчи, подпись ru, подпись en)], marks — [(timestamp, версия)]."""
    t0, t1 = pts[0][0], pts[-1][0]
    span = (t1 - t0) or 1
    X = lambda ts: 7 + 86 * (ts - t0) / span                     # % ширины, края — под подписи
    vals = [v for _, v, *_ in pts]
    lo, hi = min(vals + [50.0]) - 1.2, max(vals + [50.0]) + 1.6
    Y = lambda v: 100 * (hi - v) / (hi - lo)                      # % высоты области графика
    xy = [(X(ts), Y(v)) for ts, v, *_ in pts]
    y50 = Y(50)
    d = f'M{xy[0][0]:.2f},{xy[0][1]:.2f}'
    for i in range(1, len(xy)):                                   # мягкая кривая без выбросов за точки
        (x0, y0), (x1, y1) = xy[i - 1], xy[i]
        cx = (x1 - x0) / 2.6
        d += f' C{x0 + cx:.2f},{y0:.2f} {x1 - cx:.2f},{y1:.2f} {x1:.2f},{y1:.2f}'
    area = d + f' L{xy[-1][0]:.2f},{y50:.2f} L{xy[0][0]:.2f},{y50:.2f} Z'
    svg = (f'<svg viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">'
           f'<defs><linearGradient id="gUp" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="var(--good)" stop-opacity=".38"/>'
           f'<stop offset="1" stop-color="var(--good)" stop-opacity=".04"/></linearGradient>'
           f'<linearGradient id="gDn" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="var(--bad)" stop-opacity=".38"/>'
           f'<stop offset="1" stop-color="var(--bad)" stop-opacity=".04"/></linearGradient>'
           f'<clipPath id="cUp"><rect x="0" y="0" width="100" height="{y50:.2f}"/></clipPath>'
           f'<clipPath id="cDn"><rect x="0" y="{y50:.2f}" width="100" height="{100 - y50:.2f}"/></clipPath></defs>'
           f'<path d="{area}" fill="url(#gUp)" clip-path="url(#cUp)"/><path d="{area}" fill="url(#gDn)" clip-path="url(#cDn)"/>'
           f'<line class="l50" x1="0" x2="100" y1="{y50:.2f}" y2="{y50:.2f}"/>'
           f'<path class="ln" d="{d}"/></svg>')
    mk = ''.join(f'<i class="pm" style="left:{X(ts):.2f}%"><em>{esc(v)}</em></i>' for ts, v in marks if t0 < ts < t1)
    dots = ''
    for i, ((x, y), (ts, v, g, lr, le)) in enumerate(zip(xy, pts)):
        cls = ('up' if v >= 50 else 'dn') + (' last' if i == len(pts) - 1 else '')
        dots += (f'<span class="pt {cls}" style="left:{x:.2f}%;top:{y:.2f}%" title="{esc(lr)}: {fmt(v)}% · {num(g)} матчей">'
                 f'<b>{fmt(v)}%</b></span>'
                 f'<small class="dt" style="left:{x:.2f}%" data-en="{esc(le)}">{esc(lr)}</small>')
    return (f'<div class="chart"><div class="plot">{svg}<span class="y50" style="top:{y50:.2f}%">50%</span>{mk}{dots}</div>'
            f'</div>')


def week_lbl(s):
    """Неделя перед датой обновления: «18–24 ноября», «30 ноября – 6 декабря»."""
    end = datetime.date.fromisoformat(s) - datetime.timedelta(days=1)
    beg = end - datetime.timedelta(days=6)
    if beg.month == end.month:
        return f'{beg.day}–{end.day} {MON_RU[end.month - 1]}', f'{MON_EN[end.month - 1]} {beg.day}–{end.day}'
    return (f'{beg.day} {MON_RU[beg.month - 1]} – {end.day} {MON_RU[end.month - 1]}',
            f'{MON_EN[beg.month - 1]} {beg.day} – {MON_EN[end.month - 1]} {end.day}')


def date_lbl(s):
    y, m, dd = map(int, s.split('-'))
    return f'{dd} {MON_RU_S[m - 1]}', f'{MON_EN[m - 1]} {dd}'


def patch_body(h, patches, hist, all_ts):
    line_name = patches[-1]['ver'] if patches else ''
    # винрейт по неделям, начиная с первой недели текущей линейки патчей
    trend = ''
    rows = hist.get('h', {}).get(str(h['id']), [])
    start = (patches[-1]['ts'] if patches else 0) + 6 * 86400
    pts = []
    for ds, gw in zip(hist.get('dates', []), rows):
        try: dts = datetime.datetime.fromisoformat(ds).replace(tzinfo=MSK).timestamp()
        except Exception: continue
        if dts < start or not gw or gw[0] < MIN_GAMES: continue
        lr, le = week_lbl(ds)
        pts.append((dts - 3.5 * 86400, 100 * gw[1] / gw[0], gw[0], lr, le, ds))   # точка — середина недели
    pts = pts[-10:]
    if len(pts) >= 2:
        delta = pts[-1][1] - pts[0][1]
        d0r, d0e = (f'недели {pts[0][3]}', f'the week of {pts[0][4]}')
        if abs(delta) < .5:
            sr, se = f'С {d0r} винрейт почти не изменился', f'Win rate has barely moved since {d0e}'
        else:
            up = delta > 0
            sr = f'С {d0r} винрейт {"вырос" if up else "упал"} на {fmt(abs(delta))}%'
            se = f'Win rate {"up" if up else "down"} {abs(delta):.1f}% since {d0e}'
        cls = 'up' if delta >= .5 else 'down' if delta <= -.5 else ''
        now = pts[-1][1]
        marks = [(p['ts'], p['ver']) for p in patches]
        trend = (f'<div class="ptrend"><div class="pt-head"><p class="pt-sum {cls}" data-en="{esc(se)}">{esc(sr)}</p>'
                 f'<p class="pt-now"><span data-en="now">сейчас</span><b class="{"up" if now >= 50 else "down"}">{fmt(now)}%</b></p></div>'
                 f'{chart([q[:5] for q in pts], marks)}'
                 f'<p class="note">{t("Винрейт за неделю перед каждой датой, все ранги и позиции, данные STRATZ. Пунктир — 50%, вертикальная линия — выход патча.", "Win rate over the week before each date, all ranks and roles, STRATZ data. Dashed line is 50%, vertical line marks a patch release.")}</p></div>')

    vers = []
    for p in patches:
        ru_g = p['ru'].get(h['id']) or []
        en_g = p['en'].get(h['id']) or []
        if not ru_g and not en_g: continue
        ru_g = ru_g or en_g
        en_by = {g[0]: g for g in en_g}
        dt = datetime.datetime.fromtimestamp(p['ts'], MSK)
        head = (f'<h3><a href="https://www.dota2.com/patches/{esc(p["ver"])}" target="_blank" rel="noopener">{esc(p["ver"])}</a>'
                f'<span data-en="{MON_EN[dt.month - 1]} {dt.day}">{dt.day} {MON_RU[dt.month - 1]}</span></h3>')
        shown, vis_notes, groups_vis, groups_more, total = 0, 0, [], [], sum(len(g[4]) for g in ru_g)
        for key, tr, te, icon, notes in ru_g:
            eg = en_by.get(key)
            en_notes = eg[4] if eg and len(eg[4]) == len(notes) else [None] * len(notes)
            img = f'<img src="{esc(icon)}" alt="" width="32" height="32" loading="lazy" onerror="this.remove()">' if icon else ''
            li = ''.join(f'<li class="i{min(lv, 3)}"' + (f' data-en="{esc(en[1])}"' if en else '') + f'>{esc(txt)}</li>'
                         for (lv, txt), en in zip(notes, en_notes))
            grp = f'<div class="pg"><h4>{img}<span data-en="{esc(te)}">{esc(tr)}</span></h4><ul>{li}</ul></div>'
            if shown < PATCH_SHOW or total <= PATCH_SHOW + 3:
                groups_vis.append(grp); vis_notes += len(notes)
            else:
                groups_more.append(grp)
            shown += len(notes)
        more = ''
        if groups_more:
            n_more = total - vis_notes
            more = (f'<details class="pmore"><summary data-en="Show all changes ({n_more} more)">Показать остальные изменения ({n_more})</summary>'
                    f'{"".join(groups_more)}</details>')
        vers.append(f'<div class="pver">{head}{"".join(groups_vis)}{more}</div>')

    if not vers and not trend:
        return ''
    if not vers:
        names = ' и '.join(p['ver'] for p in reversed(patches)) if patches else ''
        vers_html = (f'<p class="pnone" data-en="The hero was not changed directly in {esc(names.replace(" и ", " and "))}: the win rate moves because of general changes and other heroes.">'
                     f'В {esc(names)} героя напрямую не меняли: винрейт двигается из-за общих изменений и других героев.</p>') if names else ''
    else:
        vers_html = ''.join(vers)
    title = f'Что изменилось в патче {line_name}' if line_name else 'Как менялся винрейт'
    title_en = f'What changed in patch {line_name}' if line_name else 'Win rate by week'
    src = (f'<p class="note">{t("Изменения — из официального списка Valve", "Changes are from Valve’s official patch notes")}: '
           + ', '.join(f'<a href="https://www.dota2.com/patches/{esc(p["ver"])}" target="_blank" rel="noopener">{esc(p["ver"])}</a>' for p in patches)
           + '.</p>') if patches else ''
    return f'<section class="hcard patch" id="patch"><h2>{t(title, title_en)}</h2>{trend}{vers_html}{src}</section>'


LORE_FILE = Path(__file__).with_name('hero-lore.json')
try:
    LORE = json.loads(LORE_FILE.read_text(encoding='utf-8')) if LORE_FILE.exists() else {}
except Exception as e:
    print('lore:', e); LORE = {}


def lore_body(h):
    """«История героя»: свой пересказ (не текст Valve) и ссылка на официальную страницу героя."""
    x = LORE.get(h['key'])
    if not x: return ''
    off = 'https://www.dota2.com/hero/' + re.sub(r'[^a-z0-9]', '', h['name'].lower())
    return (f'<section class="hcard lore" id="lore"><h2>{t("История героя", "Hero story")}</h2>'
            f'<p class="lore-t" data-en="{esc(x["en"])}">{esc(x["ru"])}</p>'
            f'<p class="note">{t("Пересказ ROSHIQ. Официальная история — на", "Retold by ROSHIQ. The official story is on")} '
            f'<a href="{off}" target="_blank" rel="noopener">dota2.com</a>.</p></section>')


def hero_body(h, d, by_id, patch, neighbours, patch_html=''):
    items = d['items']
    pos, tot = hero_positions(h)
    main = pos[0] if pos else None
    ru = en = h['name']   # имена героев — только английские
    attr_ru, attr_en = ATTR.get(h['attr'], ('', ''))
    # вводный абзац — из цифр
    if main:
        p, g, w, share = main
        pr, pe = POS[p]
        lead_ru = (f'{ru} — герой атрибута «{attr_ru.lower()}». Чаще всего его берут на позицию «{pr}» '
                   f'({round(share * 100)}% матчей), винрейт там {fmt(pct(w, g))}% за последнюю неделю '
                   f'({num(g)} матчей в рейтинге).')
        lead_en = (f'{en} is {"an" if attr_en[0].lower() in "aeiou" else "a"} {attr_en.lower()} hero. Most often played as {pe} ({round(share * 100)}% of games) '
                   f'with a {pct(w, g):.1f}% win rate over the last week ({g:,} ranked games).')
    else:
        lead_ru, lead_en = f'{ru} — герой атрибута «{attr_ru.lower()}».', f'{en} is {"an" if attr_en[0].lower() in "aeiou" else "a"} {attr_en.lower()} hero.'

    # позиции
    pos_html = ''.join(
        f'<li><b>{t(*POS[p])}</b><span class="bar"><i style="width:{max(3, round(s * 100))}%"></i></span>'
        f'<em>{round(s * 100)}%</em><small>{t("винрейт", "win rate")} {fmt(pct(w, g))}%</small></li>' for p, g, w, s in pos)

    # винрейт по рангам на основной позиции
    rank_html = ''
    if main:
        cells = []
        for code, rr, re_ in RANKS:
            gw = h['stats'].get(code, {}).get(main[0])
            if not gw or gw[0] < MIN_GAMES: continue
            wr = pct(gw[1], gw[0])
            cls = 'up' if wr >= 51 else 'down' if wr < 49 else ''
            cells.append(f'<li class="{cls}"><span data-en="{esc(re_)}">{esc(rr)}</span><b>{fmt(wr)}%</b><small>{num(gw[0])} {t("матчей", "games")}</small></li>')
        if cells:
            rank_html = (f'<section class="hcard"><h2>{t("Винрейт по рангам", "Win rate by rank")} · '
                         f'{t(*POS[main[0]])}</h2><ul class="ranks">{"".join(cells)}</ul></section>')

    # сборки
    builds = []
    order = [p for p, *_ in pos] + [p for p in h['builds'] if p not in [x[0] for x in pos]]
    for p in order:
        b = h['builds'].get(p)
        if not b: continue
        phases = ''.join(
            f'<div class="phase"><h3 data-en="{esc(pe)}">{esc(pr)}</h3><ul class="items">{"".join(item_chip(k, items) for k in b.get(ph, []))}</ul></div>'
            for ph, pr, pe in PHASE if b.get(ph))
        builds.append(f'<section class="hcard build"><h2>{t("Сборка", "Build")} · {t(*POS[p])}</h2>{phases}</section>')
    builds_html = ''.join(builds[:2])

    # линии
    easy, hard = lanes(h, by_id)
    def lane_li(r, good):
        v, g, w, l, _ = r
        val = w if good else l
        return (f'<li><a href="/heroes/{esc(v_key(v))}/"><img src="{portrait(v)}" alt="" width="72" height="40" loading="lazy">'
                f'<span>{esc(v["name"])}</span></a>'
                f'<b class="{"up" if good else "down"}">{fmt(val * 100)}%</b></li>')
    lanes_html = ''
    if easy and hard:
        lanes_html = (f'<section class="hcard lanes"><h2>{t("Линия: с кем легко и с кем тяжело", "Laning: easy and hard matchups")}</h2>'
                      f'<div class="two"><div><h3>{t("Чаще выигрывает линию против", "Usually wins lane vs")}</h3><ul>{"".join(lane_li(r, True) for r in easy)}</ul></div>'
                      f'<div><h3>{t("Чаще проигрывает линию против", "Usually loses lane vs")}</h3><ul>{"".join(lane_li(r, False) for r in hard)}</ul></div></div>'
                      f'<p class="note">{t("Доля выигранных и проигранных линий за неделю, пары от 150 линий.", "Share of lanes won and lost over the last week, pairs with 150+ lanes.")}</p></section>')

    # контрпики и союзники
    cv, cw, ca = counters(h, list(by_id.values()), d)
    def cli(r, lane_txt):
        val, v, hits, lw = r
        if hits:
            why = f'<small data-en="{esc(short_why(short_why(hits[0][2], en), v["name"]))}">{esc(short_why(short_why(hits[0][1], en), v["name"]))}</small>'
        elif lw:
            why = f'<small data-en="{esc(lane_txt[1])} {fmt(lw * 100)}%">{esc(lane_txt[0])} {fmt(lw * 100)}%</small>'
        else:
            why = ''
        return (f'<li><a href="/heroes/{esc(v_key(v))}/"><img src="{portrait(v)}" alt="" width="72" height="40" loading="lazy">'
                f'<span><b>{esc(v["name"])}</b>{why}</span></a></li>')
    counters_html = ''
    if cv or cw:
        cols = []
        if cv: cols.append(f'<div class="bad"><h3>{t(f"Кто контрит {en}", f"Who counters {en}")}</h3><ul>'
                           + ''.join(cli(r, ("Линия выиграна:", "Lane won:")) for r in cv) + '</ul></div>')
        if cw: cols.append(f'<div class="good"><h3>{t(f"Кого контрит {en}", f"{en} counters")}</h3><ul>'
                           + ''.join(cli(r, ("Линия выиграна:", "Lane won:")) for r in cw) + '</ul></div>')
        if ca: cols.append(f'<div class="ally"><h3>{t(f"С кем хорошо играет", f"Good allies")}</h3><ul>'
                           + ''.join(cli(r, ("", "")) for r in ca) + '</ul></div>')
        counters_html = (f'<section class="hcard counters"><h2>{t(f"Контрпики {en}", f"{en} counters")}</h2><div class="three">{"".join(cols)}</div>'
                         f'<p class="note">{t("Подбор по свойствам героев (иллюзии, невидимость, мобильность и т. д.) и статистике линий за неделю — так же, как в драфт-помощнике ROSHIQ.", "Based on hero traits (illusions, invisibility, mobility and so on) and last week’s laning stats — the same logic as the ROSHIQ draft helper.")}</p></section>')

    prev_h, next_h = neighbours
    nav_html = (f'<nav class="hnav"><a href="/heroes/{v_key(prev_h)}/">← <span>{esc(prev_h["name"])}</span></a>'
                f'<a href="/heroes/">{t("Все герои", "All heroes")}</a>'
                f'<a href="/heroes/{v_key(next_h)}/"><span>{esc(next_h["name"])}</span> →</a></nav>')

    cta = (f'<section class="hcta"><div><h2>{t("Такие подсказки — прямо в матче", "Tips like these right inside your match")}</h2>'
           f'<p>{t("ROSHIQ видит драфт и подсказывает сборку и контрпики во время игры. Бесплатно, для Windows.", "ROSHIQ reads the draft and suggests items and counters during the game. Free, for Windows.")}</p></div>'
           f'<a class="btn" href="https://github.com/Baramobatare-hash/ROSHIQ/releases/latest" data-goal="download" data-en="Download ROSHIQ">Скачать ROSHIQ</a></section>')

    src = (f'<p class="src">{t("Статистика", "Stats")}: STRATZ ({esc(d.get("date", ""))}), {t("рейтинговые матчи последней недели", "ranked games of the last week")}. '
           f'{t("Патч", "Patch")} {esc(patch)}. Data provided by STRATZ. {t("ROSHIQ не связан с Valve.", "ROSHIQ is not affiliated with Valve.")}</p>')

    return f'''<header class="page-h hero hhead"><div class="w returnRow"><a class="returnLink" href="/heroes/"><svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg><span data-en="All heroes">Все герои</span></a></div>
<div class="w hhead-in">
<img class="hportrait" src="{portrait(h)}" alt="{esc(ru)}" width="256" height="144">
<div><div class="eyebrow"><span data-en="Dota 2 · {esc(attr_en)}">Dota 2 · {esc(attr_ru)}</span></div>
<h1>{esc(en)}</h1>
<p class="hsub" data-en="Build, counters and laning · patch {esc(patch)}">Сборка, контрпики и линии · патч {esc(patch)}</p>
<p class="lead" data-en="{esc(lead_en)}">{esc(lead_ru)}</p></div></div></header>
<div class="midfield"><div class="w hbody">
<section class="hcard"><h2>{t("Позиции", "Positions")}</h2><ul class="poss">{pos_html}</ul></section>
{rank_html}
{patch_html}
{builds_html}
{counters_html}
{lanes_html}
{lore_body(h)}
{cta}
{nav_html}
{src}
</div></div>'''


def v_key(h): return h['key']


def index_body(heroes, d, patch):
    groups = []
    for a, (ar, ae) in ATTR.items():
        hs = sorted([h for h in heroes if h['attr'] == a], key=lambda h: h['name'])
        cards = ''.join(f'<li data-q="{esc((h["ru"] + " " + h["name"]).lower())}"><a href="/heroes/{h["key"]}/"><img src="{portrait(h)}" alt="" width="128" height="72" loading="lazy">'
                        f'<b>{esc(h["name"])}</b></a></li>' for h in hs)
        groups.append(f'<section class="hgroup"><h2 data-en="{esc(ae)}">{esc(ar)}</h2><ul class="hgrid">{cards}</ul></section>')
    return f'''<header class="page-h hero hhead hlist"><div class="w returnRow"><a class="returnLink" href="/"><svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg><span data-en="Back">Назад</span></a></div>
<div class="w"><div class="eyebrow" data-en="Dota 2 · Patch {esc(patch)}">Dota 2 · Патч {esc(patch)}</div>
<h1 data-en="Dota 2 heroes">Герои Dota 2</h1>
<p data-en="Builds, positions, win rate by rank and laning matchups for every hero. Updated weekly from ranked games.">Сборки, позиции, винрейт по рангам и линии для каждого героя. Обновляется раз в неделю по рейтинговым матчам.</p>
<input type="search" id="hsearch" placeholder="Найти героя" data-en-placeholder="Find a hero" autocomplete="off">
<p class="ilink"><a href="/items/" data-en="All items: who buys what →">Все предметы: кто что собирает →</a></p>
</div></header>
<div class="midfield"><div class="w hbody">{"".join(groups)}
<p class="src">Data provided by STRATZ ({esc(d.get("date", ""))}). ROSHIQ не связан с Valve.</p></div></div>
<script>(function(){{var s=document.getElementById('hsearch');if(!s)return;s.addEventListener('input',function(){{var q=s.value.trim().toLowerCase();document.querySelectorAll('.hgrid li').forEach(function(li){{li.hidden=q&&li.dataset.q.indexOf(q)<0}})}})}})();</script>'''


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('meta'); ap.add_argument('site')
    ap.add_argument('--only', default=None); ap.add_argument('--patch', default='7.42a')
    ap.add_argument('--patch-file', default=None, help='файл с названием патча (одна строка), чтобы менять его без правки кода')
    ap.add_argument('--offline', action='store_true', help='не ходить на сайт Valve, брать сохранённые копии')
    a = ap.parse_args()
    if a.patch_file and Path(a.patch_file).exists():
        a.patch = Path(a.patch_file).read_text(encoding='utf-8').strip() or a.patch
    d = json.loads(Path(a.meta).read_text(encoding='utf-8'))
    site = Path(a.site)
    fp = frame(site)
    # адрес страницы — из английского имени: /heroes/anti-mage/, /heroes/natures-prophet/
    for h in d['heroes']:
        h['key'] = re.sub(r'[^a-z0-9]+', '-', h['name'].lower().replace("'", '')).strip('-')
    heroes = sorted(d['heroes'], key=lambda h: h['name'])
    by_id = {h['id']: h for h in heroes}
    out = site / 'heroes'; out.mkdir(exist_ok=True)
    urls = [f'{SITE}/heroes/']
    patches, all_ts = load_patches(site, a.patch, a.offline)
    hist = winrate_history(site, d) if not a.only else (json.loads((out / '_data' / 'winrate.json').read_text(encoding='utf-8'))
                                                        if (out / '_data' / 'winrate.json').exists() else winrate_history(site, d))
    changed = 0
    for i, h in enumerate(heroes):
        if a.only and h['key'] != a.only: continue
        nb = (heroes[i - 1], heroes[(i + 1) % len(heroes)])
        title = f'{h["name"]} — сборка, контрпики и линии в Dota 2 {a.patch} · ROSHIQ'
        pos, _ = hero_positions(h)
        desc = (f'{h["name"]} в патче {a.patch}: ' + (f'чаще всего {POS[pos[0][0]][0].lower()}, винрейт {fmt(pct(pos[0][2], pos[0][1]))}%. ' if pos else '')
                + 'Что изменилось в патче, сборка по позициям, кто контрит героя, винрейт по рангам и линии. Обновляется каждую неделю.')
        url = f'{SITE}/heroes/{h["key"]}/'
        ld = {"@context": "https://schema.org", "@type": "Article", "headline": title, "inLanguage": "ru", "url": url,
              "dateModified": d.get('date'), "publisher": {"@type": "Organization", "name": "ROSHIQ", "url": SITE},
              "about": {"@type": "VideoGame", "name": "Dota 2"}}
        ph = patch_body(h, patches, hist, all_ts)
        changed += 'class="pver"' in ph
        body = hero_body(h, d, by_id, a.patch, nb, ph)
        (out / h['key']).mkdir(exist_ok=True)
        (out / h['key'] / 'index.html').write_text(page(title, desc, url, body, fp, ld), encoding='utf-8')
        urls.append(url)
    if not a.only:
        (out / 'index.html').write_text(page(f'Герои Dota 2 {a.patch}: сборки, контрпики и линии · ROSHIQ',
                                             f'Сборки и статистика всех героев Dota 2 в патче {a.patch}: позиции, винрейт по рангам, лёгкие и тяжёлые линии. Обновляется каждую неделю.',
                                             f'{SITE}/heroes/', index_body(heroes, d, a.patch), fp), encoding='utf-8')
        today = d.get('date') or datetime.date.today().isoformat()
        sm = ''.join(f'<url><loc>{u}</loc><lastmod>{today}</lastmod><changefreq>weekly</changefreq></url>' for u in urls)
        (out / 'sitemap.xml').write_text(f'<?xml version="1.0" encoding="UTF-8"?><urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">{sm}</urlset>', encoding='utf-8')
    print(len(urls) - 1, 'hero pages;', 'patches:', ','.join(p['ver'] for p in patches) or 'none',
          '; heroes changed:', changed, '; winrate weeks:', len(hist.get('dates', [])))
    # страницы предметов (/items/) — из тех же данных; если модуля или прав на папку нет, герои всё равно готовы
    ip = Path(__file__).with_name('item-pages.py')
    if ip.exists() and not a.only:
        try:
            import importlib.util
            spec = importlib.util.spec_from_file_location('item_pages', ip)
            m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m)
            print(m.build(sys.modules[__name__], d, site, fp, a.patch, heroes), 'item pages')
        except Exception as e:
            print('item pages failed:', e)


if __name__ == '__main__':
    main()
