# notch.py <in> <out> <waypoints.npy> <station> <side 1 right / -1 left> [metres of fade=16] : where two traced spans of pavement do not meet (a step in its edge across the road), the edge before the step is eased over to the edge behind it; its land and its white line go along
import sys,json,numpy as np,shapely,safejson; from scipy.spatial import cKDTree
A=sys.argv; d=json.load(open(A[1])); wp=np.load(A[3])[:,[0,2]]; st0=float(A[4]); sd=int(A[5]); F=float(A[6]) if len(A)>6 else 16.
K=cKDTree(wp)
def SV(X):
    i=np.clip(K.query(X)[1],1,len(wp)-2); j=np.where(((X-wp[i])*(wp[i+1]-wp[i])).sum(1)>=0,i,i-1); t=wp[j+1]-wp[j]; L=np.hypot(*t.T); t/=L[:,None]; a=((X-wp[j])*t).sum(1); return j*4+a/L*4,(X[:,0]-wp[j,0])*t[:,1]-(X[:,1]-wp[j,1])*t[:,0],np.stack([t[:,1],-t[:,0]],1)
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int)].reshape(-1,3,3); T=np.concatenate([tri(p) for p in d['parts'] if p['m']=='asphalt' and len(p['t'])])[:,:,[0,2]]; s,v,_=SV(T.mean(1)); T=T[(np.abs(s-st0)<40)&(np.abs(v)<15)]; U=shapely.union_all(shapely.buffer(shapely.polygons(T),.003)); U=max(getattr(U,'geoms',[U]),key=lambda g:g.area)
E=shapely.get_coordinates(shapely.segmentize(U.exterior,.2)); s,v,_=SV(E); m=(v*sd>2)&(np.abs(s-st0)<30); s,v=s[m],v[m]*sd
g=np.arange(st0-6,st0+6,.25); ev=np.array([np.median(v[np.abs(s-x)<.3]) if (np.abs(s-x)<.3).any() else np.nan for x in g]); i=int(np.nanargmax(np.abs(np.diff(ev)))); S0=g[i]+.125; a=np.nanmedian(ev[max(0,i-6):i-1]); b=np.nanmedian(ev[i+3:i+9]); a-=0; D=a-b; print('step at %.1f m: edge %.2f before, %.2f m behind it, %.2f m'%(S0,a,b,D)); assert .1<abs(D)<2
TOL=.12
def shift(m,D):
    n=0
    for p in d['parts']:
        if p['m'] not in m: continue
        V=np.array(p['v'],float).reshape(-1,3)
        if not len(V): continue
        s,v,N=SV(V[:,[0,2]]); v=v*sd; e=np.interp(s,g_s,g_v); w=np.clip((s-(S0-F))/F,0,1); w=w*w*(3-2*w); k=(s>S0-F)&(s<S0+.6)&(np.abs(v-e)<TOL if TOL>.15 else (v>e-1.25)&(v<e+.12))&((s<S0-.6)|(v>b+.05*np.sign(D)))
        if k.any(): V[k]-=np.c_[N[k,0],np.zeros(k.sum()),N[k,1]]*(D*w[k]*sd*(1. if TOL>.15 else np.clip((v[k]-e[k]+1.25)/1.1,0,1)))[:,None]; n+=int(k.sum()); p['v']=[round(float(x),4) for x in V.ravel()]
    return n
o=np.argsort(s); 
q=(s<S0-1)&(s>S0-F); c1=np.polyfit(s[q],v[q],2 if q.sum()>20 else 1); g_s=np.arange(S0-F-1,S0+.5,.25); g_v=np.polyval(c1,g_s); print('corners moved',shift(('asphalt','verge','floor'),D))
# the white line has its own step near by: the same for it
W=np.concatenate([np.array(p['v'],float).reshape(-1,3)[:,[0,2]] for p in d['parts'] if p['m']=='white']); s2,v2,_=SV(W); v2=v2*sd; e0=np.where(s2<S0,np.polyval(c1,s2),b); q=(np.abs(s2-S0)<F+8)&(v2<e0-.1)&(v2>e0-1.7); s2,v2=s2[q],v2[q]; o=np.argsort(s2); s2,v2=s2[o],v2[o]; big=[(abs(np.median(v2[(s2<x)&(s2>x-3)])-np.median(v2[(s2>x)&(s2<x+3)])),x) for x in np.arange(S0-F+4,S0+6,.25) if ((s2<x)&(s2>x-3)).any() and ((s2>x)&(s2<x+3)).any()]; j,x=max(big)
if j>.2:
    S1=S0; S0=max(z for y,z in big if y>j-.05); lo=v2[(s2<S0)&(s2>S0-3)]; hi=v2[(s2>S0)&(s2<S0+3)]; D=np.median(lo)-np.median(hi); q=(s2<S0)&(s2>S0-F); c1=np.polyfit(s2[q],v2[q],1); g_s=np.arange(S0-F-1,S0+.5,.25); g_v=np.polyval(c1,g_s); TOL=.2; b=np.median(hi); print('white line: step at %.1f m, %.2f m, corners moved'%(S0,D),shift(('white',),D))
safejson.save(d,A[2])
