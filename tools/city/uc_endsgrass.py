# uc/endsgrass.py OUT.tsv : every street end of today's city file (a crossing with one street) where the county survey's pavement goes on beyond it, not covered by another street of the file. The survey holds public right of way only: private roads and lots are not in it.
import sys,time,numpy as np,shapely; sys.path.insert(0,r'D:\Claude Code\wt\ground\tools\city'); import county_pavement as cp
from shapely.geometry import LineString,Point,box; from shapely.ops import unary_union
G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); N,ctl,E,NE=cp.read_map(r'C:\Users\mcgee\PSXLab\Assets\PSXRacing\Resources\charlotte_city.bytes'); N=np.asarray(N,float)
if len(sys.argv)<3: print(E[0].keys(),len(N),len(E)); print({k:(v if not hasattr(v,'__len__') else str(v)[:60]) for k,v in E[0].items()}); 
LN=[LineString(e['pts']) if len(e['pts'])>1 else Point(e['pts'][0]) for e in E]; T=shapely.STRtree(LN); t0=time.time(); out=[]; n1=0; nosv=0
for n in range(len(N)):
    if len(NE[n])!=1: continue
    ei=NE[n][0]; ei=ei[0] if isinstance(ei,(tuple,list)) else ei; e=E[ei]; P=np.asarray(e['pts'],float); a=e.get('a',e.get('n0')); n1+=1
    P=P if np.hypot(*(P[0]-N[n]))<np.hypot(*(P[-1]-N[n])) else P[::-1]; d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=np.array([np.interp(min(12,d[-1]),d,P[:,i]) for i in(0,1)]); u=P[0]-q; L=np.hypot(*u)
    if L<.5: continue
    u/=L; p=P[0]; x,z=p; B=box(x-90,z-90,x+90,z+90); g=[y[2] for y in G.query(x-90,z-90,x+90,z+90)]
    g=unary_union([y.intersection(B) for y in g if y.intersects(B)]) if g else None
    if g is None or g.is_empty: nosv+=1; continue
    back=unary_union([LN[i].buffer(11 if i!=ei else 9,cap_style='round' if i!=ei else 'flat') for i in T.query(B)])
    r=g.difference(back)
    if r.is_empty: continue
    m=np.array([-u[1],u[0]]); half=shapely.Polygon([p+m*60+u,p-m*60+u,p-m*60+u*100,p+m*60+u*100]); best=0; w=0; ar=0
    for y in getattr(r,'geoms',[r]):
        if y.distance(Point(p))>4 or y.area<30: continue
        y=y.intersection(half)
        for v in getattr(y,'geoms',[y]):
            if v.is_empty or v.distance(Point(p))>4: continue
            c=np.asarray(shapely.get_coordinates(v)); f=float(np.hypot(*(c-p).T).max())
            if f>best: best=f; ar=v.area; w=v.area/f
    if best>25: out.append((best,w,ar,n,ei,e.get('name') or '',e.get('cls',''),x,z))
out.sort(reverse=True); open(sys.argv[1],'w',encoding='utf-8').write('reach_m\tmean_width_m\tarea_m2\tnode\tpiece\tname\tclass\tx\tz\n'+''.join('%.0f\t%.1f\t%.0f\t%d\t%d\t%s\t%s\t%.0f\t%.0f\n'%r for r in out))
print('street ends',n1,'| no survey there',nosv,'| survey goes on > 25 m',len(out),'| > 40 m',sum(r[0]>40 for r in out),'| > 60 m',sum(r[0]>60 for r in out),'| over 60 m and 5 m wide',sum(r[0]>60 and r[1]>5 for r in out),'sec %.0f'%(time.time()-t0))
import collections; print(collections.Counter(r[6] for r in out if r[0]>40))
