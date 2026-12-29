# a town street with curbs, walks, drives and lots as clean regions in MAP coordinates, from readings in its own yellow-line frame. Used by ../mesh.py through MTN_REG=regions_main
import sys; sys.path.insert(0,__import__('os').path.dirname(__file__)); sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from yframe import *
import trace_main as T
import shapely
from shapely.geometry import Polygon,LineString,Point,box
from shapely.ops import unary_union
from scipy.ndimage import gaussian_filter1d
TOWN=True; S=st; MD=W+'main/mesh/'; os.makedirs(MD,exist_ok=True); SH=np.zeros(2); M=lambda p: np.asarray(p,float); EASE=getattr(T,'EASE',30.); HW=3.2
WPA=np.load(W+'waypoints.npy'); I0,I1=T.I0,T.I1
_s=np.arange(4.*I0-90,4.*I1+90,.1); _T=S.at(_s); WS={i:float(_s[int(np.hypot(*(_T-WPA[i][[0,2]]).T).argmin())]) for i in range(I0-12,I1+13)}; S0,S1=WS[I0],WS[I1]; RS0=S0-14.
_wi=np.arange(I0-12,I1+13); _wt,_wv=toY(WPA[_wi][:,[0,2]]); tw=lambda i: float(_wt[i-I0+12]); vw=lambda i: float(_wv[i-I0+12]); T0,T1,V0,V1=tw(I0),tw(I1),vw(I0),vw(I1)
sm=lambda k: k*k*(3-2*k)
def ends_(t): return np.clip(1-(t-T0)/EASE,0,1),np.clip(1-(T1-t)/EASE,0,1)
def shift(t):      # at the two ends the whole cross-section lies on the lap's own line and moves over to the photo's place within EASE metres
    t=np.asarray(t,float); a,b=ends_(t); return np.interp(t,_wt,_wv)*np.maximum(sm(a),sm(b))
NECK=25.
def neck_(t): t=np.asarray(t,float); return sm(np.clip(1-(t-T0)/NECK,0,1)),sm(np.clip(1-(T1-t)/NECK,0,1))
def pos(t,v):      # a place in the street's frame -> map metres; at the very ends square to the lap's own rings
    t=np.asarray(t,float); v=np.broadcast_to(np.asarray(v,float),t.shape); c=shift(t); P=Yf(t,v+c)
    for tE,i in ((T0,I0),(T1,I1)):
        k=sm(np.clip(1-np.abs(t-tE)/12.,0,1)); m=k>0
        if not m.any(): continue
        j=np.arange(i-9,i+10)-I0+12; j=j[(j>=0)&(j<len(_wt))]; s=np.interp(t[m],_wt[j],[WS[int(_wi[q])] for q in j]); Q=S.at(s)+S.right(s)*v[m][:,None]; P[m]+=(Q-P[m])*k[m][:,None]
    return P
def line(K,h=1.,sig=2.):      # a reading as a smooth curve v(t), a point every metre
    K=np.array(K,float); t=np.arange(K[0,0],K[-1,0]+h*.5,h); v=np.interp(t,K[:,0],K[:,1]); return t,gaussian_filter1d(v,sig/h,mode='nearest')
def edge(n,t):      # curb face or pavement edge; onto the ring's own edge at the two ends
    q,v=line(getattr(T,n)); v=np.interp(t,q,v); a,b=neck_(t); s=1 if n=='PR' else -1; v=v+(s*HW-v)*a; return v+(s*HW-v)*b
def dn(P,h=2.):      # an outline's points (t,v), no step longer than h
    P=np.array(P,float); o=[P[:1]]
    for a,b in zip(P[:-1],P[1:]): n=max(1,int(np.ceil(np.hypot(*(b-a))/h))); o.append(a+(b-a)*(np.arange(1,n+1)/n)[:,None])
    return np.vstack(o)
