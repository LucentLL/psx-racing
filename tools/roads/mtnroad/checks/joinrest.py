# joinrest.py <first.json> <second.json> <out.json> : two laid stretches with plain lap between them become one file ("rest": the plain part, from and to in lap metres)
import sys,json,os
a,b=(json.load(open(f)) for f in sys.argv[1:3]); assert a['to']<b['from'] and a['band']==b['band'] and bool(a.get('wild'))==bool(b.get('wild')) and a['half0']==b['half0']
n=max(p['k'] for p in a['parts'])+1; o=dict(b); o['from']=a['from']; o['i0']=a['i0']; o['parts']=a['parts']+[dict(p,k=p['k']+n) for p in b['parts']]; gap=round((b['from']-a['to'])/4)-1; rest={'wl':3.2,'wr':3.2,'lf':0.,'lb':0.,'own':0.}
for k in rest: assert len(a[k])==round((a['to']-a['from'])/4)+1,(k,len(a[k])); o[k]=a[k]+[rest[k]]*gap+b[k]; assert len(o[k])==round((b['to']-a['from'])/4)+1
F={}
for d in(a,b):
    for q in zip(d['gx'],d['gz'],d['sd'],d['ry'],d['gy']):
        if q[:2] not in F or q[2]<F[q[:2]][2]: F[q[:2]]=q
for i,k in enumerate(('gx','gz','sd','ry','gy')): o[k]=[q[i] for q in F.values()]
for k in('roads','fences','masts','map','pave','clear','drop','noBack','divided','trim'):
    if a.get(k) or b.get(k): o[k]=(a.get(k) or [])+(b.get(k) or [])
o['drop']=sorted(set(o['drop'])); o['rest']=(a.get('rest') or [])+[a['to'],b['from']]+(b.get('rest') or [])
json.dump(o,open(sys.argv[3],'w'),separators=(',',':'),allow_nan=False); print('joined %d to %d m, plain lap %s, parts %d, field %d, roads %d, %d kB'%(o['from'],o['to'],o['rest'],len(o['parts']),len(F),len(o['roads']),os.path.getsize(sys.argv[3])//1024))
