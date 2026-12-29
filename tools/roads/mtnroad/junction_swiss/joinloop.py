# joinloop.py <lower.json> <upper.json> <out.json> : Little Switzerland's start junction. The lap is a loop and the upper half reaches over its seam, so the file says "laid from before the first waypoint to behind the last" with the plain lap between as rests
import sys,json,os
a,b=(json.load(open(f)) for f in sys.argv[1:3]); N=2421; assert a['band']==b['band'] and a['half0']==b['half0'] and a.get('wild')==b.get('wild')
n=max(p['k'] for p in a['parts'])+1; o=dict(b); o['from']=-4.; o['to']=4.*N; o['i0']=-1; o['parts']=a['parts']+[dict(p,k=p['k']+n) for p in b['parts']]
for k,z in {'wl':3.2,'wr':3.2,'lf':0.,'lb':0.,'own':0.}.items():
    v=[z]*(N+2)
    for d in(a,b):
        for j,x in enumerate(d[k]): v[(d['i0']+j)%N+1]=x
    v[0]=v[N]; v[N+1]=v[1]; o[k]=v
F={}
for d in(a,b):
    for q in zip(d['gx'],d['gz'],d['sd'],d['ry'],d['gy']):
        if q[:2] not in F or q[2]<F[q[:2]][2]: F[q[:2]]=q
for i,k in enumerate(('gx','gz','sd','ry','gy')): o[k]=[q[i] for q in F.values()]
for k in('roads','fences','masts','map','pave','clear','drop','noBack','divided','trim'):
    if a.get(k) or b.get(k): o[k]=(a.get(k) or [])+(b.get(k) or [])
o['drop']=sorted(set(o['drop'])|{9498.2}); o['rest']=[b['to']-4.*N,a['from'],a['to'],b['from']]         # the old arm of the lower junction
json.dump(o,open(sys.argv[3],'w'),separators=(',',':'),allow_nan=False); print('laid',o['from'],o['to'],'plain',o['rest'],'parts',len(o['parts']),'field',len(F),'roads',[(r['name'] or r['cls'],round(r['st'])) for r in o['roads']],'gone',o['drop'],os.path.getsize(sys.argv[3])//1024,'kB')
