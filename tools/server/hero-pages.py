#!/usr/bin/env python3
"""ROSHIQ: страницы героев для roshiq.ru (раздел /heroes/).

Берёт meta.json, который уже собирает meta-update.py (статистика STRATZ + сборки + матчапы на линии),
и пишет статические страницы:
  <site>/heroes/index.html            — список всех героев
  <site>/heroes/<key>/index.html      — страница героя (роли, винрейт по рангам, сборки, лёгкие и тяжёлые линии)
  <site>/heroes/sitemap.xml           — карта этих страниц для Яндекса и Bing
Шапку и подвал берёт из <site>/meta.html, чтобы раздел выглядел как остальной сайт.

Запуск: python3 hero-pages.py /var/lib/roshiq-meta/meta.json /var/www/roshiq [--only juggernaut] [--patch 7.42a]
Тексты только свои, сгенерированные из цифр: ничего не копируется с других сайтов.
"""
import argparse, html, json, re, sys, os, datetime
from pathlib import Path

SITE = 'https://roshiq.ru'
POS = {'1': ('Керри', 'Carry'), '2': ('Мид', 'Mid'), '3': ('Оффлейн', 'Offlane'), '4': ('Саппорт 4', 'Soft support'), '5': ('Саппорт 5', 'Hard support')}
RANKS = [('HG', 'Рекрут – Страж', 'Herald – Guardian'), ('CA', 'Рыцарь – Герой', 'Crusader – Archon'),
         ('LA', 'Легенда – Властелин', 'Legend – Ancient'), ('DI', 'Божество – Титан', 'Divine – Immortal')]
ATTR = {'S': ('Сила', 'Strength'), 'A': ('Ловкость', 'Agility'), 'I': ('Интеллект', 'Intelligence'), 'U': ('Универсальный', 'Universal')}
PHASE = [('early', 'Начало игры', 'Early game'), ('mid', 'Середина', 'Mid game'), ('late', 'Поздняя игра', 'Late game')]
MIN_GAMES = 300      # меньше матчей на позиции — позицию не показываем
MIN_LANES = 150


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
    # из <head> берём только стили сайта
    css = re.findall(r'<link rel="stylesheet" href="site/[^"]+">', src[:head_end])
    css = [c.replace('href="site/', 'href="/site/') for c in css if 'meta.css' not in c and 'player-1' not in c]
    theme = re.search(r'<script>try\{var a=localStorage.*?</script>', src[:head_end])
    return nav, foot, '\n'.join(css), theme.group(0) if theme else ''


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
<link rel="stylesheet" href="/site/heroes.css?v=2">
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
    ru_short = re.sub(r'\s*\(.*\)$', '', name_ru)
    return (f'<li class="it" title="{esc(why)}" data-en-title="{esc(why_en)}">'
            f'<img src="/site/items/{esc(key[5:])}.png" alt="" width="44" height="32" loading="lazy">'
            f'<span data-en="{esc(name_en)}">{esc(ru_short)}</span></li>')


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


