# lowends.py <in> <out> : a raised walk that stops at a mouth goes down to the pavement over its last 6 ft (the photos show a ramp there), curb and all; grass that touches it comes along. Ends within 9 m of the lap line only: the street's own walks
import sys,json,numpy as np,shapely,safejson,cutlib as C; A=sys.argv[:]; sys.argv=['x',A[1]]
import walkends as WE; from scipy.spatial import cKDTree
d=WE.d; W=WE.W; E,_=WE.ends(); R=1.9; HARDS=('walk','curb','ramp'); SOFT=('verge','floor','median')
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)]
asp=np.concatenate([shapely.polygons(tri(p)[:,:,[0,2]]) for p in d['parts'] if p['m'] in('asphalt','gravel','gutter','walk') and len(p['t'])]); ST=shapely.STRtree(asp); K=cKDTree(W); use=[]
for m,e,L,r in E:
    i=K.query(m)[1]; q=m-r*.9      # beyond the end: pavement?
    if np.hypot(*(W[i]-m))>9 or len(ST.query(shapely.Point(q),predicate='within'))==0: continue
    use.append((m,e,L,r,i*4))
import soup; PV=np.concatenate([tri(p) for p in d['parts'] if p['m'] in('asphalt','gravel','gutter','walk') and len(p['t'])]); TP=soup.Top(PV[soup.up(PV)]); F=np.concatenate([tri(p).reshape(-1,3) for p in d['parts'] if p['m']=='curbface' and len(p['t'])]); G=np.concatenate([tri(p).reshape(-1,3) for p in d['parts'] if p['m']=='gutter' and len(p['t'])]); KG=cKDTree(G[:,[0,2]]); done=[]
def drop(m,e,L,r):
    lat=np.linspace(-.35,.35,5)*L; h1=TP.at(np.array([m+e*x*.7+r*.9 for x in lat]))[0]; h2=TP.at(np.array([m+e*x*.7+r*1.8 for x in lat]))[0]; hi=np.where((h1>-1e8)&(h2>-1e8),2*h1-h2,-1e9); lo=TP.at(np.array([m+e*x-r*.75 for x in lat]))[0]; ok=(hi>-1e8)&(lo>-1e8)
    return float(np.median((hi-lo)[ok]))-.012 if ok.any() else None
u2=[]
for m,e,L,r,s in use:      # where the walk goes on across a drive, sunk: the end found is the sunk piece's, the raised one begins behind the gutter
    D=drop(m,e,L,r)
    if D is not None and D<-.06: m,r=m-r*.42,-r; D=drop(m,e,L,r)
    if D is None or not .03<D<.35: print('at %d m the end stands %s in over what lies before it: left'%(s,'?' if D is None else '%.0f'%(D*39.4))); continue
    if any(np.hypot(*(m-x[0]))<.8 and x[3]@r>0 for x in u2): continue
    u2.append((m,e,L,r,s,D))
use=u2; n=C.split(d,HARDS+('curbface',),[(m+r*R,e,L/2+.6) for m,e,L,r,_,_ in use])+C.split(d,SOFT,[(m+r*R,e,L/2+1.2) for m,e,L,r,_,_ in use])
for m,e,L,r,s,D0 in use:
    WV=[]
    for pas in(0,1):
        for p in d['parts']:
            if not len(p['v']) or p['m'] not in((HARDS+('curbface',)) if pas==0 else SOFT): continue
            V=np.array(p['v'],float).reshape(-1,3); q=V[:,[0,2]]-m; t=q@r; l=np.abs(q@e); z=(t>-.17)&(t<R+.01)&(l<L/2+.5)
            if not z.any(): continue
            if pas==1:
                h,k=cKDTree(np.array(WV)[:,[0,2]]).query(V[:,[0,2]]); z&=h<.04; V[z,1]=np.array(WV)[k[z],1] if z.any() else V[z,1]
            else:
                gy=G[KG.query(V[z][:,[0,2]])[1],1]+.008; y=V[z,1]; new=np.maximum(y-D0*(1-np.clip(t[z]/R,0,1)),np.minimum(gy,y)) if p['m']!='walk' else y-D0*(1-np.clip(t[z]/R,0,1)); V[z,1]=new
                if p['m']!='curbface': WV+=list(V[z])
            p['v']=[round(float(x),4) for x in V.ravel()]
    done.append((s,round(D0*39.4,1)))
print('%d of %d square ends lowered over 6 ft (%d faces cut there); (lap m, inches taken off at the end): %s'%(len(done),len(E),n,done)); safejson.save(d,A[2])
