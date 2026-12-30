# racewait.py : stretches given to blind readers that lie on a race route, and what became of them
import json,glob,os,csv,collections
p='D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/CityTracks/'; E=collections.defaultdict(set)
for f in glob.glob(p+'*.json'):
    d=json.load(open(f,encoding='utf-8')); r=d['route']; q=r.get('edges') or r.get('edgeIds') or []
    if not q: print('no edges in',os.path.basename(f),list(r)[:8]); continue
    for z in q: E[int(z if not isinstance(z,dict) else z.get('edge',z.get('e',-1)))].add(os.path.basename(f)[:-5])
print(len(E),'pieces on race routes'); A={(int(r[0]),r[1],r[2]) for r in csv.reader(open('tmp/ask.tsv',encoding='utf-8'),delimiter='\t')}; AP={a[0] for a in A}
for n in(5,6,7,8,9):
    T={r['stretch']:r for r in csv.DictReader(open('tmp/blind_table%d.tsv'%n,encoding='utf-8'),delimiter='\t')} if os.path.exists('tmp/blind_table%d.tsv'%n) else {}
    for r in csv.reader(open('tmp/blind_key%d.tsv'%n),delimiter='\t'):
        i=int(r[1])
        if i in E: t=T.get(r[0]); print('folder',n,'stretch',r[0],'piece',i,r[2:],sorted(E[i])[:4],'|',(t['lanes_with_arrow'],t['sure'],t['remark'][:160]) if t else 'not read yet','| piece still waits' if i in AP else '| settled')
