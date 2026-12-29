# pitprof.py <file.json> <dump> <stage> <st> <s...> : a cross-section over a side road as built: road, land laid, stage's ground, field, survey
import sys; AA=sys.argv[:]; src=open("banks.py",encoding="utf-8").read(); sys.argv=["x",AA[1],AA[1],AA[3]]; exec(src[:src.index("fill=lambda")])
import soup; G=soup.read(AA[2])
f=lambda pre,no='~':soup.Top((lambda q:q[soup.up(q)])(np.concatenate([G[k] for k in G if k[0].startswith(pre) and no not in k[0]])))
SR=f('SideRoad_','SideRoad_W'); GR=f(('GroundN','Terrain')); WL=f('SideRoad_W')
BK=[k for k in G if k[0].startswith(('Bank','Cut','Rock','RoadEdge','Verge'))]; print(sorted({k[0].rstrip('0123456789_-') for k in G})[:60])
for R in RO:
    r,L,c,y,_,b=R
    if abs(r['st']-float(AA[4]))>12: continue
    P=np.array(r['xz'],float).reshape(-1,2)
    for q in map(float,AA[5:]):
        p=np.array(L.interpolate(q).coords[0]); g=np.subtract(L.interpolate(min(q+.5,c[-1])).coords[0],L.interpolate(max(q-.5,0)).coords[0]); g/=np.hypot(*g); v=np.array([-9,-7,-5,-4,-3,-2.5,-2,-1.5,0,1.5,2,2.5,3,4,5,7,9.]); X=p+np.outer(v,[g[1],-g[0]]); h=np.interp(q,c,y); s=lidar(X); s0=lidar(p[None])[0]
        print('%s %.0f m out, sd %.0f, road %.2f, survey under it %.2f'%(r['name'] or r['cls'],q,field('sd',p[None])[0],h,s0-h)); print('  lat    '+' '.join('%6.1f'%x for x in v))
        for n,a in (('road',SR.at(X)[0]),('laid',WL.at(X)[0]),('ground',GR.at(X)[0]),('survey',s)): print('  %-7s'%n+' '.join('%6.2f'%(x-h) if x>-1e8 and np.isfinite(x) else '     .' for x in a))
        A=np.full(len(X),np.nan); gy=dict(zip(zip(d['gx'],d['gz']),d['gy'])); print('  field  '+' '.join('%6.2f'%(gy.get((int(round(x/2)),int(round(z/2))),np.nan)-h) for x,z in X))
