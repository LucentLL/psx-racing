# uc/armdbg.py OUT n1+n2+.. : every leg of a group: the paving's edges row by row, and why a row is not taken
import sys; sys.path[:0]=[r'C:\Users\mcgee\PSXWork\ground\j145']
import solve as S,numpy as np,shapely
from shapely.geometry import LineString,Point
grp=set(int(y) for y in sys.argv[2].split('+')); c=S.N[sorted(grp)].mean(0); R=S.FAR+max(np.hypot(*(S.N[m]-c)) for m in grp)+45; pv,isl=S.local(c,R); arms=[]; inner={}
for m in sorted(grp):
    for ei in S.NE[m]:
        if S.E[ei]['a']==S.E[ei]['b'] or ei in inner: continue
        w=S.walk(m,ei)
        if w['at'] in grp and w['end']=='junction':
            for i in w['ids']: inner[i]=w
            continue
        arms.append(w)
print('HALF',S.HALF,'inner',sorted(inner)); lns=[LineString(a['P']) for a in arms]; inl=[LineString(S.E[i]['pts']) for i in inner]
for i,a in enumerate(arms):
    tw=[j for j,b in enumerate(arms) if j!=i and S.twin(a['e'],b['e'])]; print(a['ids'],'at',a['n'],'to',a['at'],a['end'],'L %.0f'%a['L'],'twins',[(arms[j]['ids'][0],round(shapely.distance(lns[i],lns[j]),1)) for j in tw])
    for r in S.rows_of(a,S.PV0)[::6]:
        sg=LineString([r['p']+r['n']*min(r['dl'],99),r['p']-r['n']*min(r['dr'],99)]); print('   s %.0f L %.1f R %.1f'%(r['s'],r['dl'],r['dr']),'meets',[arms[j]['ids'][0] for j,l in enumerate(lns) if j!=i and sg.intersects(l)],[k for k,l in zip(inner,inl) if sg.intersects(l)])