def pg(P): P=dn(P); q=Polygon(pos(P[:,0],P[:,1])); return q if q.is_valid else q.buffer(0)
def big(g): return max(getattr(g,'geoms',[g]),key=lambda q:q.area)
tt=np.arange(math.ceil(T0*2)/2+.25,T1-.2,1.); tt=np.concatenate([[T0],tt,[T1]])
ROAD=Polygon(np.vstack([pos(tt,edge('CL',tt)),pos(tt,edge('PR',tt))[::-1]])).buffer(0)
ARM={k:pg(p) for k,(s,p) in T.ARMS.items()}
FULL=unary_union([ROAD]+[a.buffer(.02) for a in ARM.values()]).buffer(.15,join_style=2).buffer(-.3,join_style=2).buffer(.15,join_style=2); FULL=big(FULL); FULL=Polygon(FULL.exterior,[i for i in FULL.interiors if Polygon(i).area>4])
ISLP=[pg(p) for p in getattr(T,'ISLANDS',[])]; ISLU=unary_union(ISLP) if ISLP else Polygon(); GR=ISLU; PAVE=FULL.difference(ISLU) if ISLP else FULL
# ---- where the paving goes on (a side road or a drive of its own starts there), where it ends, where it has no curb
def far(k):      # the two corners of an opening's outer end
    if k in T.FAR: return np.array(T.FAR[k],float)
    p=np.array(T.ARMS[k][1],float); m=np.nonzero(np.abs(p[:,1])>=np.abs(p[:,1]).max()-.35)[0]; return p[[m[0],m[-1]]]
END=[(k,pos(far(k)[:,0],far(k)[:,1])) for k in T.GOES]+[('end0',pos(np.array([T0,T0]),np.array([-6.,6.]))),('end1',pos(np.array([T1,T1]),np.array([-6.,6.])))]
GO_=unary_union([LineString(p).buffer(.5) for k,p in END]); NC=unary_union([pg([(a,v0),(b,v0),(b,v1),(a,v1)]) for a,b,v0,v1 in T.NOCURB]); HAS=unary_union([pg([(a,v0),(b,v0),(b,v1),(a,v1)]) for a,b,v0,v1 in getattr(T,'CURBED',[])]) if getattr(T,'CURBED',[]) else Polygon()
NC=NC.difference(HAS); OPEN=unary_union([NC,GO_]); NOROAD=NC.difference(GO_)
# ---- walks: between curb and back of walk; round the corners into the streets; the strips that run on over the drives
def strip_(A,B,a,b): t=np.arange(a,b+.5,1.); t[-1]=b; ea=line(A); eb=line(B); return Polygon(np.vstack([pos(t,np.interp(t,*ea)),pos(t,np.interp(t,*eb))[::-1]])).buffer(0)
_wl=[strip_(T.CL,T.WL,a,b) for a,b in T.WALKL]; _wr=[strip_(T.PR,K,K[0][0],K[-1][0]) for K in T.WALKR]
_wa=[LineString(pos(dn(p)[:,0],dn(p)[:,1])).buffer(w,cap_style=2) for p,w in T.WALKC]
WALKU=unary_union(_wl+_wr+_wa).buffer(.05).buffer(-.05); APRON=unary_union([strip_(T.CL,T.WL,a-1,b+1) for a,b in T.OVER]+[strip_(T.PR,[(a-9,5.9),(b+9,5.9)],a-1,b+1) for a,b in T.OVERR]).intersection(PAVE.buffer(-.5)).difference(ROAD.buffer(.02)) if T.OVER else Polygon()
# ---- paint
def vline(K,a,b,dv=0.): t=np.arange(a,b+.5,1.); t[-1]=b; e=line(K); return pos(t,np.interp(t,*e)+dv)
LINES=[]
def yv(t): return np.zeros(len(t))
for a,b in T.YEL:
    t=np.arange(a,b+.5,1.); t[-1]=b
    for o in(-.10,.10): LINES.append(('y',.10,None,pos(t,yv(t)+o)))
def wv(K,s,t): e=line(K); v=np.interp(t,*e); a,b=neck_(t); v=v+(s*3.03-v)*a; return v+(s*3.03-v)*b
for n,a,b,da in T.WHITE: t=np.arange(a,b+.5,1.); t[-1]=b; LINES.append(('w',.12,da,pos(t,wv(getattr(T,n),-1 if n=='EL' else 1,t))))
for c,w,da,p in T.MORE: p=dn(p,1.); LINES.append((c,w,da,pos(p[:,0],p[:,1])))
for p in T.CROSS: p=dn(p); LINES.append(('w',.25,None,pos(p[:,0],p[:,1])))
for a,b,K0,K1,step in T.LADDER:
    for K in (K0,K1): LINES.append(('w',.10,None,pos(*(lambda t: (t,np.full(len(t),K)))(np.linspace(a,b,max(2,int(b-a)))))))
    for x in np.arange(a+.3,b,step): LINES.append(('w',.10,None,pos(np.array([x,x+.5]),np.array([K0,K1]))))
