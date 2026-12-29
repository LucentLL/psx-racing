# insertp.py <joined.json> <piece.json> <out.json> : one more laid piece into a plain stretch ("rest") of a joined file
import sys,json,os; o,b=(json.load(open(f)) for f in sys.argv[1:3]); r=o['rest']
if b['from']>=o['to']+8:      # past the file's end: the plain lap up to it becomes one more rest
    r+=[o['to'],b['to']+100.]; n0=len(o['wl']); n1=int(round(b['to']/4))-o['i0']+1; o['to']=b['to']
    for k,z in {'wl':3.2,'wr':3.2,'lf':0.,'lb':0.,'own':0.}.items(): o[k]+=[z]*(n1-n0)
    LAST=True
else: LAST=False
i=[k for k in range(0,len(r),2) if r[k]+8<=b['from'] and b['to']+8<=r[k+1]]; assert len(i)==1 and o['band']==b['band'] and o['half0']==b['half0'],(r,b['from'],b['to']); i=i[0]
n=max(p['k'] for p in o['parts'])+1; o['parts']+=[dict(p,k=p['k']+n) for p in b['parts']]
for k in('wl','wr','lf','lb','own'): j=b['i0']-o['i0']; o[k][j:j+len(b[k])]=b[k]
F={}
for d in(o,b):
    for q in zip(d['gx'],d['gz'],d['sd'],d['ry'],d['gy']):
        if q[:2] not in F or q[2]<F[q[:2]][2]: F[q[:2]]=q
for z,k in enumerate(('gx','gz','sd','ry','gy')): o[k]=[q[z] for q in F.values()]
for k in('roads','fences','masts','map','pave','clear','drop','noBack','divided','trim','overs'):
    if o.get(k) or b.get(k): o[k]=(o.get(k) or [])+(b.get(k) or [])
if b.get('pastEnd'): o['pastEnd']=1
o['drop']=sorted(set(o['drop'])); o['rest']=r[:i+1]+([b['from']] if LAST else [b['from'],b['to']]+r[i+1:]); json.dump(o,open(sys.argv[3],'w'),separators=(',',':'),allow_nan=False); print('plain lap now',o['rest'],'parts',len(o['parts']),'field',len(F),'roads',len(o['roads']),'%d kB'%(os.path.getsize(sys.argv[3])//1024))
