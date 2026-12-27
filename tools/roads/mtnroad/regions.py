# the trace as clean regions, in MAP coordinates (photo shift taken off)
from hw import *
from shapely.geometry import Polygon,MultiPolygon,LineString,Point,box
from shapely.ops import unary_union
from shapely import affinity
SH=np.array([-0.20,0.75])                                   # photo minus map (east, north), shift.py
M=lambda p: np.asarray(p)-SH
def PG(p): q=Polygon(M(p)); return q if q.is_valid else q.buffer(0)
def chaikin(ring,it=2,lo=1.0,hi=38.):
    p=np.asarray(ring); p=p[:-1] if np.allclose(p[0],p[-1]) else p
    for _ in range(it):
        a=np.roll(p,1,0); b=np.roll(p,-1,0); d0=p-a; d1=b-p; l0=np.hypot(*d0.T); l1=np.hypot(*d1.T)
        ang=np.degrees(np.abs(np.arctan2(d0[:,0]*d1[:,1]-d0[:,1]*d1[:,0],(d0*d1).sum(1))))
        o=[]
        for k in range(len(p)):
            if lo<ang[k]<hi and l0[k]>0.35 and l1[k]>0.35:
                t0=min(0.25,1.5/l0[k]); t1=min(0.25,1.5/l1[k]); o+=[p[k]-d0[k]*t0,p[k]+d1[k]*t1]
            else: o.append(p[k])
        p=np.array(o)
    return p
def smooth(g):
    out=[]
    for q in (g.geoms if hasattr(g,'geoms') else [g]):
        out.append(Polygon(chaikin(q.exterior.coords),[chaikin(i.coords) for i in q.interiors]))
    return unary_union(out)
def dens0(ring,step=1.5):
    p=np.asarray(ring); o=[]
    for a,b in zip(p[:-1],p[1:]):
        n=max(1,int(np.ceil(np.hypot(*(b-a))/step))); o+=[a+(b-a)*k/n for k in range(n)]
    return np.array(o)
polys=[MAIN,CORNER,SOUTH,RAMP,SPLIT_END,HWS,HWN]+list(ARMS.values())
FULL=unary_union([PG(p) for p in polys]).buffer(0.15,join_style=2).buffer(-0.30,join_style=2).buffer(0.15,join_style=2)
g_=unary_union([PG(p) for k,p in ISL if k=='g']).buffer(0.1,join_style=2).buffer(-0.1,join_style=2); c_=unary_union([PG(p) for k,p in ISL if k=='c'])
ISLU=unary_union([g_,c_.buffer(0.02)]).buffer(0.05,join_style=2).buffer(-0.05,join_style=2)
FULL=Polygon(FULL.exterior,[i for i in FULL.interiors if Polygon(i).area>15])
# the lap's own ring starts and ends the piece: square with it, as wide as it is there
def cutbox(s,ahead,w=14): P=S.at(s); r=S.right(s); t=np.array([-r[1],r[0]])*(1 if ahead else -1); return Polygon([P-r*w,P+r*w,P+r*w+t*60,P-r*w+t*60])
from ends import S0,S1
PAST=unary_union([LineString(S.at(np.arange(a,b,1.))).buffer(5,cap_style=2) for a,b in ((S0-40.,S0+.01),(S1-.01,S1+80.))])   # the lap itself past the two ends
def clipline(p):      # a line of the trace (photo coordinates) between the piece's two ends
    l=LineString(M(p)).difference(PAST); g=max(getattr(l,'geoms',[l]),key=lambda q:q.length); return np.array(g.coords)+SH
LINES=[(c,w,da,clipline(p)) for c,w,da,p in LINES]
def neck(s0,s1):      # the last metres run from the traced width to the ring's 3.2 m
    P0,P1=S.at(s0),S.at(s1); return P0,P1
FULL=smooth(FULL).difference(cutbox(S0,False)).difference(cutbox(S1,True)); _g=sorted(getattr(FULL,"geoms",[FULL]),key=lambda g:-g.area); print("cut off at the ends",[round(g.area,1) for g in _g[1:]]); FULL=_g[0]
def pull(g):          # both ends: the outline comes in onto the ring's own edge over 8 m
    c=np.array(g.exterior.coords)[:-1]; o=[]
    for p in c:
        for s_,sg in ((S0,1),(S1,-1)):
            P=S.at(s_); r=S.right(s_); t=np.array([-r[1],r[0]])*sg; a=(p-P)@t; v=(p-P)@r
            if -0.5<a<10 and abs(v)<9: k=1-min(max(a/10,0),1); k=k*k*(3-2*k); p=p+r*((np.sign(v)*3.2-v)*k)
        o.append(p)
    return Polygon(o,[i.coords for i in g.interiors]).buffer(0)
FULL=pull(Polygon(dens0(FULL.exterior.coords),[i.coords for i in FULL.interiors])); ISLU=smooth(ISLU); GR=g_
# what the islands leave: an island that reaches the end of the traced stretch opens the outline there
PAVE=FULL.difference(ISLU)
WALKU=unary_union([PG(p) for p in WALK])
if __name__=='__main__':
    print('FULL',FULL.geom_type,round(FULL.area),[ (round(q.area),len(q.interiors)) for q in getattr(FULL,'geoms',[FULL])]); print('PAVE',PAVE.geom_type,round(PAVE.area),[ (round(q.area),len(q.interiors)) for q in getattr(PAVE,'geoms',[PAVE])]); print('ISL',[round(q.area) for q in ISLU.geoms])
    b=PAVE.bounds; print(b)
    B=PAVE.buffer(16); xs=np.arange(b[0]-18,b[2]+18,1.0); zs=np.arange(b[1]-18,b[3]+18,1.0)
    import shapely; X,Z=np.meshgrid(xs,zs,indexing='ij'); m=shapely.contains_xy(B,X.ravel(),Z.ravel()); P=np.stack([X.ravel()[m],Z.ravel()[m]],1); print('lidar points',len(P))
    np.save(W+'mesh/pts.npy',P); json.dump([list(S.ll(x,z))[::-1] for x,z in P],open(W+'mesh/pts.json','w'))
