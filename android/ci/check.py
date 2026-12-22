"""Проверка на виртуальном телефоне: проходит по экранам, нажимает кнопки по тексту и снимает скриншоты для магазина."""
import os, re, subprocess, sys, time
OUT = sys.argv[1]; PKG = 'ru.roshiq.app'; bad = []; step = ''
STORE = ('1-mine', '2-review', '3-pro', '6-follow', '8-meta', '9-heroes', '9-hero', '10-patches')
def gone(why):   # сломался сам эмулятор, а не приложение: проверку повторит следующий шаг
    q = subprocess.run('pgrep -a qemu | cut -c1-80; free -m', shell=True, capture_output=True, text=True).stdout
    open(f'{OUT}/host.txt', 'w').write('шаг: ' + step + '\n' + q)
    open(f'{OUT}/result.txt', 'w').write('ЭМУЛЯТОР ОТКЛЮЧИЛСЯ: ' + why); print('эмулятор отключился', why); os._exit(0)
def adb(*a, raw=False):
    try: r = subprocess.run(['adb', *a], capture_output=True, timeout=60)
    except subprocess.TimeoutExpired: gone('adb молчит: ' + ' '.join(a)[:80])
    if b'not found' in r.stderr and b'device' in r.stderr or b'device offline' in r.stderr or b'no devices' in r.stderr: gone(r.stderr.decode('utf-8', 'replace')[:120])
    return r.stdout if raw else r.stdout.decode('utf-8', 'replace')
def clean_bar():   # ровная строка состояния на снимках: 12:00, полный заряд, без значков
    for a in (['enter'], ['clock', '-e', 'hhmm', '1200'], ['battery', '-e', 'level', '100', '-e', 'plugged', 'false'], ['notifications', '-e', 'visible', 'false']):
        adb('shell', 'am', 'broadcast', '-a', 'com.android.systemui.demo', '-e', 'command', *a)
def shot(n):
    if n in STORE: clean_bar(); time.sleep(.7)
    open(f'{OUT}/{n}.png', 'wb').write(adb('exec-out', 'screencap', '-p', raw=True)); print('shot', n)
