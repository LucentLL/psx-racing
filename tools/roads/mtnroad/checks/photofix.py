# photofix.py <in> <out> : places where a line stops on the photo and ran on in the build (or the other way round), read 12-29 on overview.py's pictures. Frame of roofview: (s0, L), then lap metres from, to, metres right from, to
import sys; A=sys.argv[:]; sys.argv=['x','brock']
from stages import *; import json,shapely,safejson,cutlib as C; from roofview import rframe
st=Stage('brock'); d=json.load(open(A[1])); W=np.load('waypoints.npy')[:,[0,2]]
CUT=[('yellow',(6545,60),6577.6,6594),('yellow',(7290,60),7323.3,7342.7),('yellow',(7370,36),7376.4,7388.9),('white',(6796,34),6803,6814)]
def zone(f,a,b,v0,v1): o,u,v=rframe(st,*f); return shapely.Polygon([o+u*(s-f[0])+v*q for s,q in((a,v0),(a,v1),(b,v1),(b,v0))])
for m,f,a,b in CUT: Z=zone(f,a,b,-9,9) if m=='yellow' else zone(f,a,b,1.2,4.2); print(m,a,b,'%d faces, %.2f m2 taken out'%C.take(d,(m,),Z))
# Main Street, at the junction: the double yellow runs 11 ft further down (6,909 -> 6,905.7 m)
o,u,v=rframe(st,6900,60)
for p in d['parts']:
    if p['m']!='yellow' or not len(p['t']): continue
    V,I,U,w=C.arr(p); S=(V[:,[0,2]]-o)@u; Q=(V[:,[0,2]]-o)@v; low=S[I[(np.abs(Q[I]).max(1)<9)&(S[I].min(1)>4)&(S[I].max(1)<16)].ravel()] if len(I) else []
    if len(low)==0: continue
    s0=low.min(); print('end at %.1f'%s0); Z=shapely.Polygon([o+u*x+v*y for x,y in((s0-.1,-9),(s0-.1,9),(s0+3.4,9),(s0+3.4,-9))]); L=[]
    for f in I:
        P=shapely.Polygon(V[f][:,[0,2]])
        if P.intersects(Z): L+=C.pieces(V,U,w,f,P.intersection(Z))
    X=np.concatenate([a for a,_,_ in L]); x=(X[:,[0,2]]-o)@u; a=X[x<s0+.15].mean(0); b=X[x>s0+3.25].mean(0); C.put(d,p['k'],'yellow',[(q+(a-b),r,t) for q,r,t in L]); print('yellow carried on from %.1f m by %.1f m'%(6900+s0,np.hypot(*(a-b)[[0,2]])))
# the white edge line runs on across the gravel mouth by the red-roofed shop
import soup
def tri(p): return np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)]
S=np.concatenate([tri(p) for p in d['parts'] if p['m'] in('asphalt','gravel','gutter') and len(p['t'])]); TS=soup.Top(S[soup.up(S)])
for f,pts in[((6885,40),[(6908.9,-.36),(6907,-.52),(6905,-.72),(6902.5,-.87),(6900.5,-.86),(6898.5,-.7),(6896.4,-.44)])]:
    o,u,v=rframe(st,*f); from scipy.interpolate import CubicSpline; q=np.array([o+u*(a-f[0])+v*b for a,b in pts]); t=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; s=np.linspace(0,t[-1],int(t[-1]/.35)); c=CubicSpline(t,q)(s); T=np.gradient(c,axis=0); T/=np.hypot(*T.T)[:,None]; N=np.c_[T[:,1],-T[:,0]]; L=[]
    X=np.stack([c-N*.057,c+N*.057],1); y=TS.at(X.reshape(-1,2))[0].reshape(-1,2)+.013; k=next(p['k'] for p in d['parts'] if p['m']=='white' and len(p['t']) and np.hypot(*(np.array(p['v']).reshape(-1,3)[:,[0,2]]-q[0]).T).min()<1)
    for i in range(len(s)-1):
        for a in(((i,0),(i,1),(i+1,0)),((i,1),(i+1,1),(i+1,0))):
            P=np.array([[X[j][e][0],y[j][e],X[j][e][1]] for j,e in a]); U=np.array([[float(e),s[j]] for j,e in a]); 
            if not soup.up(P[None])[0]: P=P[::-1]; U=U[::-1]
            L.append((P,U,np.zeros(3)))
    C.put(d,k,'white',L); print('white line laid on, %.1f m, part %d'%(t[-1],k))
safejson.save(d,A[2])
