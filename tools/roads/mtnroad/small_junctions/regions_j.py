# (the junction at Gillespie Gap's start: the laid piece begins BEHIND the lap's first waypoint, the road behind the start is an arm of it) a town street with curbs, walks, drives and lots as clean regions in MAP coordinates, from readings in its own yellow-line frame. Used by ../mesh.py through MTN_REG=regions_main
import sys; sys.path.insert(0,__import__('os').path.dirname(__file__)); sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); sys.path.insert(0,__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/jn')
import os,importlib; T=importlib.import_module(os.environ['MTN_TRACE'])      # it sets the stage and the frame's range
from yframe import *
import shapely
from shapely.geometry import Polygon,LineString,Point,box
from shapely.ops import unary_union
from scipy.ndimage import gaussian_filter1d
TOWN=True; S=st; MD=W+T.MDIR; os.makedirs(MD,exist_ok=True); SH=np.zeros(2); M=lambda p: np.asarray(p,float); EASE=getattr(T,'EASE',30.); HW=3.2
from yframe import NE0; WPN=30 if NE0 else 0; WPA=np.column_stack([st.P[:,0],st.y,st.P[:,1]]); WPA=np.vstack([WPA[0]+(WPA[0]-WPA[1])*np.arange(30,0,-1)[:,None],WPA]) if NE0 else WPA; WPA=np.vstack([WPA,WPA[-1]+(WPA[-1]-WPA[-2])*np.arange(1,31)[:,None]]); BANKF=sidefile(ID,'bank') if ID.endswith('r') else __import__('os').environ.get('PSX_MTN_SANDBOX','')+'/Assets/PSXRacing/Art/'+ART[ID]+'/'+ID+'_bank.json'; NOEND0=NE0; I0,I1=T.I0,T.I1
_s=np.arange(4.*I0-90,4.*I1+90,.1); _T=S.at(_s); WS={i:float(_s[int(np.hypot(*(_T-WPA[i+WPN][[0,2]]).T).argmin())]) for i in range(I0-12,I1+13)}; S0,S1=WS[I0],WS[I1]; RS0=0. if NE0 else S0-14.
_wi=np.arange(I0-12,I1+13); _wt,_wv=toY(WPA[_wi+WPN][:,[0,2]]); tw=lambda i: float(_wt[i-I0+12]); vw=lambda i: float(_wv[i-I0+12]); T0,T1,V0,V1=tw(I0),tw(I1),vw(I0),vw(I1)
sm=lambda k: k*k*(3-2*k)
def ends_(t): return (np.zeros(np.shape(t)) if NOEND0 else np.clip(1-(t-T0)/EASE,0,1)),np.clip(1-(T1-t)/EASE,0,1)
def shift(t):      # at the two ends the whole cross-section lies on the lap's own line and moves over to the photo's place within EASE metres
    t=np.asarray(t,float); a,b=ends_(t); return np.interp(t,_wt,_wv)*np.maximum(sm(a),sm(b))
NECK=25.
def neck_(t): t=np.asarray(t,float); return (np.zeros(t.shape) if NOEND0 else sm(np.clip(1-(t-T0)/NECK,0,1))),sm(np.clip(1-(T1-t)/NECK,0,1))
def pos(t,v):      # a place in the street's frame -> map metres; at the very ends square to the lap's own rings
    t=np.asarray(t,float); v=np.broadcast_to(np.asarray(v,float),t.shape)
    if t.size and ((t<OFF/2).all()): return np.stack([t,v],1)      # map metres already
    c=shift(t); P=Yf(t,v+c)
    for tE,i in (((T1,I1),) if NOEND0 else ((T0,I0),(T1,I1))):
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
def pg(P): P=np.array(P,float); P=dn(np.vstack([P,P[:1]]))[:-1]; q=Polygon(pos(P[:,0],P[:,1])); return q if q.is_valid else q.buffer(0)
def big(g): return max(getattr(g,'geoms',[g]),key=lambda q:q.area)
from refine_main import refine,kinks
SNAP={}      # the white edge lines on the photo's own paint: the reading by eye is a hand to a foot off (12-29: 0.25 m in the middle)
def snap(n,a,b,da):
    if (n,a,b) in SNAP: t,f,ok,off=SNAP[(n,a,b)]; return (t,f) if ok>.35 else None
    K=np.array(getattr(T,n),float); q=np.arange(a,b+.01,5.); q=np.unique(np.r_[q,b]); kn=np.c_[q,np.interp(q,K[:,0],K[:,1])]
    if b-a<12: return None
    t,f,ok,off=refine(kn,R=.55 if b<6950 else .75 if a==7485 else .40); SNAP[(n,a,b)]=(t,f,ok,off); print('   line %s %d to %d m: found on %.0f %% of its length, moved %.2f m in the middle, %.2f most'%(n,a,b,ok*100,np.median(off),off.max())); kinks(t,f,'%s %d'%(n,a)); return (t,f) if ok>.35 else None
for n,a,b,da in T.WHITE: snap(n,a,b,da)
for K_,n_,s_ in (('PR','ER',1),('CL','EL',-1)):      # the pavement reaches a hand past its white line: where the edge was read nearer than that, the edge gives way (the line is measured, the edge read by eye)
    k=np.array(getattr(T,K_),float); q=np.arange(k[0,0],k[-1,0]+.5,1.); q[-1]=k[-1,0]; v=np.interp(q,*k.T); w=v.copy()
    for (n,a,b),(t,f,ok,off) in SNAP.items():
        if n==n_ and ok>.35: m=(q>=a-1)&(q<=b+1); w[m]=s_*np.maximum(s_*v[m],s_*np.interp(q[m],t,f)+.18)
    print('   %s moved out for its line on %.0f m, %.2f m most'%(K_,(np.abs(w-v)>.01).sum(),np.abs(w-v).max())); setattr(T,K_,[tuple(x) for x in np.c_[q,w]])
tt=np.arange(math.ceil(T0*2)/2+.25,T1-.2,1.); tt=np.concatenate([[T0],tt,[T1]])
_in=np.interp(tt,*np.array(T.INSET,float).T) if hasattr(T,'INSET') else 0.; ROAD=Polygon(np.vstack([pos(tt,edge('CL',tt)+_in),pos(tt,edge('PR',tt)-_in)[::-1]])).buffer(0)
ARM={k:pg(p) for k,(s,p) in T.ARMS.items()}
def endbox(s,back,on,w=10): P=S.at(s); r=S.right(s); t=np.array([-r[1],r[0]]); return Polygon([P-r*w-t*back,P+r*w-t*back,P+r*w+t*on,P-r*w+t*on])
_tr=getattr(T,'TRIM',(16.,14.)); _eb=unary_union(([] if NE0 else [endbox(S0,24,_tr[0])])+[endbox(S1,_tr[1],24)]); ARM={k:a.difference(_eb) for k,a in ARM.items()}      # at the two ends the race road alone, as narrow as the lap's own ring
FULL=unary_union([ROAD]+[a.buffer(.02) for a in ARM.values()]).buffer(.15,join_style=2).buffer(-.3,join_style=2).buffer(.15,join_style=2); FULL=big(FULL); FULL=Polygon(FULL.exterior,[i for i in FULL.interiors if Polygon(i).area>4])
ISLP=[pg(p) for p in getattr(T,'ISLANDS',[])]; ISLU=unary_union(ISLP) if ISLP else Polygon(); GR=ISLU.difference(unary_union([pg(p).buffer(.1) for p in getattr(T,'STONE',[])])) if getattr(T,'STONE',[]) else ISLU; PAVE=FULL.difference(ISLU) if ISLP else FULL
# ---- where the paving goes on (a side road or a drive of its own starts there), where it ends, where it has no curb
def far(k):      # the two corners of an opening's outer end
    if k in T.FAR: return np.array(T.FAR[k],float)
    p=np.array(T.ARMS[k][1],float); m=np.nonzero(np.abs(p[:,1])>=np.abs(p[:,1]).max()-.35)[0]; return p[[m[0],m[-1]]]
END=[(k,pos(far(k)[:,0],far(k)[:,1])) for k in T.GOES]+([] if NOEND0 else [('end0',pos(np.array([T0,T0]),np.array([-6.,6.])))])+[('end1',pos(np.array([T1,T1]),np.array([-6.,6.])))]
GO_=unary_union([LineString(p).buffer(.5) for k,p in END]); NC=unary_union([pg([(a,v0),(b,v0),(b,v1),(a,v1)]) for a,b,v0,v1 in T.NOCURB]); HAS=unary_union([pg([(a,v0),(b,v0),(b,v1),(a,v1)]) for a,b,v0,v1 in getattr(T,'CURBED',[])]) if getattr(T,'CURBED',[]) else Polygon()
HAS=unary_union([HAS]+[LineString(pos(np.array(p,float)[:,0],np.array(p,float)[:,1])).buffer(.55) for p in getattr(T,'CURBL',[])]).difference(ROAD.buffer(-1.)) if getattr(T,"CURBL",[]) else HAS; NC=NC.difference(HAS); OPEN=unary_union([NC,GO_]); NOROAD=NC.difference(GO_)
# ---- walks: between curb and back of walk; round the corners into the streets; the strips that run on over the drives
def strip_(A,B,a,b): t=np.arange(a,b+.5,1.); t[-1]=b; ea=line(A); eb=line(B); return Polygon(np.vstack([pos(t,np.interp(t,*ea)),pos(t,np.interp(t,*eb))[::-1]])).buffer(0)
_wl=[strip_(T.CL,T.WL,a,b) for a,b in T.WALKL]; _wr=[strip_(T.PR,K,K[0][0],K[-1][0]) for K in T.WALKR]
_wa=[LineString(pos(dn(p)[:,0],dn(p)[:,1])).buffer(w,cap_style=2) for p,w in T.WALKC]
WALKU=unary_union(_wl+_wr+_wa).buffer(.05).buffer(-.05); APRON=unary_union([strip_(T.CL,T.WL,a-1,b+1) for a,b in T.OVER]+[strip_(T.PR,[(a-9,5.9),(b+9,5.9)],a-1,b+1) for a,b in T.OVERR]).intersection(PAVE.buffer(-.5)).difference(ROAD.buffer(.02)) if T.OVER else Polygon()
# ---- paint
def vline(K,a,b,dv=0.): t=np.arange(a,b+.5,1.); t[-1]=b; e=line(K); return pos(t,np.interp(t,*e)+dv)
LINES=[]
YK=np.array([(6800,0),(6808,-.3),(6814,-.4),(6822,-.25),(6828,0),(6834,.5),(6840,.95),(6846.5,1.22),(6849,.6),(6854,0),(6860,-.36),(6865,-.36),(6874,-.1),(6880,0)],float)      # the yellow pair leaves the street's own line at the junction (yel.py; read where it ends)
YK=np.array(T.YV,float)
def yv(t): t=np.asarray(t,float); return np.interp(t,YK[:,0],YK[:,1])
for a,b in T.YEL:
    t=np.arange(a,b+.5,1.); t[-1]=b
    for o in(-.10,.10): LINES.append(('y',.10,None,pos(t,yv(t)+o)))
def wv(K,s,t): e=line(K); v=np.interp(t,*e); a,b=neck_(t); v=v+(s*3.03-v)*a; return v+(s*3.03-v)*b
for n,a,b,da in T.WHITE:
    t=np.arange(a,b+.5,1.); t[-1]=b; r=snap(n,a,b,da); s_=-1 if n=='EL' else 1
    if r is None: v=wv(getattr(T,n),s_,t); v=s_*np.minimum(s_*v,s_*np.interp(t,*np.array(getattr(T,'PR' if s_>0 else 'CL'),float).T)-.18)
    else: v=np.interp(t,*r); n0,n1=neck_(t); v=v+(s_*3.03-v)*n0; v=v+(s_*3.03-v)*n1
    LINES.append(('w',.12,da,pos(t,v)))
for c,w,da,p in T.MORE: p=dn(p,1.); LINES.append((c,w,da,pos(p[:,0],p[:,1])))
for p in T.CROSS: p=dn(p); LINES.append(('w',.25,None,pos(p[:,0],p[:,1])))
for a,b,K0,K1,step in T.LADDER:
    for K in (K0,K1): LINES.append(('w',.10,None,pos(*(lambda t: (t,np.full(len(t),K)))(np.linspace(a,b,max(2,int(b-a)))))))
    for x in np.arange(a+.3,b,step): LINES.append(('w',.10,None,pos(np.array([x,x+.5]),np.array([K0,K1]))))
def sign_(kind):      # as the state's drawings have them, seen by the driver who comes to it: x across, z along; a bicycle 3.3 ft wide and 6 ft long, for a shared lane two arrow heads before it
    ring=lambda c: [(c+.20*math.cos(a),.36+.36*math.sin(a)) for a in np.linspace(0,2*math.pi,13)]
    q=[ring(-.29),ring(.29),[(-.29,.36),(-.13,1.02)],[(-.29,.36),(-.02,.40)],[(-.02,.40),(-.17,1.22)],[(-.02,.40),(.19,1.08)],[(-.13,1.02),(.17,1.02)],[(.29,.36),(.17,1.30)],[(.17,1.30),(.33,1.42)],[(-.28,1.25),(-.06,1.25)]]
    return q+([[(-.48,z),(0,z+.42),(.48,z)] for z in(1.85,2.35)] if kind=='shared' else [])
for t0_,v0_,g_ in T.BIKES:      # stroke by stroke: a ribbon rounds every corner under 3 ft away (12-29: the owner's coordinator saw a plus sign on the lane)
    for q in sign_('shared' if g_>0 else 'bike'):
        q=np.array(q,float); q[:,1]-=(1.4 if g_>0 else .8)
        for a_,b_ in zip(q[:-1],q[1:]): e_=(b_-a_)/np.hypot(*(b_-a_))*.03; LINES.append(('w',.10 if len(q)<4 else .08,None,pos(t0_+g_*np.array([a_[1]-e_[1],b_[1]+e_[1]]),v0_+g_*np.array([a_[0]-e_[0],b_[0]+e_[0]]))))
GRAV=unary_union([ARM[k] for k in T.GRAVEL]).difference(ROAD.buffer(.1))
BARS=[pos(np.array(p)[:,0],np.array(p)[:,1]) for p in T.BAR]; ARROWS=[]; SARROWS=[]
# ---- the roads and drives that go on
_old=json.load(open(sidefile(ID,'side')))['roads']
_old+=[dict(r,st=r['st2'],st2=r['st'],side=r['side2'] or r['side'],side2=r['side'],xz=[c for p in np.array(r['xz']).reshape(-1,2)[::-1].tolist() for c in p],y=r['y'][::-1],turned=1) for r in _old if r.get('st2',-1)>=0]      # a road that comes back to the lap can be left from either end
def herm(A,a,Q,q,n): s=np.linspace(0,1,n+1)[:,None]; L=np.linalg.norm(Q-A); return (2*s**3-3*s**2+1)*A+(s**3-2*s**2+s)*a*L+(-2*s**3+3*s**2)*Q+(s**3-s**2)*q*L
SIDES=[]
for k,(name,cls,src,w,pts,grav) in T.GOES.items():
    c=pos(far(k)[:,0],far(k)[:,1]); d=c[1]-c[0]; w0=float(np.hypot(*d)); n=np.array([d[1],-d[0]])/w0; A=c.mean(0); s_=T.ARMS[k][0]; n=-n if FULL.contains(Point(A+n*1.2)) else n
    if src is not None:
        rd=min((r for r in _old if abs(r['st']-src)<.6 and r['side']*T.ARMS[k][0]>0),key=lambda r:abs(r['st']-src)); p=np.array(rd['xz']).reshape(-1,2); y=np.array(rd['y']); k0=int(np.hypot(*(p-A).T).argmin()); j=[i for i in range(k0,len(p)) if np.hypot(*(p[i]-A))>13 and (p[i]-A)@n>0][0]; q=p[j:]; yq=y[j:]; name,cls=name or rd['name'],cls or rd['cls']
    elif isinstance(pts,str):      # on along the old side road of that station, from 13 m past the cut
        rd=min(_old,key=lambda r:abs(r['st']-float(pts))); p=np.array(rd['xz']).reshape(-1,2); y=np.array(rd['y']); k0=int(np.hypot(*(p-A).T).argmin()); j=[i for i in range(k0,len(p)) if np.hypot(*(p[i]-A))>13 and (p[i]-A)@n>0][0]; q=p[j:]; yq=y[j:]
    else: q=dn(pts,4.); q=pos(q[:,0],q[:,1]); yq=None
    u=(q[1]-q[0])/np.linalg.norm(q[1]-q[0]); B=herm(A,n,q[0],u,max(3,int(round(np.linalg.norm(q[0]-A)/4))))[:-1]; X=np.vstack([B,q]); X[0]=A-n*.2; SIDES.append(dict(rd=rd if yq is not None else None,k=k,name=name,cls=cls,A=A,n=n,w0=w0,w=w,X=X,nB=len(B),yq=yq,grav=grav,st=float(_s[int(np.hypot(*(_T-A).T).argmin())])))
for k,(name,cls,w,pts,grav) in getattr(T,'MOREROADS',{}).items():      # a road that begins at no mouth of this piece: behind a bridge over the race road (T.OVERS)
    X=dn(pts,4.); X=pos(X[:,0],X[:,1]); n=(X[1]-X[0])/np.linalg.norm(X[1]-X[0]); SIDES.append(dict(rd=None,k=k,name=name,cls=cls,A=X[0]+n*.2,n=n,w0=w,w=w,X=X,nB=1,yq=None,grav=grav,st=float(_s[int(np.hypot(*(_T-X[0]).T).argmin())]),free=1))
SIDEP=[LineString(q['X']).buffer(q['w']/2+.9,cap_style=2) for q in SIDES]; OPENR=unary_union([LineString([q['X'][0],q['X'][0]+(q['X'][1]-q['X'][0])/np.linalg.norm(q['X'][1]-q['X'][0])*1.6]).buffer(max(q['w0'],q['w'])/2+.02,cap_style=2) for q in SIDES])
CLEAR=unary_union([pg(p) for p in T.OPENG])
def cutbox(s,ahead,w=14): P=S.at(s); r=S.right(s); t=np.array([-r[1],r[0]])*(1 if ahead else -1); return Polygon([P-r*w,P+r*w,P+r*w+t*24,P-r*w+t*24])
_c=cutbox(S1,True) if NOEND0 else cutbox(S1,True).union(cutbox(S0,False)); FULL=big(FULL.difference(_c)); PAVE=big(PAVE.difference(_c))
if not NOEND0:
    _p=S.at(S0); _r=S.right(S0); _t=np.array([-_r[1],_r[0]]); _w=Polygon([_p-_r*1.6+_t*.05,_p-_r*1.6,_p-_t*.02,_p+_r*1.6,_p+_r*1.6+_t*.05]).buffer(0); FULL=big(FULL.union(_w)); PAVE=big(PAVE.union(_w))
_as=PAVE.difference(GRAV).buffer(.02); _nl=[]      # paint ends where the laid asphalt ends (a line traced on past the end of a side road lay on the land)
for _c0,_w0,_da,_p0 in LINES:
    _g0=LineString(np.asarray(_p0)) if len(_p0)>1 else None
    if _g0 is None or _g0.difference(_as).length<=.15: _nl.append((_c0,_w0,_da,_p0)); continue
    _i0=_g0.intersection(_as); _nl+=[(_c0,_w0,_da,np.array(q.coords)) for q in getattr(_i0,'geoms',[_i0]) if q.geom_type=='LineString' and q.length>.3]
LINES[:]=_nl
if __name__=='__main__':
    _as=PAVE.difference(GRAV).buffer(.02); _o=[(LineString(np.asarray(l[3])).difference(_as).length,l) for l in LINES if len(l[3])>1]; _o=[(d,l) for d,l in _o if d>.3]; print('FAIL' if sum(d for d,_ in _o)>1. else 'ok  ','paint beside the asphalt: %.1f m'%sum(d for d,_ in _o),[(round(d,1),l[0],[round(float(x),1) for x in np.asarray(l[3])[0]]) for d,l in _o][:6])
    print('from',I0,I1,'lap stations %.1f %.1f, own frame %.1f %.1f, race line there %.2f %.2f m right of the yellow'%(S0,S1,T0,T1,V0,V1)); print('FULL %.0f m2, holes'%FULL.area,[round(Polygon(i).area,1) for i in FULL.interiors],'walk %.0f, over drives %.1f'%(WALKU.area,APRON.area),'roads on',len(SIDES),'lines',len(LINES))
    b=PAVE.bounds; xs=np.arange(b[0]-18,b[2]+18,1.); zs=np.arange(b[1]-18,b[3]+18,1.); X,Z=np.meshgrid(xs,zs,indexing='ij'); m=shapely.contains_xy(PAVE.buffer(16),X.ravel(),Z.ravel()); P=np.stack([X.ravel()[m],Z.ravel()[m]],1); np.save(MD+'pts.npy',P); json.dump([list(S.ll(x,z))[::-1] for x,z in P],open(MD+'pts.json','w')); print('lidar points',len(P))
