#!/usr/bin/env python3
"""ROSHIQ: страница «Матчи Dota 2» (roshiq.ru/matches/) — идут сейчас, расписание и результаты.

Данные — бесплатный план PandaScore (Fixtures): /dota2/matches/running, /upcoming, /past.
Ключ берётся из переменной PANDASCORE_TOKEN (systemd читает его из /etc/roshiq.env).
Логотипы команд сохраняются в /matches/logos/, чтобы всё грузилось с roshiq.ru.
Каркас (шапка, подвал, стили) — тот же, что у страниц героев: frame() и page() из hero-pages.py.
Если PandaScore недоступен, старая страница остаётся как есть.

Запуск: matches-page.py SITE_DIR [--sample data.json]
"""
import argparse, datetime, html, importlib.util, json, os, re, sys, urllib.parse, urllib.request
from pathlib import Path

API = 'https://api.pandascore.co/dota2/matches'
SITE = 'https://roshiq.ru'
MSK = datetime.timezone(datetime.timedelta(hours=3))
TOP_TIERS = {'s', 'a'}


def tier_group(tier):
    """Уровень турнира PandaScore → Tier 1 (S, A), Tier 2 (B), Tier 3 (C, D, без уровня — любительские лиги и квалификации)."""
    return 1 if tier in ('s', 'a') else 2 if tier == 'b' else 3
UA = 'ROSHIQ/1.0 (+https://roshiq.ru)'
ROSTERS = {}

here = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('hero_pages', here / 'hero-pages.py')
hp = importlib.util.module_from_spec(spec); spec.loader.exec_module(hp)
esc, t = hp.esc, hp.t

WD = ['пн', 'вт', 'ср', 'чт', 'пт', 'сб', 'вс']
WD_EN = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun']
MON = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря']
MON_EN = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']


# ---------- загрузка
def fetch(kind, token, params):
    q = urllib.parse.urlencode(params, safe='[],:')
    req = urllib.request.Request(f'{API}/{kind}?{q}', headers={'Authorization': f'Bearer {token}', 'Accept': 'application/json', 'User-Agent': UA})
    with urllib.request.urlopen(req, timeout=25) as r:
        return json.load(r)


def load(token):
    # Tier 3 даёт много матчей — берём по две страницы (до 5 запросов за запуск, лимит 1000 в час).
    # Прошедшие — только завершённые за 4 дня: без диапазона в начало списка попадают матчи без времени начала.
    now = datetime.datetime.now(datetime.timezone.utc)
    rng = (now - datetime.timedelta(days=4)).strftime('%Y-%m-%dT%H:%M:%SZ') + ',' + now.strftime('%Y-%m-%dT%H:%M:%SZ')

    def pages(kind, params):
        out = []
        for pg in (1, 2):
            got = fetch(kind, token, dict(params, per_page=100, page=pg))
            out += got
            if len(got) < 100: break
        return out
    return {
        'running': fetch('running', token, {'per_page': 100}),
        'upcoming': pages('upcoming', {'sort': 'begin_at'}),
        'past': pages('past', {'sort': '-begin_at', 'filter[status]': 'finished', 'range[begin_at]': rng}),
    }


def logo(url, team_id, logos: Path):
    """Логотип команды — копия на нашем сервере; если скачать не вышло, вернём None (будет заглушка с буквами)."""
    if not url or not team_id: return None
    ext = (re.search(r'\.(png|jpe?g|webp|svg)(?:\?|$)', url, re.I) or [None, 'png'])[1].lower()
    name = f'{int(team_id)}.{ext}'
    p = logos / name
    if not p.exists():
        try:
            req = urllib.request.Request(url, headers={'User-Agent': UA})
            with urllib.request.urlopen(req, timeout=10) as r:
                data = r.read(600_000)
            if len(data) < 100: return None
            p.write_bytes(data)
        except Exception:
            return None
    return f'/matches/logos/{name}'


