from pathlib import Path
import sys,json,re,datetime,urllib.request
local=len(sys.argv)>1
out=Path('refined/site/meta.json' if local else '/var/lib/roshiq-meta/meta.json')
def get(url):
 with urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'ROSHIQ-meta/1.0'}),timeout=25) as r:return r.read().decode('utf-8-sig')
repo='Baramobatare-hash/ROSHIQ'
ref='main' if local else json.loads(get('https://api.github.com/repos/'+repo+'/commits/main'))['sha']
def text(name):
 if local:return (Path(sys.argv[1])/(name+'.txt')).read_text(encoding='utf-8-sig')
 return get('https://raw.githubusercontent.com/'+repo+'/'+ref+'/src/Roshiq.Data/Resources/'+name+'.txt')
def rows(s):return [l.strip().split('|') for l in s.splitlines() if l.strip() and not l.startswith('#')]
def date(s):return re.search(r'20\d\d-\d\d-\d\d',s)[0]
def parts(s):return [] if s=='-' else s.split(',')
db={}
for i,k,n,ru,a,pos,traits in rows(text('heroes')):
 db[k]=dict(id=int(i),name=n,ru=ru,attr=a,roles=list(map(int,pos.split(','))),tags=parts(traits),stats={},builds={},lanes={})
meta=text('hero_meta');lane=text('lane_matchups');build=text('hero_builds')
for k,p,r,g,w in rows(meta):
 if k in db:db[k]['stats'].setdefault(r,{})[p]=[int(g),int(w)]
for k,v,g,w,d,l,sw,sl in rows(lane):
 g,w,d,l=int(g),int(w)+int(sw),int(d),int(l)+int(sl)
 assert w+d+l==g
 if k in db and v in db:db[k]['lanes'][db[v]['id']]=[g,w,d,l]
for k,p,phase,items in rows(build):
 if k in db:db[k]['builds'].setdefault(p,{})[phase]=parts(items)
items={k:[n,ru,parts(pos),parts(vs),parts(req),why,en] for k,n,ru,phase,group,pos,give,vs,req,why,en in rows(text('items'))}
data=dict(heroes=list(db.values()),items=items,counter=rows(text('counter_rules')),synergy=rows(text('synergy_rules')),date=date(meta),laneDate=date(lane),buildDate=date(build))
assert len(db)>=128 and len(data['counter'])>=40 and sum(len(h['lanes']) for h in db.values())>9000
assert all('ALL' in h['stats'] for h in db.values())
assert all(0<=w<=g for h in db.values() for rank in h['stats'].values() for g,w in rank.values())
try:
 od=json.loads(Path('meta/stats.json').read_bytes() if local else get('https://api.opendota.com/api/heroStats'))
 trend={str(x['id']):x['pub_pick_trend'] for x in od if len(x.get('pub_pick_trend') or [])==7}
 assert len(trend)>=120
 totals=[sum(a[i] for a in trend.values()) for i in range(7)]
 data['trend']={k:[round(v*1000/totals[i],2) for i,v in enumerate(a)] for k,a in trend.items()}
 data['odDate']=str(datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=3))).date())
except Exception:
 old=json.loads(out.read_bytes());data.update(trend=old['trend'],odDate=old['odDate'])
tmp=out.with_suffix('.new')
tmp.write_text(json.dumps(data,ensure_ascii=False,separators=(',',':')),encoding='utf8')
tmp.chmod(0o644);tmp.replace(out)
print(len(db),data['date'],data['odDate'],out.stat().st_size)