def hero_body(h, d, by_id, patch, neighbours):
    items = d['items']
    pos, tot = hero_positions(h)
    main = pos[0] if pos else None
    ru, en = h['ru'], h['name']
    attr_ru, attr_en = ATTR.get(h['attr'], ('', ''))
    # вводный абзац — из цифр
    if main:
        p, g, w, share = main
        pr, pe = POS[p]
        lead_ru = (f'{ru} — герой атрибута «{attr_ru.lower()}». Чаще всего его берут на позицию «{pr}» '
                   f'({round(share * 100)}% матчей), винрейт там {fmt(pct(w, g))}% за последнюю неделю '
                   f'({num(g)} матчей в рейтинге).')
        lead_en = (f'{en} is a {attr_en.lower()} hero. Most often played as {pe} ({round(share * 100)}% of games) '
                   f'with a {pct(w, g):.1f}% win rate over the last week ({g:,} ranked games).')
    else:
        lead_ru, lead_en = f'{ru} — герой атрибута «{attr_ru.lower()}».', f'{en} is a {attr_en.lower()} hero.'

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
                f'<span data-en="{esc(v["name"])}">{esc(v["ru"])}</span></a>'
                f'<b class="{"up" if good else "down"}">{fmt(val * 100)}%</b></li>')
    lanes_html = ''
    if easy and hard:
        lanes_html = (f'<section class="hcard lanes"><h2>{t("Линия: с кем легко и с кем тяжело", "Laning: easy and hard matchups")}</h2>'
                      f'<div class="two"><div><h3>{t("Чаще выигрывает линию против", "Usually wins lane vs")}</h3><ul>{"".join(lane_li(r, True) for r in easy)}</ul></div>'
                      f'<div><h3>{t("Чаще проигрывает линию против", "Usually loses lane vs")}</h3><ul>{"".join(lane_li(r, False) for r in hard)}</ul></div></div>'
                      f'<p class="note">{t("Доля выигранных и проигранных линий за неделю, пары от 150 линий.", "Share of lanes won and lost over the last week, pairs with 150+ lanes.")}</p></section>')

    prev_h, next_h = neighbours
    nav_html = (f'<nav class="hnav"><a href="/heroes/{v_key(prev_h)}/">← <span data-en="{esc(prev_h["name"])}">{esc(prev_h["ru"])}</span></a>'
                f'<a href="/heroes/">{t("Все герои", "All heroes")}</a>'
                f'<a href="/heroes/{v_key(next_h)}/"><span data-en="{esc(next_h["name"])}">{esc(next_h["ru"])}</span> →</a></nav>')

    cta = (f'<section class="hcta"><div><h2>{t("Такие подсказки — прямо в матче", "Tips like these right inside your match")}</h2>'
           f'<p>{t("ROSHIQ видит драфт и подсказывает сборку и контрпики во время игры. Бесплатно, для Windows.", "ROSHIQ reads the draft and suggests items and counters during the game. Free, for Windows.")}</p></div>'
           f'<a class="btn" href="https://github.com/Baramobatare-hash/ROSHIQ/releases/latest" data-goal="download" data-en="Download ROSHIQ">Скачать ROSHIQ</a></section>')

    src = (f'<p class="src">{t("Статистика", "Stats")}: STRATZ ({esc(d.get("date", ""))}), {t("рейтинговые матчи последней недели", "ranked games of the last week")}. '
           f'{t("Патч", "Patch")} {esc(patch)}. Data provided by STRATZ. {t("ROSHIQ не связан с Valve.", "ROSHIQ is not affiliated with Valve.")}</p>')

    return f'''<header class="page-h hero hhead"><div class="w returnRow"><a class="returnLink" href="/heroes/"><svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg><span data-en="All heroes">Все герои</span></a></div>
<div class="w hhead-in">
<img class="hportrait" src="{portrait(h)}" alt="{esc(ru)}" width="256" height="144">
<div><div class="eyebrow"><span data-en="Dota 2 · {esc(attr_en)}">Dota 2 · {esc(attr_ru)}</span></div>
<h1 data-en="{esc(en)}">{esc(ru)}</h1>
<p class="hsub" data-en="Build, positions and laning · patch {esc(patch)}">Сборка, позиции и линии · патч {esc(patch)}</p>
<p class="lead" data-en="{esc(lead_en)}">{esc(lead_ru)}</p></div></div></header>
<div class="midfield"><div class="w hbody">
<section class="hcard"><h2>{t("Позиции", "Positions")}</h2><ul class="poss">{pos_html}</ul></section>
{rank_html}
{builds_html}
{lanes_html}
{cta}
{nav_html}
{src}
</div></div>'''


def v_key(h): return h['key']


