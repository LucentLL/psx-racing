# softtips.py <in> <out> : where a lawn runs out in a sharp point between two pavements (build 9, 6,800 m), the point is paved and the grass ends round. A tip = what a disc of 2 ft cannot reach inside the grass
import sys,json,time,numpy as np,shapely,safejson,cutlib as C,soup
d=json.load(open(sys.argv[1])); W=np.load('waypoints.npy')[:,[0,2]]; tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)]; R=.6
LT=np.concatenate([shapely.polygons(tri(p)[:,:,[0,2]]) for p in d['parts'] if p['m'] in('asphalt','gravel') and p['k']>=30 and len(p['t'])]); LOTK=shapely.union_all(shapely.buffer(LT,.02)).buffer(.28); NEAR=LOTK.simplify(.3).buffer(10); shapely.prepare(NEAR)
def U(ms):
    G=np.concatenate([shapely.polygons(tri(p)[:,:,[0,2]]) for p in d['parts'] if p['m'] in ms and len(p['t'])]); G=G[shapely.intersects(NEAR,G)]; return shapely.union_all(shapely.buffer(G,.006,quad_segs=1)).simplify(.003)
lots=U(('asphalt','gravel')); LB=lots.buffer(.02,quad_segs=1); shapely.prepare(LB); shapely.prepare(LOTK)
soft=U(('verge','floor','median')); other=U(('gutter','curb','walk','ramp')); B=json.load(open('main/brock_town.json')); H=shapely.union_all([shapely.Polygon(np.array(b['xz']).reshape(-1,2)) for b in B['buildings']])
zone=LOTK.simplify(.3).buffer(8); shapely.prepare(other); S=soft.intersection(zone).union(H); rest=S.difference(S.buffer(-R).buffer(R+.01)); T=[]; print('%d pieces'%len(getattr(rest,'geoms',[rest])),flush=True)
for g in getattr(rest,'geoms',[rest]):
    if g.geom_type!='Polygon' or not .12<g.area<14: continue
    e=g.exterior; hard=e.intersection(LB).length/e.length
    if hard<.6 or g.distance(LOTK)>.2 or g.distance(other)<.02 or g.distance(H)<.02 or g.boundary.intersection(zone.boundary).length>.05: continue
    T.append(g.buffer(.01))
if T:
    G=shapely.union_all(T); K={}
    n,a=C.take(d,('verge','floor','median'),G,to='_tip'); A=np.concatenate([tri(p) for p in d['parts'] if p['m']=='asphalt' and len(p['t'])]); from scipy.spatial import cKDTree; V0=A.reshape(-1,3); KD=cKDTree(V0[:,[0,2]]); dy=[]
    P={(p['k'],p['m']):p for p in d['parts']}
    for p in [p for p in d['parts'] if p['m']=='_tip']:
        V=np.array(p['v'],float).reshape(-1,3); q,i=KD.query(V[:,[0,2]]); c=q<.06; dy+=list(V[c,1]-V0[i[c],1]); V[c,1]=V0[i[c],1]; L=[(V[t],V[t][:,[0,2]].copy(),np.zeros(3)) for t in np.array(p['t'],int).reshape(-1,3)]; C.put(d,30,'asphalt',L)
    d['parts']=[p for p in d['parts'] if p['m']!='_tip']
    at=[int(np.hypot(*(W-np.array(g.centroid.coords[0])).T).argmin()*4) for g in T]; print('%d grass points paved, %.1f m2, at m %s; heights beside them differ %.0f mm at most'%(len(T),a,sorted(zip(at,[round(g.area,1) for g in T])),1000*np.abs(dy).max() if len(dy) else 0))
else: print('no grass points')
safejson.save(d,sys.argv[2])
