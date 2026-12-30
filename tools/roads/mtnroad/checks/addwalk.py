# addwalk.py <in> <out> : a walk behind a curb that the photo shows and the build had as grass: (name, frame of roofview, a point on the curb, width in m)
import sys; A=sys.argv[:]; sys.argv=['x','brock']
from stages import *; import json,shapely,safejson,cutlib as C,soup; from roofview import rframe
st=Stage('brock'); d=json.load(open(A[1])); WALK=[('the junction, right-hand corner',(6796,34),(6818,4.4),2.1)]
B=json.load(open('main/brock_town.json')); H=shapely.union_all([shapely.Polygon(np.array(b['xz']).reshape(-1,2)) for b in B['buildings']]).buffer(.15); tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)]
U=lambda m:shapely.union_all(shapely.buffer(np.concatenate([shapely.polygons(tri(p)[:,:,[0,2]]) for p in d['parts'] if p['m'] in m and len(p['t'])]),.006))
hard=U(('asphalt','gutter','curb','ramp','walk','gravel')); curb=U(('curb',))
# bay lines of an older reading under a lot's own rows (the lot at 6,790 m had both)
import lots_brock as LB; n=0
for q in LB.LOTS:
    if q[0] not in('F5','H4','L1'): continue      # (the ladder strip by the road at 7,230 m lies in lot L3 and is real)
    o,u,v=rframe(st,float(q[1][0]),float(q[1][1])); L=shapely.Polygon([o+u*(a-q[1][0])+v*b for a,b in q[3]]).buffer(-.35); c=C.take(d,('white',),L,ks={p['k'] for p in d['parts'] if p['k']<29}); n+=c[0]
    if c[0]: print('older bay lines taken out of lot',q[0],'%.2f m2'%c[1])
for name,f,(a,b),w in WALK:
    o,u,v=rframe(st,*f); pt=shapely.Point(o+u*(a-f[0])+v*b); g=min(getattr(curb,'geoms',[curb]),key=lambda g:g.distance(pt)); print(name,'curb %.1f m2, %.2f m from the point'%(g.area,g.distance(pt)))
    c=np.array(g.exterior.coords)[:-1]; D=np.hypot(*(c[:,None]-c[None]).transpose(2,0,1)); i,j=np.unravel_index(D.argmax(),D.shape); cap=[]
    for e in(c[i],c[j]):      # the walk ends where the curb ends, square
        far=c[np.argsort(np.abs(np.hypot(*(c-e).T)-2.5))[0]] if len(c)<9 else np.array(shapely.intersection(g,shapely.Point(e).buffer(3)).centroid.coords[0]); t=(e-far)/np.hypot(*(e-far)); q=np.array([t[1],-t[0]]); cap.append(shapely.Polygon([e-q*4,e+q*4,e+q*4+t*5,e-q*4+t*5]))
    Z=g.buffer(w,cap_style='flat',join_style='round').difference(hard).difference(H).difference(shapely.union_all(cap)).buffer(-.12).buffer(.12); Z=shapely.union_all([z for z in getattr(Z,'geoms',[Z]) if z.area>1.5]).simplify(.02)
    T=np.concatenate([tri(p) for p in d['parts'] if p['m']=='curb' and len(p['t'])]); T=T[soup.up(T)]; T=T[shapely.intersects(g.buffer(.05),shapely.polygons(T[:,:,[0,2]]))].reshape(-1,3); from scipy.spatial import cKDTree; K=cKDTree(T[:,[0,2]])
    dy=[]; 
    n,m2=C.take(d,('verge','floor','median'),Z.buffer(.07,join_style='mitre').difference(H).difference(shapely.union_all(cap)),to='_new'); k=[p for p in d['parts'] if p['m']=='_new']
    for p in k:      # level with the curb, rising 2 % away from it; the land behind it stays, so the step to it is measured
        V=np.array(p['v'],float).reshape(-1,3); q,i=K.query(V[:,[0,2]],k=3); q=np.maximum(q,.01); yc=(T[i,1]/q).sum(1)/(1/q).sum(1); new=yc+.02*q[:,0]; dy.append(V[:,1]-new); 
        s=((V[:,[0,2]]-o)@u); r=((V[:,[0,2]]-o)@v); V[:,1]=new; p['v']=[round(float(x),4) for x in V.ravel()]; p['u']=[round(float(x),4) for x in np.c_[r,s].ravel()]; p['m']='walk'; p['w']=[]
        # and the grass that touches it comes along
        KV=cKDTree(V[:,[0,2]])
        for e in d['parts']:
            if e['m'] not in('verge','floor','median') or not len(e['t']): continue
            X=np.array(e['v'],float).reshape(-1,3); h,j=KV.query(X[:,[0,2]]); c=(h<.03)&(np.abs(X[:,1]-V[j,1])<.6); X[c,1]=V[j[c],1]; e['v']=[round(float(x),4) for x in X.ravel()]
    dy=np.concatenate(dy); print('  walk of %.0f m2 out of %d faces; the grass there stood %.0f to %.0f in off the walk\'s height'%(m2,n,dy.min()*39.4,dy.max()*39.4))
P={}
for p in d['parts']:
    key=(p['k'],p['m'])
    if key in P and p['m']=='walk':
        q=P[key]; b0=len(q['v'])//3; q['v']=list(q['v'])+list(p['v']); q['u']=list(q['u'])+list(p['u']); q['t']=list(q['t'])+[x+b0 for x in p['t']]; q['w']=(list(q['w'])+[0.]*(len(p['v'])//3)) if len(q.get('w') or ()) else q.get('w',[]); p['t']=[]; p['v']=[]; p['u']=[]; p['w']=[]
    else: P[key]=p
d['parts']=[p for p in d['parts'] if len(p['v'])]; safejson.save(d,A[2])