# ---------- нормализация
def when(m):
    s = m.get('begin_at') or m.get('scheduled_at')
    return datetime.datetime.fromisoformat(s.replace('Z', '+00:00')).astimezone(MSK) if s else None


def rosters(team_ids, token, cache: Path):
    # Составы команд: /dota2/teams с игроками. Кэш на 12 часов — составы меняются редко, а лимит API общий.
    try: db = json.loads(cache.read_text(encoding='utf-8'))
    except Exception: db = {}
    now = datetime.datetime.now(datetime.timezone.utc).timestamp()
    need = [i for i in sorted(team_ids) if i and (str(i) not in db or now - db[str(i)].get('t', 0) > 43200)]
    for k in range(0, min(len(need), 300), 100):
        part = need[k:k + 100]
        try:
            req = urllib.request.Request(f'https://api.pandascore.co/dota2/teams?' + urllib.parse.urlencode({'filter[id]': ','.join(map(str, part)), 'per_page': 100}, safe='[],'),
                                         headers={'Authorization': f'Bearer {token}', 'Accept': 'application/json', 'User-Agent': UA})
            with urllib.request.urlopen(req, timeout=25) as r: got = json.load(r)
        except Exception as e:
            print('rosters: fetch failed', e); break
        found = set()
        for tm in got:
            names = [(pl.get('name') or '').strip() for pl in (tm.get('players') or []) if pl.get('active', True) is not False]
            db[str(tm.get('id'))] = {'t': now, 'p': [n for n in names if n][:7]}; found.add(tm.get('id'))
        for i in part:
            if i not in found: db[str(i)] = {'t': now, 'p': []}
    try:
        tmp = cache.with_suffix('.tmp'); tmp.write_text(json.dumps(db, ensure_ascii=False), encoding='utf-8'); tmp.replace(cache)
    except Exception as e: print('rosters: save failed', e)
    return {int(k): v.get('p') or [] for k, v in db.items() if k.isdigit()}


EXTRA = {}
try: EXTRA = json.loads((Path(__file__).with_name('rosters-extra.json')).read_text(encoding='utf-8')).get('teams', {})
except Exception: pass


def roster_of(tm):
    # Ручной состав (шоу-турниры) важнее: у стримерских команд PandaScore путает игроков
    key = re.sub(r'[^a-z0-9]', '', re.sub(r'\bteam\b', '', (tm.get('name') or '').lower()))
    if tm.get('name') != 'TBD' and key in EXTRA: return EXTRA[key]
    return ROSTERS.get(tm['id']) or []


def norm(m, logos):
    teams = []
    score = {r.get('team_id'): r.get('score', 0) for r in (m.get('results') or [])}
    for o in (m.get('opponents') or [])[:2]:
        op = o.get('opponent') or {}
        teams.append({'id': op.get('id'), 'name': op.get('name') or 'TBD', 'short': op.get('acronym') or (op.get('name') or 'TBD')[:4].upper(),
                      'logo': logo(op.get('image_url'), op.get('id'), logos) if logos else op.get('image_url'), 'score': score.get(op.get('id'), 0)})
    while len(teams) < 2: teams.append({'id': None, 'name': 'TBD', 'short': 'TBD', 'logo': None, 'score': 0})
    tour = m.get('tournament') or {}; serie = m.get('serie') or {}; league = m.get('league') or {}
    tier = (tour.get('tier') or serie.get('tier') or '').lower()
    streams = m.get('streams_list') or []
    st = next((s for s in streams if (s.get('language') or '') == 'ru'), None) or next((s for s in streams if s.get('main')), None) or (streams[0] if streams else None)
    # все трансляции: русские первыми, потом основная; Twitch и Kick можно смотреть прямо на сайте
    order = sorted(streams, key=lambda s: ((s.get('language') or '') != 'ru', not s.get('main')))
    embeds, seen = [], set()
    for s_ in order:
        k = stream_kind(s_.get('raw_url') or '')
        if not k or k[1].lower() in seen: continue
        seen.add(k[1].lower()); embeds.append({'k': k[0], 'c': k[1], 'l': (s_.get('language') or '').upper()[:2], 'u': s_.get('raw_url')})
    bo = m.get('number_of_games') or 1
    fmt = f'Bo{bo}' if (m.get('match_type') or 'best_of') == 'best_of' else f'до {bo} побед'
    event = ' '.join(x for x in [league.get('name'), serie.get('full_name') or serie.get('name')] if x).strip()
    return {'id': m.get('id'), 'status': m.get('status'), 'at': when(m), 'teams': teams, 'winner': m.get('winner_id'), 'tier': tier,
            'event': event or tour.get('name') or 'Dota 2', 'stage': tour.get('name') or '', 'fmt': fmt,
            'stream': st.get('raw_url') if st else None, 'stream_ru': bool(st and st.get('language') == 'ru'), 'embeds': embeds[:5]}


