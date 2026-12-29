# edge_built.py <dump> : 'at least 95 % of the road edge within 2 ft of the photo's, nothing over 3 ft' and 'paint built = traced', on the BUILT stage
import sys; sys.argv=[sys.argv[0]]+sys.argv[1:]; from yframe import *; import soup,shapely,road_gap as D; from shapely.ops import unary_union
from refine import refine,white
G=soup.read(sys.argv[1]); P=[]
for (n,m),t in G.items():
    if n.startswith('SideRoad_W') and ('SideAsphalt' in m): P+=[shapely.Polygon(x) for x in t[soup.up(t)][:,:,[0,2]]]
U=unary_union([p.buffer(.01) for p in P]); B=U.boundary; shapely.prepare(U); T0,T1=3305.,5460.
for nm,s in (('PL','EL'),('PR','ER')):
    t=np.arange(T0,T1,2.); v=np.interp(t,*np.array(getattr(D,nm),float).T); Q=Yf(t,v); d=shapely.distance(B,shapely.points(Q)); bad=d>.61; print(nm,'read edge against the built one: within 2 ft %.1f %%, most %.2f m at %d; over 2 ft at'%((~bad).mean()*100,d.max(),t[d.argmax()]),np.unique(np.round(t[bad]/10)*10)[:12])
q=np.concatenate([t for (n,m),t in G.items() if n.startswith('SideRoad_W') and 'SidePaint' in m]); c=q.mean(1)[:,[0,2]]; a=np.linalg.norm(np.cross(q[:,1]-q[:,0],q[:,2]-q[:,0]),axis=1)/2; tt,vv=toY(c); tw,vw,W_=white(3262.,5482.)
i=np.clip(((tt-tw[0])/.25).round().astype(int),0,len(tw)-1); k=np.arange(-14,15); j=np.clip(((vv-vw[0])/.05).round().astype(int)[:,None]+k,0,len(vw)-1); g=W_[i[:,None],j]; w=np.abs(vv)>.5; best=np.abs(k[g[w].argmax(1)]*.05); s=g[w].max(1)>5; aw=a[w]
print('white paint: %.0f m2 of area found on the photo for %.0f %%; there it lies off by %.2f m in the middle, %.2f at 95 %%'%(aw.sum(),100*aw[s].sum()/aw.sum(),np.median(best[s]),np.percentile(best[s],95)))