def index_body(heroes, d, patch):
    groups = []
    for a, (ar, ae) in ATTR.items():
        hs = sorted([h for h in heroes if h['attr'] == a], key=lambda h: h['ru'])
        cards = ''.join(f'<li data-q="{esc((h["ru"] + " " + h["name"]).lower())}"><a href="/heroes/{h["key"]}/"><img src="{portrait(h)}" alt="" width="128" height="72" loading="lazy">'
                        f'<b data-en="{esc(h["name"])}">{esc(h["ru"])}</b></a></li>' for h in hs)
        groups.append(f'<section class="hgroup"><h2 data-en="{esc(ae)}">{esc(ar)}</h2><ul class="hgrid">{cards}</ul></section>')
    return f'''<header class="page-h hero hhead hlist"><div class="w returnRow"><a class="returnLink" href="/"><svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg><span data-en="Back">Назад</span></a></div>
<div class="w"><div class="eyebrow" data-en="Dota 2 · Patch {esc(patch)}">Dota 2 · Патч {esc(patch)}</div>
<h1 data-en="Dota 2 heroes">Герои Dota 2</h1>
<p data-en="Builds, positions, win rate by rank and laning matchups for every hero. Updated weekly from ranked games.">Сборки, позиции, винрейт по рангам и линии для каждого героя. Обновляется раз в неделю по рейтинговым матчам.</p>
<input type="search" id="hsearch" placeholder="Найти героя" data-en-placeholder="Find a hero" autocomplete="off">
</div></header>
<div class="midfield"><div class="w hbody">{"".join(groups)}
<p class="src">Data provided by STRATZ ({esc(d.get("date", ""))}). ROSHIQ не связан с Valve.</p></div></div>
<script>(function(){{var s=document.getElementById('hsearch');if(!s)return;s.addEventListener('input',function(){{var q=s.value.trim().toLowerCase();document.querySelectorAll('.hgrid li').forEach(function(li){{li.hidden=q&&li.dataset.q.indexOf(q)<0}})}})}})();</script>'''


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('meta'); ap.add_argument('site')
    ap.add_argument('--only', default=None); ap.add_argument('--patch', default='7.42a')
    ap.add_argument('--patch-file', default=None, help='файл с названием патча (одна строка), чтобы менять его без правки кода')
    a = ap.parse_args()
    if a.patch_file and Path(a.patch_file).exists():
        a.patch = Path(a.patch_file).read_text(encoding='utf-8').strip() or a.patch
    d = json.loads(Path(a.meta).read_text(encoding='utf-8'))
    site = Path(a.site)
    fp = frame(site)
    # адрес страницы — из английского имени: /heroes/anti-mage/, /heroes/natures-prophet/
    for h in d['heroes']:
        h['key'] = re.sub(r'[^a-z0-9]+', '-', h['name'].lower().replace("'", '')).strip('-')
    heroes = sorted(d['heroes'], key=lambda h: h['ru'])
    by_id = {h['id']: h for h in heroes}
    out = site / 'heroes'; out.mkdir(exist_ok=True)
    urls = [f'{SITE}/heroes/']
    for i, h in enumerate(heroes):
        if a.only and h['key'] != a.only: continue
        nb = (heroes[i - 1], heroes[(i + 1) % len(heroes)])
        title = f'{h["ru"]} ({h["name"]}) — сборка, позиции и линии в Dota 2 {a.patch} · ROSHIQ'
        pos, _ = hero_positions(h)
        desc = (f'{h["ru"]} в патче {a.patch}: ' + (f'чаще всего {POS[pos[0][0]][0].lower()}, винрейт {fmt(pct(pos[0][2], pos[0][1]))}%. ' if pos else '')
                + 'Сборка по позициям, винрейт по рангам, с кем легко и тяжело стоять на линии. Обновляется каждую неделю.')
        url = f'{SITE}/heroes/{h["key"]}/'
        ld = {"@context": "https://schema.org", "@type": "Article", "headline": title, "inLanguage": "ru", "url": url,
              "dateModified": d.get('date'), "publisher": {"@type": "Organization", "name": "ROSHIQ", "url": SITE},
              "about": {"@type": "VideoGame", "name": "Dota 2"}}
        body = hero_body(h, d, by_id, a.patch, nb)
        (out / h['key']).mkdir(exist_ok=True)
        (out / h['key'] / 'index.html').write_text(page(title, desc, url, body, fp, ld), encoding='utf-8')
        urls.append(url)
    if not a.only:
        (out / 'index.html').write_text(page(f'Герои Dota 2 {a.patch}: сборки, позиции и линии · ROSHIQ',
                                             f'Сборки и статистика всех героев Dota 2 в патче {a.patch}: позиции, винрейт по рангам, лёгкие и тяжёлые линии. Обновляется каждую неделю.',
                                             f'{SITE}/heroes/', index_body(heroes, d, a.patch), fp), encoding='utf-8')
        today = d.get('date') or datetime.date.today().isoformat()
        sm = ''.join(f'<url><loc>{u}</loc><lastmod>{today}</lastmod><changefreq>weekly</changefreq></url>' for u in urls)
        (out / 'sitemap.xml').write_text(f'<?xml version="1.0" encoding="UTF-8"?><urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">{sm}</urlset>', encoding='utf-8')
    print(len(urls) - 1, 'hero pages')


if __name__ == '__main__':
    main()