def stream_kind(url):
    """Ссылка на трансляцию → ('twitch' | 'kick', канал); остальные площадки встроить нельзя."""
    mm = re.match(r'https?://(?:www\.|m\.)?(twitch\.tv|kick\.com)/([A-Za-z0-9_]{2,40})/?(?:[?#].*)?$', url.strip())
    if not mm or mm.group(2).lower() in ('videos', 'directory', 'popout', 'search'): return None
    return ('twitch' if mm.group(1) == 'twitch.tv' else 'kick', mm.group(2))


# ---------- плеер прямо на странице (Twitch / Kick)
PLAYER = '''<div id="tv" hidden role="dialog" aria-modal="true" aria-label="Трансляция"><div class="tv-box">
<div class="tv-top"><b class="tv-t"></b><div class="tv-tabs"></div><a class="tv-ext" target="_blank" rel="noopener nofollow"></a>
<button type="button" class="tv-x" aria-label="Закрыть"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><path d="M6 6l12 12M18 6L6 18"/></svg></button></div>
<div class="tv-main"><div class="tv-player"><iframe title="Трансляция" allow="autoplay; fullscreen; picture-in-picture" allowfullscreen></iframe></div>
<div class="tv-chat"><iframe title="Чат трансляции"></iframe></div></div></div></div>
<script>(function(){var tv=document.getElementById('tv');if(!tv)return;var pl=tv.querySelector('.tv-player iframe'),ch=tv.querySelector('.tv-chat iframe'),
tabs=tv.querySelector('.tv-tabs'),ext=tv.querySelector('.tv-ext'),host=location.hostname,list=[],pushed=false;
function name(s){return (s.k==='twitch'?'Twitch':'Kick')}
function pick(i){var s=list[i];if(!s)return;
pl.src=s.k==='twitch'?'https://player.twitch.tv/?channel='+encodeURIComponent(s.c)+'&parent='+host+'&autoplay=true&muted=false':'https://player.kick.com/'+encodeURIComponent(s.c)+'?autoplay=true';
var chat=s.k==='twitch';tv.classList.toggle('nochat',!chat);ch.src=chat?'https://www.twitch.tv/embed/'+encodeURIComponent(s.c)+'/chat?parent='+host+'&darkpopout':'about:blank';
ext.href=s.u;ext.textContent=name(s)+' \u2197';
[].forEach.call(tabs.children,function(b,j){b.classList.toggle('on',j===i)})}
function open(btn){try{list=JSON.parse(btn.dataset.s)}catch(e){return}tv.querySelector('.tv-t').textContent=btn.dataset.t||'';
tabs.innerHTML='';list.forEach(function(s,i){var b=document.createElement('button');b.type='button';b.textContent=(s.l?s.l+' · ':'')+s.c;b.title=name(s);b.onclick=function(){pick(i)};tabs.appendChild(b)});
tabs.hidden=list.length<2;tv.hidden=false;document.documentElement.classList.add('tv-open');pick(0);
try{history.pushState({tv:1},'');pushed=true}catch(e){}if(window.ym)try{ym(window.YMID||0,'reachGoal','watch')}catch(e){}}
function close(fromPop){if(tv.hidden)return;tv.hidden=true;pl.src='about:blank';ch.src='about:blank';document.documentElement.classList.remove('tv-open');
if(pushed&&!fromPop){pushed=false;try{history.back()}catch(e){}}pushed=false}
document.addEventListener('click',function(e){var b=e.target.closest&&e.target.closest('.watch.wplay');if(b){e.preventDefault();open(b)}});
tv.querySelector('.tv-x').onclick=function(){close()};tv.addEventListener('click',function(e){if(e.target===tv)close()});
document.addEventListener('keydown',function(e){if(e.key==='Escape')close()});window.addEventListener('popstate',function(){close(true)});})();</script>'''


