# join.py <first.json> <second.json> <out.json> : two laid stretches that meet at one waypoint become one piece
import sys,json,os
a,b=(json.load(open(f)) for f in sys.argv[1:3]); assert a['to']==b['from'] and a['cl']==b['cl'] and a['band']==b['band'] and a.get('wild',0)==b.get('wild',0) and a['half0']==b['half0'],(a['to'],b['from'])
n=max(p['k'] for p in a['parts'])+1; o=dict(b); o['from']=a['from']; o['i0']=a['i0']; o['parts']=a['parts']+[dict(p,k=p['k']+n) for p in b['parts']]
for k in('wl','wr','lf','lb','own'): assert len(a[k])==round((a['to']-a['from'])/4)+1; o[k]=a[k][:-1]+b[k]; print(k,'at the joint',a[k][-1],b[k][0])
F={}
for d in(a,b):
    for q in zip(d['gx'],d['gz'],d['sd'],d['ry'],d['gy']):
        if q[:2] not in F or q[2]<F[q[:2]][2]: F[q[:2]]=q
for i,k in enumerate(('gx','gz','sd','ry','gy')): o[k]=[q[i] for q in F.values()]
for k in('roads','fences','masts','map','pave','clear','drop'): o[k]=(a.get(k) or [])+(b.get(k) or [])
o['drop']=sorted(set(o['drop']))
for k in('noBack','divided'): o[k]=(a.get(k) or [])+(b.get(k) or []); assert len(o[k])==2,(k,o[k])
json.dump(o,open(sys.argv[3],'w'),separators=(',',':'),allow_nan=False); print('joined %d to %d m, parts %d, field %d, roads %d, %d kB'%(o['from'],o['to'],len(o['parts']),len(F),len(o['roads']),os.path.getsize(sys.argv[3])//1024))
