import sys
# what stands in the built scene (mtn_wide_mesh.txt) against the hand trace, before any smoothing
import sys
from regions import *
import shapely
f=sys.argv[1] if len(sys.argv)>1 else 'mtn_wide_mesh.txt'
G={}; cur=None
for l in open(f):
    if l[0]=='M': cur=G.setdefault(l.split('|')[1].strip(),[])
    else: cur.append([float(x) for x in l.split()])
G={k:np.array(v).reshape(-1,3,3) for k,v in G.items()}
print({k:len(v) for k,v in G.items()})
def union(T): p=shapely.polygons(T[:,:,[0,2]]); a=shapely.area(p); return unary_union(list(p[a>1e-4])).buffer(0.004,join_style=2).buffer(-0.004,join_style=2)
key=lambda s:[k for k in G if s in k]
road=union(np.concatenate([G[k] for k in key('SideAsphalt')+key('WideGutter')]))
raw=unary_union([PG(p) for p in polys]); isl=unary_union([PG(p) for k,p in ISL]); trace=raw.buffer(.05).buffer(-.05).difference(cutbox(S0,False)).difference(cutbox(S1,True)).difference(isl)
from regions import PAST
_all=trace; trace=trace.difference(PAST.buffer(9)) if '--raw' not in sys.argv else trace      # the lap's trace past the two ends, along its curve: nothing is built there
print('trace left out past the ends: %.0f m2'%(_all.area-trace.area))
trace=unary_union([Polygon(g.exterior,[i for i in g.interiors if Polygon(i).area>15]) for g in getattr(trace,'geoms',[trace])])
print('area built %.0f m2, traced %.0f m2, built only %.0f, traced only %.0f'%(road.area,trace.area,road.difference(trace).area,trace.difference(road).area))
from mesh import OPEN  # the open ends, no edge there
def pts(b,step=2.0):
    o=[]
    for l in getattr(b,'geoms',[b]): n=int(l.length/step); o+=[l.interpolate(k*step) for k in range(n)]
    return o
P0,P1=S.at(S0),S.at(S1); lapend=lambda p: min(p.distance(Point(P0)),p.distance(Point(P1)))<13
def run(name,A,B,keep=lambda p:True):
    q=[p for p in pts(A.boundary) if not OPEN.buffer(1.5).contains(p) and not lapend(p) and keep(p)]; d=np.array([B.boundary.distance(p) for p in q]); print('%s: %d points, within 2 ft %.1f %%, median %.2f m, 95 %% %.2f m, most %.2f m (%.1f ft), over 3 ft %d'%(name,len(q),100*(d<=.6096).mean(),np.median(d),np.percentile(d,95),d.max(),d.max()/.3048,(d>.9144).sum()))
    return [(uv(np.array(p.coords))[0].round(1).tolist(),round(float(x),2)) for p,x in zip(q,d) if x>.6096]
a=run('traced edge -> built edge',trace,road); b=run('built edge -> traced edge',road,trace); print('worst traced',sorted(a,key=lambda x:-x[1])[:14]); print('worst built',sorted(b,key=lambda x:-x[1])[:14])
# paint
W_=union(np.concatenate([G[k] for k in key('SidePaint')])); T=G[key('SidePaint')[0]]; comp=list(getattr(W_,'geoms',[W_])); print('paint pieces built',len(comp),'area %.1f m2'%W_.area)
from trace_brock import BARS
import shapely.strtree
DASH={'d':(3.05,12.19),'n':(3.05,12.19),'s':(0.91,3.66)}; n=dict(lines=0,dashes=0,bars=0); off=[]; solid=0.; miss=0
for c,w,da,p in LINES:
    l=LineString(M(p)); n['lines']+=1
    if da is None:
        solid+=l.length; q=[l.interpolate(x) for x in np.arange(0.3,l.length,1.)]; d=[W_.distance(x) for x in q]; off+=d; miss+=sum(x>0.05 for x in d)
    else:
        m,g=DASH[da]; k=0.
        while k+0.5<l.length: n['dashes']+=1; x=l.interpolate(min(k+m/2,l.length)); d=W_.distance(x); off.append(d); miss+=d>0.05; k+=g
for p in BARS: n['bars']+=1; l=LineString(M(p)); d=W_.distance(l.interpolate(l.length/2)); off.append(d); miss+=d>0.05
off=np.array(off); print('traced paint',n,'solid %.0f m; checked %d points: paint within 5 cm of the traced middle at %.1f %%, most %.2f m, missing %d'%(solid,len(off),100*(off<=.05).mean(),off.max(),miss))