# ---------- вёрстка
def team_html(tm, side, win=None):
    lg = (f'<img src="{esc(tm["logo"])}" alt="" width="40" height="40" loading="lazy">' if tm['logo']
          else f'<i>{esc(tm["short"][:3])}</i>')
    cls = ' win' if win is True else (' lose' if win is False else '')
    return (f'<div class="tm {side}{cls}">{lg}<b class="nm" title="{esc(tm["name"])}">{esc(tm["name"])}</b>'
            f'<b class="ab" title="{esc(tm["name"])}">{esc(tm["short"])}</b></div>')


def match_html(m, mode):
    a, b = m['teams']
    at = m['at']
    time = at.strftime('%H:%M') if at else '—'
    if mode == 'live':
        mid = f'<div class="sc live"><b>{a["score"]}</b><span>:</span><b>{b["score"]}</b><em>LIVE</em></div>'
    elif mode == 'past':
        mid = f'<div class="sc"><b>{a["score"]}</b><span>:</span><b>{b["score"]}</b></div>'
    else:
        mid = f'<div class="sc soon"><b>{time}</b><small>{esc(m["fmt"])}</small></div>'
    wa = wb = None
    if mode == 'past' and m['winner']:
        wa, wb = m['winner'] == a['id'], m['winner'] == b['id']
    watch = ''
    if mode == 'live' and m['embeds']:
        e0 = m['embeds'][0]
        ru = ' (RU)' if e0['l'] == 'RU' else ''
        title = f'{a["name"]} — {b["name"]}'
        watch = (f'<button type="button" class="watch wplay" data-s="{esc(json.dumps(m["embeds"], ensure_ascii=False))}" data-t="{esc(title)}">'
                 f'<svg width="12" height="12" viewBox="0 0 12 12" aria-hidden="true"><path d="M2 1l9 5-9 5z" fill="currentColor"/></svg>'
                 f'{t("Смотреть здесь" + ru, "Watch here" + ru)}</button>'
                 f'<a class="ext" href="{esc(e0["u"])}" target="_blank" rel="noopener nofollow" title="{esc(e0["u"])}">{"Twitch" if e0["k"] == "twitch" else "Kick"} ↗</a>')
    elif m['stream'] and mode != 'past':
        lab = t('Смотреть' + (' (RU)' if m['stream_ru'] else ''), 'Watch' + (' (RU)' if m['stream_ru'] else ''))
        watch = f'<a class="watch" href="{esc(m["stream"])}" target="_blank" rel="noopener nofollow">{lab}</a>'
    meta = f'<span class="ev">{esc(m["event"])}</span>' + (f'<span class="st">{esc(m["stage"])}</span>' if m['stage'] and m['stage'] not in m['event'] else '')
    meta += f'<span class="ft">{esc(m["fmt"])}</span>' if mode != 'soon' else ''
    g = tier_group(m['tier'])
    top = ' top' if g == 1 else ''
    meta = f'<span class="tier t{g}">Tier {g}</span>' + meta
    ra, rb = roster_of(a), roster_of(b)
    ros = (f'<div class="ros"><span class="l">{esc(" · ".join(ra))}</span><span class="r">{esc(" · ".join(rb))}</span></div>' if ra or rb else '')
    return (f'<li class="mt{top}" data-g="{g}" data-tier="{esc(m["tier"] or "-")}"><div class="row">{team_html(a, "l", wa)}{mid}{team_html(b, "r", wb)}</div>'
            f'{ros}<div class="meta">{meta}{watch}</div></li>')


