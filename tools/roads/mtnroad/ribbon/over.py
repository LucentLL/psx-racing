# over.py <json> <out prefix> t0 t1 [n columns] : what was laid drawn over the photo, in the road's own frame
import sys
from yframe import *
import json
d=json.load(open(sys.argv[1])); t0,t1=float(sys.argv[3]),float(sys.argv[4]); n=int(sys.argv[5]) if len(sys.argv)>5 else 4; ppm=14; v0,v1=-20,18
seg={'white':[],'yellow':[],'edge':[],'loose':[]}
for p in d['parts']:
    v=np.array(p['v'],float).reshape(-1,3); T=np.array(p['t']).reshape(-1,3); t,q=toY(v[:,[0,2]])
    c={'white':'white','yellow':'yellow','asphalt':'edge','gravel':'loose','sand':'loose'}.get(p['m'])
    if c is None: continue
    e={}
    for a,b,k in T:
        for x,y in ((a,b),(b,k),(k,a)): kk=(min(x,y),max(x,y)); e[kk]=e.get(kk,0)+1
    seg[c]+=[((t[x],q[x]),(t[y],q[y])) for (x,y),m in e.items() if m==1]
rl=[toY(np.array(f['p'],float).reshape(-1,2)) for f in d['fences']]
COL={'white':(255,0,0),'yellow':(255,0,255),'edge':(0,255,80),'loose':(255,160,0)}
def draw(D,a,b,v0_,pp):
    for c,L in seg.items():
        for (x,y),(z,w) in L:
            if max(x,z)>a-1 and min(x,z)<b+1: D.line([((y-v0_)*pp,(b-x)*pp),((w-v0_)*pp,(b-z)*pp)],fill=COL[c],width=1)
    for t,q in rl:
        m=[((y-v0_)*pp,(b-x)*pp) for x,y in zip(t,q) if a-3<x<b+3]
        if len(m)>1: D.line(m,fill=(0,220,255),width=2)
    for r in d['roads']:
        t,q=toY(np.array(r['xz'],float).reshape(-1,2)); m=[((y-v0_)*pp,(b-x)*pp) for x,y in zip(t,q) if a-3<x<b+3 and abs(y)<25]
        if len(m)>1: D.line(m,fill=(120,120,255),width=2)
print(sheet(t0,t1,n,v0,v1,ppm,sys.argv[2],draw))
