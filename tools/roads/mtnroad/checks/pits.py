# pits.py <in.json> <out.json> : the laid land beside a side road up to the surveyed ground where it had dived under the road's bed (pits 2 to 7 ft deep beside the asphalt)
import sys; AR=sys.argv[:]; src=open('rearm.py').read(); sys.argv=['rearm.py',AR[1],AR[1]]; exec(src[:src.index("SPEC=[")])
from shapely.ops import unary_union
LP=[p for p in d['parts'] if p['m'] in('verge','floor')]; tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
A=shapely.union_all(shapely.buffer(shapely.polygons(np.concatenate([tri(p) for p in d['parts'] if p['m'] not in('white','yellow')])[:,:,[0,2]]),.03)); A=max(getattr(A,'geoms',[A]),key=lambda g:g.area); OUT=shapely.LineString(A.exterior.coords); shapely.prepare(OUT)
tot=0
for r in d['roads']:
    if r.get('cont')!=3: continue
    P=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; s=np.arange(0,min(c[-1],48.),.5); C=np.stack([np.interp(s,c,P[:,k]) for k in(0,1)],1); yc=np.interp(s,c,y); off=gaussian_filter1d(yc-lidar(C),4.); hw=np.interp(s,[0,16],[r.get('w0',r['w'])/2,r['w']/2]); L=shapely.LineString(C); shapely.prepare(L); n_=0; dp=0.; wh=0.
    for p in LP:
        V=np.array(p['v'],float).reshape(-1,3); q=shapely.points(V[:,[0,2]]); e=shapely.distance(L,q); i=np.nonzero(e<8.)[0]
        if not len(i): continue
        t=shapely.line_locate_point(L,q[i]); e=e[i]-np.interp(t,s,hw); k=(e>.12)&(e<4.5)&(t>.5)&(t<s[-1]-.5)&(shapely.distance(OUT,q[i])>.4); i,t,e=i[k],t[k],e[k]
        if not len(i): continue
        g=lidar(V[i][:,[0,2]])+np.interp(t,s,off)*np.clip(1-(e-.5)/4.,0,1); low=(V[i,1]<g-.25)&(np.interp(t,s,yc)-V[i,1]>.3); j=i[low]
        if not len(j): continue
        q_=g[low]-V[j,1]; n_+=len(j); wh=t[low][q_.argmax()] if q_.max()>dp else wh; dp=max(dp,q_.max()); V[j,1]=np.minimum(g[low]-.03,np.interp(t[low],s,yc)-.06+np.maximum(e[low]-.7,0)*.6); p['v']=[round(float(x),4) for x in V.ravel()]
        if p.get('w'): w=np.array(p['w'],float); w[j]=0.; p['w']=[round(float(x),4) for x in w]
    if n_: tot+=n_; print('  %-14s at %d: %d corners up, %.1f ft most, %.0f m out'%((r['name'] or r['cls'])[:14],r['st'],n_,dp*3.28,wh))
print('pits beside the side roads filled: %d corners'%tot); json.dump(d,open(AR[2],'w'),separators=(',',':'),allow_nan=False)
