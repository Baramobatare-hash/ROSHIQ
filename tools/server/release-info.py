#!/usr/bin/env python3
"""ROSHIQ · сведения о последнем релизе для кнопки «Скачать» на сайте.

Браузеры посетителей из России часто получают от api.github.com ответ 403 (общий лимит 60 запросов в час на адрес),
и тогда сайт показывал старую версию из кеша. Теперь GitHub спрашивает сервер раз в полчаса и кладёт всё нужное
в /var/www/roshiq/site/release.json: прямые ссылки на установщик и ZIP, версию, размер, проверку VirusTotal,
даты релизов и заголовки последних версий из CHANGELOG.md (по-английски — из whatsnew.txt).
Если GitHub не ответил, старый файл не трогаем.
"""
import json, os, re, sys, tempfile, urllib.request

REPO = 'Baramobatare-hash/ROSHIQ'
OUT = sys.argv[1] if len(sys.argv) > 1 else '/var/www/roshiq/site/release.json'
UA = {'User-Agent': 'roshiq-site/1.0', 'Accept': 'application/vnd.github+json'}


def get(url, as_json=True):
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
        data = r.read().decode('utf-8')
    return json.loads(data) if as_json else data


def main():
    rels = get(f'https://api.github.com/repos/{REPO}/releases?per_page=100')
    if not isinstance(rels, list) or not rels:
        raise SystemExit('no releases')
    latest = next((x for x in rels if not x.get('prerelease') and not x.get('draft')), rels[0])
    assets = latest.get('assets') or []
    setup = next((a for a in assets if re.match(r'^Roshiq-Setup-.*\.exe$', a['name'], re.I)), None)
    port = next((a for a in assets if re.match(r'^Roshiq-Portable-.*\.zip$', a['name'], re.I)), None)
    if not setup:
        raise SystemExit('no setup asset in ' + str(latest.get('tag_name')))
    vt = re.search(r'https://www\.virustotal\.com/gui/file/[0-9a-f]{64}', latest.get('body') or '', re.I)
    out = {
        'saved': latest.get('published_at'),
        'v': re.sub(r'^v', '', latest.get('tag_name') or '', flags=re.I),
        'setup': setup['browser_download_url'],
        'portable': port['browser_download_url'] if port else None,
        'mb': round(setup['size'] / 1048576),
        'vt': vt.group(0) if vt else None,
        'downloads': sum(a.get('download_count', 0) for x in rels for a in (x.get('assets') or []) if re.search(r'\.(exe|zip)$', a['name'], re.I)),
        'dates': {re.sub(r'^v', '', x.get('tag_name') or '', flags=re.I): x.get('published_at') for x in rels},
    }
    # заголовки версий: не обязательны, при ошибке остаются пустыми, сайт возьмёт их сам
    try:
        md = get(f'https://raw.githubusercontent.com/{REPO}/main/CHANGELOG.md', False)
        ch = []
        for m in re.finditer(r'^##\s+Версия\s+([\d.]+)\s+—\s+(.+)$', md, re.M):
            t = m.group(2).strip(); ch.append({'v': m.group(1), 't': t[:1].upper() + t[1:]})
            if len(ch) == 4: break
        out['changes'] = ch
        en = {}
        for line in get(f'https://raw.githubusercontent.com/{REPO}/main/src/Roshiq.App/Assets/whatsnew.txt', False).splitlines():
            p = line.split('|')
            if len(p) >= 3 and p[0][:1].isdigit() and p[0] in {c['v'] for c in ch}: en[p[0]] = p[2]
        out['changesEn'] = en
    except Exception as e:
        print('changelog:', e)
    fd, tmp = tempfile.mkstemp(dir=os.path.dirname(OUT), prefix='.release.')
    with os.fdopen(fd, 'w', encoding='utf-8') as f:
        json.dump(out, f, ensure_ascii=False, separators=(',', ':'))
    os.chmod(tmp, 0o644); os.replace(tmp, OUT)
    print('release', out['v'], out['mb'], 'MB, downloads', out['downloads'], 'changes', len(out.get('changes', [])))


if __name__ == '__main__':
    main()
