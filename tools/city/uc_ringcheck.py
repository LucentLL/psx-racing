# uc/ringcheck.py DATA TILES OWNFILE : each traced outline against the asphalt the tiles draw: area missing along the outline (pieces over 1 m2), in stations
import os,sys,json,numpy as np,shapely; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow,olblock as O; from shapely.geometry import Polygon; from shapely.ops import unary_union
D,TL,OF=sys.argv[1:4]; own=set(json.load(open(OF))); C={}; n=0; ISL=[shapely.make_valid(Polygon(q['ring'])) for q in json.load(open(ow.WD+'al_isl.json'))]
for b in O.read(D+'/CityPlan/charlotte_outlines.bytes')[1]:
    if b['own'] not in own: continue
    R=np.array(b['ring'],float); P=shapely.make_valid(Polygon(R)); x0,z0=R.min(0); x1,z1=R.max(0); A=[]
    for tx in range(int((x0-60)//256),int((x1+60)//256)+1):
        for tz in range(int((z0-60)//256),int((z1+60)//256)+1):
            f=os.path.join(TL,'t%d_%d.bin'%(tx,tz))
            if not os.path.exists(f): continue
            if f not in C: M,sl=seat.tile(f); C[f]=M[1][0]
            t=C[f]; m=(t[:,:,0].min(1)<x1)&(t[:,:,0].max(1)>x0)&(t[:,:,2].min(1)<z1)&(t[:,:,2].max(1)>z0); t=t[m][:,:,[0,2]]; a=np.abs((t[:,1,0]-t[:,0,0])*(t[:,2,1]-t[:,0,1])-(t[:,2,0]-t[:,0,0])*(t[:,1,1]-t[:,0,1])); A.append(shapely.polygons(t[a>1e-4]))
    u=unary_union([a.buffer(.01,quad_segs=1) for a in np.concatenate(A)]); H=unary_union([shapely.make_valid(Polygon(h[1])) for h in b["holes"]]) if len(b['holes']) else Polygon()
    miss=P.difference(u).difference(unary_union([H.buffer(1.2)]+[g.buffer(.5) for g in ISL if g.intersects(P)])); mm=[g for g in getattr(miss,'geoms',[miss]) if g.area>1 and g.buffer(-.15).area>.3]; n+=len(mm); o=[]
    ex=u.intersection(P.buffer(1.5)).difference(P.buffer(.35)); ends=unary_union([shapely.LineString([R[i],R[(i+1)%len(R)]]) for i in range(len(R)) if b['flag'][i]]+[shapely.LineString([a[3],a[4]]) for a in b['arms']]).buffer(4); ee=[g for g in getattr(ex.difference(ends),'geoms',[ex.difference(ends)]) if g.area>4]; n+=len(ee)
    for g in sorted(mm,key=lambda g:-g.area)[:8]: c=ow.sy(np.array([g.centroid.coords[0]])).reshape(-1); o.append((*(round(float(v),1) for v in c[:2]),round(g.area,1)))
    print(b['own'],'points',len(R),'area %.0f'%P.area,'missing',o,'asphalt beyond the curb',[tuple(round(float(v),1) for v in ow.sy(np.array([g.centroid.coords[0]]))[0])+(round(g.area),) for g in ee][:6])
print(n,'places where asphalt of the outline is not drawn')
