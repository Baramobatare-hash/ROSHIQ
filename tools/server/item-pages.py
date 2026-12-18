#!/usr/bin/env python3
"""ROSHIQ · страницы предметов: roshiq.ru/items/ и /items/<предмет>/.

Вызывается из hero-pages.py после страниц героев (те же данные meta.json, тот же каркас страницы).
На странице предмета: зачем его собирают, на каких героях и позициях он стоит в сборке
(ранняя игра / середина / поздняя), против чего помогает и каким героям подходит.
Сборки — из той же недельной статистики STRATZ, что и на страницах героев.
"""
from pathlib import Path

STAGES = [('early', 'Ранняя игра', 'Early game'), ('mid', 'Середина игры', 'Mid game'), ('late', 'Поздняя игра', 'Late game')]
GROUPS = {'early': ('Ранние предметы', 'Early items'), 'mid': ('Предметы середины игры', 'Mid-game items'), 'late': ('Поздние предметы', 'Late items')}
# свойства из meta.json → подпись
TAGS = {
    'caster': ('заклинатели', 'casters'), 'channeling': ('долгие заклинания', 'channelled spells'), 'evasion': ('уклонение', 'evasion'),
    'fragile': ('хрупкие герои', 'fragile heroes'), 'heal': ('лечение', 'healing'), 'hex': ('превращения', 'hexes'),
    'high_armor': ('высокая броня', 'high armour'), 'illusions': ('иллюзии', 'illusions'), 'initiator': ('инициаторы', 'initiators'),
    'invisibility': ('невидимость', 'invisibility'), 'late_game': ('поздняя игра', 'late game'), 'lifesteal': ('вампиризм', 'lifesteal'),
    'magic_burst': ('магический урон', 'magic burst'), 'mana_dependent': ('зависимость от маны', 'mana dependency'),
    'melee': ('ближний бой', 'melee'), 'mobility': ('мобильность', 'mobility'), 'passive_reliant': ('пассивные способности', 'passive abilities'),
    'physical_burst': ('физический урон', 'physical burst'), 'ranged': ('дальний бой', 'ranged'), 'right_click': ('упор на атаки', 'right-click damage'),
    'root': ('обездвиживание', 'roots'), 'save': ('спасение союзников', 'saving allies'), 'silence': ('молчание', 'silences'),
    'slow': ('замедления', 'slows'), 'stun': ('оглушения', 'stuns'), 'summons': ('призванные существа', 'summons'), 'tanky': ('живучие герои', 'tanky heroes'),
}


def slug(key): return key[5:].replace('_', '-')


