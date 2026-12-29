# joinall.py <stage> <out.json> <piece.json> ... : several laid pieces of one stage into its one file, the plain lap between them as rests. A piece that runs over the lap's seam (its "to" past the last waypoint) makes the file start before the first
import sys,json,os; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *
st=Stage(sys.argv[1]); N=st.n; L=sorted((json.load(open(f)) for f in sys.argv[3:]),key=lambda d:d['from']); assert len({(d['band'],d['half0'],d.get('wild')) for d in L})==1
o=dict(L[-1]); over=L[-1]['to']>4*N; i0=-1 if over else L[0]['i0']; i1=N if over else int(L[-1]['to']/4); o['i0']=i0; o['from']=4.*i0; o['to']=4.*i1; o['parts']=[]; k0=0
for d in L: o['parts']+=[dict(p,k=p['k']+k0) for p in d['parts']]; k0=max(p['k'] for p in o['parts'])+1
for k,z in {'wl':3.2,'wr':3.2,'lf':0.,'lb':0.,'own':0.}.items():
    v=[z]*(i1-i0+1)
    for d in L:
        for j,x in enumerate(d[k]):
            i=d['i0']+j; i=(i%N if over else i)-i0
            if 0<=i<len(v): v[i]=x
    if over: v[0]=v[N]; v[N+1]=v[1]
    o[k]=v
F={}
for d in L:
    for q in zip(d['gx'],d['gz'],d['sd'],d['ry'],d['gy']):
        if q[:2] not in F or q[2]<F[q[:2]][2]: F[q[:2]]=q
for i,k in enumerate(('gx','gz','sd','ry','gy')): o[k]=[q[i] for q in F.values()]
for k in('roads','fences','masts','map','pave','clear','drop','noBack','divided','trim','overs'):
    a=[x for d in L for x in (d.get(k) or [])]
    if a: o[k]=a
for d in L:
    if d.get('bridges'): o['bridges']=d['bridges']
o['drop']=sorted(set(o.get('drop',[]))); r=[]
if over: r=[L[-1]['to']-4.*N,L[0]['from']]
for a,b in zip(L[:-1],L[1:]):
    assert b['from']-a['to']>=8,(a['to'],b['from']); r+=[a['to'],b['from']]
o['rest']=r; json.dump(o,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False)
print('laid',o['from'],o['to'],'plain',r,'%.0f m laid'%(o['to']-o['from']-sum(b-a for a,b in zip(r[::2],r[1::2]))),'parts',len(o['parts']),'field',len(F),'roads',[(q['name'] or q['cls'],round(q['st'])) for q in o['roads']],'gone',o['drop'],os.path.getsize(sys.argv[2])//1024,'kB')
