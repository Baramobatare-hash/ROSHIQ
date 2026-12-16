import json,os,time,tempfile,urllib.request,urllib.parse
from pathlib import Path
root=Path('/var/www/roshiq/site/pulse')
dest=root/'summary.json'
names=json.loads(Path(__file__).with_name('names.json').read_text())
now=int(time.time())
def read(url):
    req=urllib.request.Request(url,headers={'User-Agent':'ROSHIQ-site/1.0'})
    with urllib.request.urlopen(req,timeout=9) as r:return json.load(r)
try: old=json.loads(dest.read_text())
except (OSError,ValueError):old={}
out={k:old[k] for k in ('active','activeAt','downloads','version','releaseAt','matches','matchesAt') if k in old}
def attempt(fn):
    try:fn()
    except Exception as e:print(fn.__name__,type(e).__name__,getattr(e,'code',''),flush=True)
@attempt
def usage():
    stats=read('http://127.0.0.1:8787/stats?'+urllib.parse.urlencode({'key':os.environ['STATS_KEY']}))
    count=stats['за 7 дней (уникальных)']
    if type(count)==int and count>=0:out.update(active=count,activeAt=now)
@attempt
def releases():
    total=0
    for page in range(1,11):
        rows=read('https://api.github.com/repos/Baramobatare-hash/ROSHIQ/releases?per_page=100&page='+str(page))
        if page==1:version=next(r['tag_name'].lstrip('v') for r in rows if not r['prerelease'] and not r['draft'])
        total+=sum(a['download_count'] for r in rows for a in r['assets'] if a['name'].lower().endswith(('.exe','.zip')))
        if len(rows)<100:
            out.update(downloads=total,version=version,releaseAt=now)
            break
@attempt
def games():
    if now-out.get('matchesAt',0)<3500:return
    api='https://api.opendota.com/api/'
    cache={m['id']:m for m in out.get('matches',[])}
    games=[]
    for item in read(api+'proMatches')[:9]:
        mid=int(item['match_id'])
        if mid in cache:games.append(cache[mid])
        else:
            try:
                time.sleep(1.1)
                m=read(api+'matches/'+str(mid))
                if m['match_id']!=mid or not m.get('radiant_gold_adv') or m['duration']<600:continue
                ps=sorted(m['players'],key=lambda p:p['player_slot'])
                if [p['player_slot'] for p in ps]!=[0,1,2,3,4,128,129,130,131,132]:continue
                players=[]
                for p in ps:
                    hero=int(p['hero_id'])
                    players.append(dict(hero=hero,name=names[str(hero)],slot=p['player_slot'],kda='/'.join(str(int(p[k])) for k in ('kills','deaths','assists')),gpm=int(p['gold_per_min']),lh=int(p['last_hits']),dmg=int(p['hero_damage'])))
                games.append(dict(id=mid,r=int(m['radiant_score']),d=int(m['dire_score']),duration=int(m['duration']),players=players))
            except Exception as e:
                if getattr(e,'code',None)==429:break
                continue
        if len(games)>=5:break
    if len(games)>=2:out.update(matches=games,matchesAt=now)
    print('games',len(games))
with tempfile.NamedTemporaryFile(dir=root,mode='w',delete=False) as f:
    json.dump(out,f,separators=(',',':'))
os.chmod(f.name,0o644)
os.replace(f.name,dest)
print('published',sorted(out))