for t0_,v0_,g_ in T.BIKES:      # a bicycle and its arrow, 3.3 m long, along the lane
    ring=lambda c: [(c+.27*math.sin(a),.27*math.cos(a)) for a in np.linspace(0,2*math.pi,11)]
    for q in (ring(-.55),ring(.45),[(-.55,0),(-.1,.32),(.35,.30),(.45,0)],[(-.1,.32),(-.05,0),(.35,.30)],[(1.5,0),(2.6,0)],[(2.2,-.3),(2.6,0),(2.2,.3)]): q=np.array(q); LINES.append(('w',.09,None,pos(t0_+g_*q[:,0],v0_+g_*q[:,1])))
GRAV=unary_union([ARM[k] for k in T.GRAVEL]).difference(ROAD.buffer(.1))
BARS=[pos(np.array(p)[:,0],np.array(p)[:,1]) for p in T.BAR]; ARROWS=[]; SARROWS=[]
# ---- the roads and drives that go on
_old=json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_side.json'))['roads']
def herm(A,a,Q,q,n): s=np.linspace(0,1,n+1)[:,None]; L=np.linalg.norm(Q-A); return (2*s**3-3*s**2+1)*A+(s**3-2*s**2+s)*a*L+(-2*s**3+3*s**2)*Q+(s**3-s**2)*q*L
SIDES=[]
for k,(name,cls,src,w,pts,grav) in T.GOES.items():
    c=pos(far(k)[:,0],far(k)[:,1]); d=c[1]-c[0]; w0=float(np.hypot(*d)); n=np.array([d[1],-d[0]])/w0; A=c.mean(0); s_=T.ARMS[k][0]; t_,v_=toY(np.array([A,A+n])); n=n if (v_[1]-v_[0])*s_>0 else -n
    if src is not None:
        rd=min((r for r in _old if abs(r['st']-src)<.6),key=lambda r:abs(r['st']-src)); p=np.array(rd['xz']).reshape(-1,2); y=np.array(rd['y']); k0=int(np.hypot(*(p-A).T).argmin()); j=[i for i in range(k0,len(p)) if np.hypot(*(p[i]-A))>13 and (p[i]-A)@n>0][0]; q=p[j:]; yq=y[j:]; name,cls=name or rd['name'],cls or rd['cls']
    else: q=dn(pts,4.); q=pos(q[:,0],q[:,1]); yq=None
    u=(q[1]-q[0])/np.linalg.norm(q[1]-q[0]); B=herm(A,n,q[0],u,max(3,int(round(np.linalg.norm(q[0]-A)/4))))[:-1]; X=np.vstack([B,q]); X[0]=A-n*.2; SIDES.append(dict(k=k,name=name,cls=cls,A=A,n=n,w0=w0,w=w,X=X,nB=len(B),yq=yq,grav=grav,st=float(_s[int(np.hypot(*(_T-A).T).argmin())])))
SIDEP=[LineString(q['X']).buffer(q['w']/2+.9,cap_style=2) for q in SIDES]; OPENR=unary_union([LineString([q['X'][0],q['X'][0]+(q['X'][1]-q['X'][0])/np.linalg.norm(q['X'][1]-q['X'][0])*1.6]).buffer(max(q['w0'],q['w'])/2+.02,cap_style=2) for q in SIDES])
CLEAR=unary_union([pg(p) for p in T.OPENG])
def cutbox(s,ahead,w=14): P=S.at(s); r=S.right(s); t=np.array([-r[1],r[0]])*(1 if ahead else -1); return Polygon([P-r*w,P+r*w,P+r*w+t*60,P-r*w+t*60])
FULL=big(FULL.difference(cutbox(S0,False)).difference(cutbox(S1,True))); PAVE=big(PAVE.difference(cutbox(S0,False)).difference(cutbox(S1,True)))
if __name__=='__main__':
    print('from',I0,I1,'lap stations %.1f %.1f, own frame %.1f %.1f, race line there %.2f %.2f m right of the yellow'%(S0,S1,T0,T1,V0,V1)); print('FULL %.0f m2, holes'%FULL.area,[round(Polygon(i).area,1) for i in FULL.interiors],'walk %.0f, over drives %.1f'%(WALKU.area,APRON.area),'roads on',len(SIDES),'lines',len(LINES))
    b=PAVE.bounds; xs=np.arange(b[0]-18,b[2]+18,1.); zs=np.arange(b[1]-18,b[3]+18,1.); X,Z=np.meshgrid(xs,zs,indexing='ij'); m=shapely.contains_xy(PAVE.buffer(16),X.ravel(),Z.ravel()); P=np.stack([X.ravel()[m],Z.ravel()[m]],1); np.save(MD+'pts.npy',P); json.dump([list(S.ll(x,z))[::-1] for x,z in P],open(MD+'pts.json','w')); print('lidar points',len(P))