def build(hp, d, site: Path, fp, patch, heroes):
    esc, t, POS, SITE = hp.esc, hp.t, hp.POS, hp.SITE
    items = d.get('items') or {}
    games = {h['id']: sum(v[0] for v in h['stats'].get('ALL', {}).values()) for h in heroes}
    # кто и когда собирает предмет: key -> [(hero, pos, stage)]
    use = {}
    for h in heroes:
        for p, b in (h.get('builds') or {}).items():
            for st, _, _ in STAGES:
                for k in b.get(st) or []:
                    use.setdefault(k, []).append((h, p, st))
    keys = sorted((k for k in use if k in items), key=lambda k: items[k][0].lower())
    if not keys: return 0
    out = site / 'items'; out.mkdir(exist_ok=True)

    def main_stage(k):
        c = {s: 0 for s, _, _ in STAGES}
        for _, _, st in use[k]: c[st] += 1
        return max(c, key=c.get)

    def icon(k, w=88, h=64): return f'<img src="/site/items/{esc(k[5:])}.png" alt="" width="{w}" height="{h}" loading="lazy">'

    def chips(tags):
        return ''.join(f'<li data-en="{esc(TAGS[x][1])}">{esc(TAGS[x][0])}</li>' for x in tags if x in TAGS)

    back = '<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg>'
    urls = [f'{SITE}/items/']
    for i, k in enumerate(keys):
        en, ru, poss, against, fits, why_ru, why_en = (items[k] + [''] * 7)[:7]
        rows = use[k]
        stages_html = ''
        for st, sr, se in STAGES:
            by = {}   # один герой — одна карточка, позиции через точку
            for h, p, s2 in rows:
                if s2 == st: by.setdefault(h['id'], (h, set()))[1].add(p)
            hs = sorted(by.values(), key=lambda x: -games.get(x[0]['id'], 0))
            if not hs: continue
            def pl(ps, j): return ' · '.join(POS[p][j] for p in sorted(ps))
            cards = ''.join(f'<li><a href="/heroes/{h["key"]}/"><img src="{hp.portrait(h)}" alt="" width="128" height="72" loading="lazy">'
                            f'<b>{esc(h["name"])}</b><i data-en="{esc(pl(ps, 1))}">{esc(pl(ps, 0))}</i></a></li>' for h, ps in hs)
            stages_html += f'<section class="hcard"><h2>{t(sr, se)} · {len(hs)}</h2><ul class="hgrid igh">{cards}</ul></section>'
        pos_list = [p for p in ('1', '2', '3', '4', '5') if '*' in poss or p in poss]
        pos_html = ''.join(f'<li data-en="{esc(POS[p][1])}">{esc(POS[p][0])}</li>' for p in pos_list)
        tags_html = ''
        if against: tags_html += f'<section class="hcard"><h2>{t("Помогает против", "Good against")}</h2><ul class="tagl">{chips(against)}</ul></section>'
        fits_clean = [x for x in fits if not x.startswith('!')]
        if fits_clean: tags_html += f'<section class="hcard"><h2>{t("Подходит героям", "Suits heroes with")}</h2><ul class="tagl">{chips(fits_clean)}</ul></section>'
        n_heroes = len({r[0]['id'] for r in rows})
        prev_k, next_k = keys[i - 1], keys[(i + 1) % len(keys)]
        nav_html = (f'<nav class="hnav"><a href="/items/{slug(prev_k)}/">← <span>{esc(items[prev_k][0])}</span></a>'
                    f'<a href="/items/">{t("Все предметы", "All items")}</a>'
                    f'<a href="/items/{slug(next_k)}/"><span>{esc(items[next_k][0])}</span> →</a></nav>')
        alias = f'<p class="hsub">{esc(ru)}</p>' if ru and ru != en else ''
        body = f'''<header class="page-h hero hhead"><div class="w returnRow"><a class="returnLink" href="/items/">{back}<span data-en="All items">Все предметы</span></a></div>
<div class="w hhead-in">
<img class="hportrait iportrait" src="/site/items/{esc(k[5:])}.png" alt="{esc(en)}" width="176" height="128">
<div><div class="eyebrow" data-en="Dota 2 · Item · patch {esc(patch)}">Dota 2 · Предмет · патч {esc(patch)}</div>
<h1>{esc(en)}</h1>{alias}
<p class="lead" data-en="{esc(why_en)}">{esc(why_ru)}</p>
<p class="hsub" data-en="In the builds of {n_heroes} heroes">В сборках {n_heroes} героев</p></div></div></header>
<div class="midfield"><div class="w hbody">
<section class="hcard"><h2>{t("Позиции", "Positions")}</h2><ul class="tagl">{pos_html}</ul></section>
{stages_html}
{tags_html}
<section class="hcta"><div><h2>{t("Сборка под твой матч — прямо в игре", "A build for your match, right in the game")}</h2><p>{t("ROSHIQ смотрит на драфт и подсказывает, какие предметы собрать против именно этих врагов. Бесплатно, для Windows.", "ROSHIQ reads the draft and suggests items against these exact enemies. Free, for Windows.")}</p></div>
<a class="btn" href="https://github.com/Baramobatare-hash/ROSHIQ/releases/latest" data-goal="download" data-en="Download ROSHIQ">Скачать ROSHIQ</a></section>
{nav_html}
<p class="src">{t("Сборки", "Builds")}: STRATZ ({esc(d.get("buildDate") or d.get("date", ""))}), {t("рейтинговые матчи последней недели", "ranked games of the last week")}. {t("Патч", "Patch")} {esc(patch)}. Data provided by STRATZ. {t("ROSHIQ не связан с Valve.", "ROSHIQ is not affiliated with Valve.")}</p>
</div></div>'''
        title = f'{en} в Dota 2 {patch}: на каких героях собирать · ROSHIQ'
        top = ', '.join(r[0]['name'] for r in sorted(rows, key=lambda r: -games.get(r[0]['id'], 0))[:4])
        desc = f'{en}' + (f' ({ru})' if ru and ru != en else '') + f': {why_ru.rstrip(".")}. В сборках {n_heroes} героев в патче {patch}: {top} и другие. Когда собирать и против чего помогает.'
        url = f'{SITE}/items/{slug(k)}/'
        (out / slug(k)).mkdir(exist_ok=True)
        (out / slug(k) / 'index.html').write_text(hp.page(title, desc, url, body, fp), encoding='utf-8')
        urls.append(url)

    groups = []
    for st, _, _ in STAGES:
        ks = [k for k in keys if main_stage(k) == st]
        cards = ''.join(f'<li data-q="{esc((items[k][0] + " " + items[k][1]).lower())}"><a href="/items/{slug(k)}/">{icon(k)}<b>{esc(items[k][0])}</b>'
                        f'<i>{len({r[0]["id"] for r in use[k]})}</i></a></li>' for k in ks)
        if ks: groups.append(f'<section class="hgroup"><h2 data-en="{esc(GROUPS[st][1])}">{esc(GROUPS[st][0])}</h2><ul class="igrid">{cards}</ul></section>')
    index = f'''<header class="page-h hero hhead hlist"><div class="w returnRow"><a class="returnLink" href="/heroes/">{back}<span data-en="Heroes">Герои</span></a></div>
<div class="w"><div class="eyebrow" data-en="Dota 2 · Patch {esc(patch)}">Dota 2 · Патч {esc(patch)}</div>
<h1 data-en="Dota 2 items">Предметы Dota 2</h1>
<p data-en="Which heroes buy each item, on which position and at what stage of the game. The number is how many heroes have the item in their build. Updated weekly from ranked games.">На каких героях собирают каждый предмет, на какой позиции и в какой момент игры. Число — в сборках скольких героев он стоит. Обновляется раз в неделю по рейтинговым матчам.</p>
<input type="search" id="hsearch" placeholder="Найти предмет" data-en-placeholder="Find an item" autocomplete="off">
</div></header>
<div class="midfield"><div class="w hbody">{"".join(groups)}
<p class="src">Data provided by STRATZ ({esc(d.get("buildDate") or d.get("date", ""))}). ROSHIQ не связан с Valve.</p></div></div>
<script>(function(){{var s=document.getElementById('hsearch');if(!s)return;s.addEventListener('input',function(){{var q=s.value.trim().toLowerCase();document.querySelectorAll('.igrid li').forEach(function(li){{li.hidden=q&&li.dataset.q.indexOf(q)<0}})}})}})();</script>'''
    (out / 'index.html').write_text(hp.page(f'Предметы Dota 2 {patch}: на каких героях собирать · ROSHIQ',
                                            f'Все предметы Dota 2 в патче {patch}: на каких героях и позициях их собирают, в какой момент игры и против чего они помогают. Обновляется каждую неделю.',
                                            f'{SITE}/items/', index, fp), encoding='utf-8')
    sm = ''.join(f'<url><loc>{u}</loc><changefreq>weekly</changefreq></url>' for u in urls)
    (out / 'sitemap.xml').write_text(f'<?xml version="1.0" encoding="UTF-8"?><urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">{sm}</urlset>', encoding='utf-8')
    return len(keys)