def day_title(d, today):
    ru = 'Сегодня' if d == today else 'Завтра' if d == today + datetime.timedelta(days=1) else 'Вчера' if d == today - datetime.timedelta(days=1) else ''
    full = f'{WD[d.weekday()]}, {d.day} {MON[d.month - 1]}'
    en = f'{WD_EN[d.weekday()]}, {MON_EN[d.month - 1]} {d.day}'
    lead = f'{ru} · ' if ru else ''
    lead_en = {'Сегодня': 'Today · ', 'Завтра': 'Tomorrow · ', 'Вчера': 'Yesterday · '}.get(ru, '')
    return f'<h3 data-en="{esc(lead_en + en)}">{esc(lead + full)}</h3>'


def grouped(items, mode, today, reverse=False):
    days = {}
    for m in items:
        if m['at']: days.setdefault(m['at'].date(), []).append(m)
    out = []
    for d in sorted(days, reverse=reverse):
        ms = sorted(days[d], key=lambda m: m['at'], reverse=reverse)
        out.append(f'<div class="day">{day_title(d, today)}<ul class="mlist">{"".join(match_html(m, mode) for m in ms)}</ul></div>')
    return ''.join(out)


def body(data, now):
    today = now.date()
    live = data['running']
    soon = [m for m in data['upcoming'] if m['at'] and m['at'] <= now + datetime.timedelta(days=8)]
    past = [m for m in data['past'] if m['status'] == 'finished' and m['at'] and m['at'] >= now - datetime.timedelta(days=4)]
    groups = {tier_group(m['tier']) for m in live + soon + past}
    # по умолчанию Tier 1, только если там есть что смотреть сейчас или впереди; иначе — все матчи
    pref = '1' if any(tier_group(m['tier']) == 1 for m in live + soon) else 'all'
    BACK = '<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 12H4m7-7-7 7 7 7"/></svg>'
    upd = now.strftime('%H:%M')
    cnt = {g: sum(1 for m in live + soon + past if tier_group(m['tier']) == g) for g in (1, 2, 3)}
    tips = {1: 'Крупные турниры', 2: 'Средние турниры', 3: 'Любительские лиги и квалификации'}
    tier_buttons = ''.join(f'<button type="button" data-f="{g}" title="{tips[g]}"' + (' disabled' if not cnt[g] else '') + f'>Tier {g}<span>{cnt[g]}</span></button>' for g in (1, 2, 3))
    tier_buttons += f'<button type="button" data-f="all"><span data-en="All">Все</span><span>{sum(cnt.values())}</span></button>'
    head = f'''<header class="page-h hero hhead hlist"><div class="w returnRow"><a class="returnLink" href="/">{BACK}<span data-en="Back">Назад</span></a></div>
<div class="w"><div class="eyebrow" data-en="Dota 2 · Pro scene">Dota 2 · Киберспорт</div>
<h1 data-en="Dota 2 matches">Матчи Dota 2</h1>
<p data-en="Live matches, the schedule for the week and recent results — from major tournaments to amateur leagues (Tier 1–3). Times are Moscow time (UTC+3).">Идущие матчи, расписание на неделю и результаты — от крупных турниров до любительских лиг (Tier 1–3). Время — московское.</p>
<div class="mfilter" role="group" aria-label="Уровень турниров">
{tier_buttons}
</div>
<div class="msearch"><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="11" cy="11" r="7"/><path d="m20 20-4-4"/></svg><input id="mq" type="search" autocomplete="off" placeholder="Команда, игрок или турнир" data-en-placeholder="Team, player or tournament" aria-label="Поиск по матчам"></div>
</div></header>'''
    sec = []
    sec.append(f'<section class="hcard msec live-sec"><h2><span class="dot"></span>{t("Идут сейчас", "Live now")}</h2><p class="empty nomt" hidden>{t("В этом уровне турниров матчей нет — выберите другой.", "No matches at this tier — pick another one.")}</p>'
               + (f'<ul class="mlist">{"".join(match_html(m, "live") for m in sorted(live, key=lambda m: m["at"] or now))}</ul>' if live
                  else f'<p class="empty">{t("Сейчас матчей нет. Ближайшие — ниже.", "No matches right now. Upcoming ones are below.")}</p>') + '</section>')
    sec.append(f'<section class="hcard msec"><h2>{t("Расписание", "Schedule")}</h2><p class="empty nomt" hidden>{t("В этом уровне турниров матчей нет — выберите другой.", "No matches at this tier — pick another one.")}</p>'
               + (grouped(soon, 'soon', today) or f'<p class="empty">{t("На ближайшую неделю матчей пока нет.", "No matches scheduled for the next week yet.")}</p>') + '</section>')
    sec.append(f'<section class="hcard msec"><h2>{t("Результаты", "Results")}</h2><p class="empty nomt" hidden>{t("В этом уровне турниров матчей нет — выберите другой.", "No matches at this tier — pick another one.")}</p>'
               + (grouped(past, 'past', today, reverse=True) or f'<p class="empty">{t("За последние дни результатов нет.", "No results in the last few days.")}</p>') + '</section>')
    cta = (f'<section class="hcta"><div><h2>{t("Смотришь турниры — играй как про", "Watch the pros — play like one")}</h2>'
           f'<p>{t("ROSHIQ подсказывает сборку, контрпики и тайминги прямо в игре. Бесплатно.", "ROSHIQ suggests builds, counters and timings right in the game. Free.")}</p></div>'
           f'<a class="btn" href="https://github.com/Baramobatare-hash/ROSHIQ/releases/latest" data-goal="download" rel="noopener">{t("Скачать ROSHIQ", "Download ROSHIQ")}</a></section>')
    src = (f'<p class="src">{t(f"Обновлено в {upd} мск. Данные: PandaScore. Время матчей может сдвигаться — организаторы часто переносят начало.", f"Updated at {upd} MSK. Data: PandaScore. Match times may shift — organisers often delay the start.")}</p>')
    script = '''<script>(function(){var b=document.querySelectorAll('.mfilter button'),has=%s,pref=%s;
var q=document.getElementById('mq'),cur='all';
document.querySelectorAll('.mt').forEach(function(e){e.dataset.s=e.textContent.toLowerCase().replace(/\\s+/g,' ')});
function f(k){if(k!=='all'&&has.indexOf(+k)<0)k='all';cur=k;
var w=(q&&q.value||'').toLowerCase().trim().split(/\\s+/).filter(Boolean);
document.querySelectorAll('.mt').forEach(function(e){e.hidden=w.length?!w.every(function(x){return e.dataset.s.indexOf(x)>=0}):(k!=='all'&&e.dataset.g!==k)});
document.querySelectorAll('.nomt').forEach(function(n){n.textContent=w.length?(document.documentElement.lang==='en'?'Nothing found.':'Ничего не найдено.'):n.dataset.t||(n.dataset.t=n.textContent)});
document.querySelectorAll('.day').forEach(function(d){d.hidden=!d.querySelector('.mt:not([hidden])')});
document.querySelectorAll('.msec').forEach(function(s){var n=s.querySelector('.nomt');if(!n)return;var any=s.querySelector('.mt:not([hidden])');n.hidden=!!any||!s.querySelector('.mt');s.hidden=w.length>0&&!any});
var none=document.getElementById('mnone');if(none)none.hidden=!(w.length&&!document.querySelector('.mt:not([hidden])'));
b.forEach(function(x){x.classList.toggle('on',!w.length&&x.dataset.f===k)});try{localStorage.setItem('roshiq-mf2',k)}catch(e){}}
b.forEach(function(x){x.addEventListener('click',function(){if(q)q.value='';f(x.dataset.f)})});
if(q){var ru=q.placeholder;q.addEventListener('input',function(){f(cur)});var ph=function(){q.placeholder=document.documentElement.lang==='en'?q.dataset.enPlaceholder:ru};ph();document.addEventListener('langchange',ph);var u=new URLSearchParams(location.search).get('q');if(u)q.value=u.slice(0,80)}
var s=null;try{s=localStorage.getItem('roshiq-mf2')}catch(e){}if(!s||(s!=='all'&&has.indexOf(+s)<0))s=pref;f(s);
function rl(){var tv=document.getElementById('tv');if(document.hidden||(tv&&!tv.hidden)){setTimeout(rl,60000);return}location.reload()}
if(document.querySelector('.sc.live'))setTimeout(rl,180000);})();</script>''' % (json.dumps(sorted(groups)), json.dumps(pref)) + PLAYER
    none = f'<section class="hcard" id="mnone" hidden><p class="empty">{t("Ничего не нашлось. Проверь написание или попробуй часть названия: например, «Spirit» вместо «Team Spirit».", "Nothing found. Check the spelling or try part of the name, e.g. “Spirit” instead of “Team Spirit”.")}</p></section>'
    return head + f'<div class="midfield"><div class="w hbody">{none}{"".join(sec)}{cta}{src}</div></div>' + script


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('site'); ap.add_argument('--sample')
    a = ap.parse_args()
    site = Path(a.site); out = site / 'matches'; logos = out / 'logos'
    logos.mkdir(parents=True, exist_ok=True)
    if a.sample:
        raw = json.load(open(a.sample, encoding='utf-8')); use_logos = None
    else:
        token = os.environ.get('PANDASCORE_TOKEN', '').strip()
        if not token: sys.exit('PANDASCORE_TOKEN не задан')
        raw = load(token); use_logos = logos
    data = {k: [norm(m, use_logos) for m in v if (m.get('status') != 'canceled')] for k, v in raw.items()}
    if not a.sample:
        ids = {tm['id'] for v in data.values() for m in v for tm in m['teams'] if tm['id']}
        ROSTERS.update(rosters(ids, token, out / 'rosters.json'))
        print('rosters', sum(1 for i in ids if ROSTERS.get(i)), 'of', len(ids))
    now = datetime.datetime.now(MSK)
    fp = hp.frame(site)
    title = 'Матчи Dota 2 сегодня: расписание, результаты и трансляции · ROSHIQ'
    desc = 'Расписание матчей Dota 2 на неделю, идущие сейчас игры со счётом и результаты турниров. Время московское, ссылки на трансляции. Обновляется каждые 5 минут.'
    ld = {"@context": "https://schema.org", "@type": "WebPage", "name": title, "inLanguage": "ru", "url": f'{SITE}/matches/',
          "about": {"@type": "VideoGame", "name": "Dota 2"}, "dateModified": now.isoformat(timespec='seconds')}
    page = hp.page(title, desc, f'{SITE}/matches/', body(data, now), fp, ld)
    page = page.replace('</head>', '<link rel="stylesheet" href="/site/matches.css?v=5">\n</head>', 1).replace('</body>', '<script src="/site/streamers.js?v=1" defer></script>\n</body>', 1).replace('<body class="inner heroes">', '<body class="inner heroes matches">', 1)
    tmp = out / 'index.html.tmp'
    tmp.write_text(page, encoding='utf-8'); tmp.replace(out / 'index.html')
    print('live', len(data['running']), 'upcoming', len(data['upcoming']), 'past', len(data['past']))


if __name__ == '__main__':
    main()