def tree():
    for _ in range(4):
        adb('shell', 'uiautomator', 'dump', '/sdcard/u.xml'); x = adb('shell', 'cat', '/sdcard/u.xml')
        w = re.search(r'text="Wait"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', x)
        if w and "isn't responding" in x.replace('&apos;', "'").replace('&#39;', "'"):   # зависла система виртуального телефона, например рабочий стол
            a, b, c, d = map(int, w.groups()); adb('shell', 'input', 'tap', str((a + c) // 2), str((b + d) // 2)); time.sleep(3); continue
        if '<node' in x: return x
        time.sleep(1.5)
    return ''
def find(t, exact=True):
    for m in re.finditer(r'<node[^>]*>', tree()):
        n = m[0]; s = re.findall(r'(?:text|content-desc)="([^"]*)"', n)
        if any(v == t if exact else t in v for v in s):
            x0, y0, x1, y1 = map(int, re.search(r'bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', n).groups()); return (x0 + x1) // 2, (y0 + y1) // 2
def need(t, wait=20, exact=True):
    end = time.time() + wait
    while time.time() < end:
        p = find(t, exact)
        if p: return p
        time.sleep(1)
    print('НЕТ НА ЭКРАНЕ:', t); bad.append(t); shot('fail-' + str(len(bad)))
def tap(t, pause=1.5, exact=True, wait=20):
    global step; step = t
    p = need(t, wait, exact)
    if p: adb('shell', 'input', 'tap', *map(str, p)); time.sleep(pause)
    return p
adb('shell', 'wm', 'size', '1080x1920'); adb('shell', 'wm', 'density', '420')
subprocess.run(['adb', 'root'], timeout=60); time.sleep(4); subprocess.run(['adb', 'wait-for-device'], timeout=60); adb('shell', 'cmd', 'alarm', 'set-timezone', 'Europe/Moscow')
adb('shell', 'settings', 'put', 'global', 'sysui_demo_allowed', '1'); adb('shell', 'settings', 'put', 'global', 'hide_error_dialogs', '1'); time.sleep(20)   # окна о зависании системы не нужны, наше приложение проверяем по журналу
def any_of(*t, wait=6):
    end = time.time() + wait
    while time.time() < end:
        for x in t:
            p = find(x, not x.startswith('~')) if not x.startswith('~') else find(x[1:], False)
            if p: return p
        time.sleep(1)
    print('НЕТ НА ЭКРАНЕ:', t); bad.append('/'.join(t)); shot('fail-' + str(len(bad)))
def click(p, pause=1.5):
    if p: adb('shell', 'input', 'tap', *map(str, p)); time.sleep(pause)
    return p
adb('shell', 'svc', 'wifi', 'enable'); time.sleep(5)
open(f'{OUT}/net.txt', 'w').write(adb('shell', 'ping', '-c', '2', '-W', '4', '8.8.8.8') + adb('shell', 'ping', '-c', '2', '-W', '4', 'roshiq.ru') + adb('shell', 'dumpsys connectivity | grep -m3 -i validated'))
adb('logcat', '-c')
live = subprocess.Popen(['adb', 'logcat', '-v', 'time', '*:W'], stdout=open(f'{OUT}/live.txt', 'wb'), stderr=subprocess.DEVNULL)   # журнал пишется сразу: останется, даже если телефон пропадёт
def mem(n):   # сколько памяти занимает приложение вместе со страницей
    x = adb('shell', f'dumpsys meminfo {PKG}'); t = re.search(r'TOTAL PSS:\s+(\d+)', x); g = re.search(r'Graphics:\s+(\d+)', x)
    open(f'{OUT}/mem.txt', 'a').write(f"{n}: всего {int(t[1])//1024 if t else '?'} МБ, графика {int(g[1])//1024 if g else '?'} МБ\n")
adb('shell', 'am', 'start', '-W', '-n', f'{PKG}/.MainActivity'); time.sleep(4)
shot('0-start'); tap('Показать на примере', 2)
need('винрейт', 40); time.sleep(6); shot('1-mine')
if click(any_of("Победа", "Поражение"), 25): shot('2-review'); adb('shell', 'input', 'swipe', '540', '1500', '540', '500', '400'); time.sleep(2); shot('2-review-b'); tap('Назад')
tap('Турниры', 6); shot('3-pro')
p = any_of('~:00', '~:30', '~:15', 'LIVE')
if p:
    adb('shell', 'input', 'tap', str(p[0] - 500), str(p[1])); time.sleep(2); shot('4-menu')
    if tap('Следить: ', 3, False):
        shot('5-permission')
        for b in ('Allow', 'Разрешить'):
            if find(b): tap(b)
        time.sleep(1); shot('6-follow')
# напоминание о матче: отправляем приложению тот же сигнал, что и будильник
subprocess.run(['adb', 'root'], timeout=60); time.sleep(4); subprocess.run(['adb', 'wait-for-device'], timeout=60)
prefs = adb('shell', 'cat', f'/data/data/{PKG}/shared_prefs/roshiq.xml'); team = re.search(r'&quot;(\d+)&quot;:', prefs)
if team:
    at = str(int(time.time() + 900) * 1000)
    adb('shell', f"am broadcast -n {PKG}/.MatchAlarm --el id 77 --es title 'Команда А — Команда Б' --es event 'Проверка' --el at {at} --esa teams {team[1]}"); time.sleep(3)
    n = adb('shell', 'dumpsys', 'notification', '--noredact'); print('уведомление', 'Команда А' in n)
    if 'Команда А' not in n: bad.append('уведомление')
    adb('shell', 'cmd', 'statusbar', 'expand-notifications'); time.sleep(2); shot('6-notification'); adb('shell', 'cmd', 'statusbar', 'collapse'); time.sleep(1)
    j = adb('shell', 'dumpsys', 'jobscheduler'); a = adb('shell', 'dumpsys', 'alarm')
    print('фоновая сверка', PKG in j, 'будильник', PKG + '/.MatchAlarm' in a)
    if PKG not in j: bad.append('фоновая сверка')
else: bad.append('команда не сохранилась')
tap('Справочник', 2); shot('7-guide')
for n, t in (('8-meta', 'Мета'), ('9-heroes', 'Герои'), ('10-patches', 'Патчи')):
    mem('до ' + t)
    if tap(t, 3):
        mem(t + ' 3 с'); time.sleep(11); mem(t + ' 14 с'); shot(n)
        if n == '9-heroes' and click(any_of('Axe', '~Axe'), 12): need('Позиции', 8, False); shot('9-hero'); tap('Назад', 4)
        tap('Назад')
tap('Ещё', 2); shot('11-more')
if tap('Политика конфиденциальности', 10): shot('12-privacy'); tap('Назад')
# без сети: сохранённые матчи открываются, страницы показывают заглушку
adb('shell', 'cmd', 'connectivity', 'airplane-mode', 'enable'); time.sleep(4)
tap('Мои матчи', 4); need('Нет связи. Показано', 45, False); shot('13-offline')
tap('Справочник', 2)
if tap('Мета', 6): need('Повторить', 30); shot('14-offline-page'); tap('Назад')
adb('shell', 'cmd', 'connectivity', 'airplane-mode', 'disable'); time.sleep(3)
tap('Ещё', 2)
if tap('Удалить мои данные', 2): click(any_of('Удалить', 'УДАЛИТЬ'), 3); need('Чьи матчи показать?', 10); shot('15-clean')
open(f'{OUT}/app-log.txt', 'w').write(adb('logcat', '-d', '-s', 'ROSHIQ:W', 'chromium:E')[-6000:])
log = adb('logcat', '-d', '-s', 'AndroidRuntime:E'); open(f'{OUT}/crash.txt', 'w').write(log)
if PKG in log:   # падения самого инструмента проверки не считаем
    bad.append('падение'); print(log[-3000:])
if 'ANR in ' + PKG in adb('logcat', '-d', '-s', 'ActivityManager:E'): bad.append('приложение зависло')
open(f'{OUT}/result.txt', 'w').write('OK' if not bad else 'НЕ НАЙДЕНО: ' + '; '.join(bad)); print('итог', bad or 'OK'); sys.exit(0)
