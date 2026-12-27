# mesh.py's parts -> brock_wide.json (Art/BlowingRock), with the tables the builder and the race need
import sys
from mesh import *
from lanes import hits
from hw import _Q,_r,_ss
from trace_brock import _fh,_fr
_HT=cKDTree(_Q)
SP=4.0   # waypoint spacing
from ends import I0,I1,WS,game
F0,F1=I0*4.,I1*4.     # the lap's own ring is left out between these
def near_s(P): d,i=TR.query(P); return rs[i]
# ---- pieces of ~230 m, one list of vertices per material
chunks={}
CL=230.
PW=8.; 
def frames(P,t):
    c=P[t].mean(1); q=uv(c); s=near_s(c); hq=toHfast(c)
    f=np.zeros(len(t),int); f[(s>=8412)]=1; f[(q[:,1]<-22.3)&(q[:,0]<-190)]=2; f[(hq[:,0]>28)&(np.abs(hq[:,1])<40)&(s>9385)]=3; return f

def toHfast(P): d,i=_HT.query(P); dd=np.asarray(P)-_Q[i]; t=np.stack([-_r[i][:,1],_r[i][:,0]],1); return np.stack([_ss[i]+(dd*t).sum(1),(dd*_r[i]).sum(1)],1)
_HT=cKDTree(_Q); ss1=np.arange(8300,9480,1.); SQ,Sr=ST.frame(S,ss1); _ST=cKDTree(SQ)
def toS(P): d,i=_ST.query(P); dd=np.asarray(P)-SQ[i]; t=np.stack([-Sr[i][:,1],Sr[i][:,0]],1); return np.stack([ss1[i]+(dd*t).sum(1),(dd*Sr[i]).sum(1)],1)
v0S=float(uv(S.at(8412.))[1]); u0S=float(uv(S.at(8412.))[0])-8412.; west=np.array(xz(np.array([[-240,-84.],[-222.,-44.]])))
wd=west[1]-west[0]; wd/=np.linalg.norm(wd)
def road_uv(P,f):
    if f==0: q=uv(P); return np.stack([q[:,1],q[:,0]],1)
    if f==1: q=toS(P); return np.stack([q[:,1]+v0S,q[:,0]+u0S],1)
    if f==2: d=P-west[0]; return np.stack([d@np.array([wd[1],-wd[0]]),d@wd],1)
    q=toHfast(P); return np.stack([q[:,1],q[:,0]],1)
def push(name,P,y,t,u):
    c=near_s(P[t].mean(1)) if len(t) else np.zeros(0)
    k=np.floor((c-7740)/CL).astype(int)
    for kk in np.unique(k):
        tt=t[k==kk]; ui,inv=np.unique(tt.ravel(),return_inverse=True); C=chunks.setdefault((int(kk),name),[0,[],[],[],[]])
        C[3].append(inv.reshape(-1,3)+C[0]); C[1].append(np.column_stack([P[ui,0],y[ui],P[ui,1]])); C[2].append(u[ui][:,:2]); C[4].append(u[ui][:,2] if u.shape[1]>2 else np.zeros(len(ui))); C[0]+=len(ui)
for name,L in parts.items():
    for P,y,t,u in L:
        if len(t)==0: continue
        if name in('asphalt','gutter','walk','concrete','curb','curbface'):
            f=frames(P,t)
            for ff in np.unique(f): push(name,P,y,t[f==ff],road_uv(P,ff))
        elif u is not None: push(name,P,y,t,u)
        else: push(name,P,y,t,P.copy())
J={'from':F0,'to':F1,'cl':CL,'parts':[]}
for (k,name),C in sorted(chunks.items()):
    v=np.vstack(C[1]); u=np.vstack(C[2]); t=np.vstack(C[3]); J['parts'].append({'k':k,'m':name,'w':[round(float(x),2) for x in np.concatenate(C[4])] if name in('verge','floor') else [],'v':[round(float(x),3) for x in v.ravel()],'u':[round(float(x),3) for x in u.ravel()],'t':[int(x) for x in t.ravel()]})
print('parts',len(J['parts']),'vertices',sum(len(p['v'])//3 for p in J['parts']),'triangles',sum(len(p['t'])//3 for p in J['parts']),{n:sum(len(p['t'])//3 for p in J['parts'] if p['m']==n) for n in parts})
# rim of the verge: how much of a vertex's height is the built land's (1 at the outer rim)
# ---- the field for the builder: every 2 m within 46 m of the road: distance to its paved and raised outline (- inside), height of the road there, height of the ground there
HARD=unary_union([FULL,W2]+[Polygon(M(p)).buffer(0) for p in ()]).buffer(0.6).buffer(-0.6)
hl=unary_union([PG(np.vstack([HARD_L,V((98,-10),(-188,-10))])),PG(np.vstack([HARD_R,V((106,0),(-258,0))]))]); HARD=unary_union([HARD,hl]).buffer(0.05).buffer(-0.05)
b=HARD.buffer(46).bounds; gx=np.arange(math.floor(b[0]/2),math.ceil(b[2]/2)+1); gz=np.arange(math.floor(b[1]/2),math.ceil(b[3]/2)+1); X,Z=np.meshgrid(gx*2.,gz*2.,indexing='ij'); N=np.stack([X.ravel(),Z.ravel()],1); GI=np.stack(np.meshgrid(gx,gz,indexing='ij'),-1).reshape(-1,2)
m=shapely.contains_xy(HARD.buffer(46),N[:,0],N[:,1]); 
for s_,sg in ((S0,-1),(S1,1)):
    C_=S.at(s_); r_=S.right(s_); t_=np.array([-r_[1],r_[0]])*sg; pt_=shapely.points(N); m&=~(((N-C_)@t_>0.01)&(shapely.distance(LineString([C_-r_*3.3,C_+r_*3.3]),pt_)<=shapely.distance(FULL,pt_)+0.1))   # past an end the lap's own ground
N=N[m]; GI=GI[m]; pt=shapely.points(N); sd=shapely.distance(HARD.boundary,pt); ins=shapely.contains_xy(HARD,N[:,0],N[:,1]); sd=np.where(ins,-sd,sd)
d,ye=near_edge(N); inP=shapely.contains_xy(PAVE,N[:,0],N[:,1]); Y=np.where(inP,surf(N),ye); VP=np.vstack([p for p,y in YV['v']]+[CP]); VY=np.concatenate([y for p,y in YV['v']]+[cy]); Tv=cKDTree(VP); dv,iv=Tv.query(N,k=4); w=1/(dv+0.05)**2; w/=w.sum(1,keepdims=True); Gd=np.where(dv[:,0]<2.0,(VY[iv]*w).sum(1),lidar(N,2.0)+land_off(N))
J['gx']=[int(x) for x in GI[:,0]]; J['gz']=[int(x) for x in GI[:,1]]; J['sd']=[round(float(x),2) for x in sd]; J['ry']=[round(float(x)-LIFT,2) for x in Y]; J['gy']=[round(float(x),2) for x in Gd]; J['band']=BAND
print('field nodes',len(N))
# ---- the race's tables, one value a waypoint from i0
i0,i1=I0,I1; st=np.array([WS[i] for i in range(i0,i1+1)])
from scipy.interpolate import PchipInterpolator as PI
NARROW=unary_union([PG(p) for p in (MAIN,CORNER,RAMP,SPLIT_END,ARMS['highway on'])]).difference(ISLU)
def half(s):
    v=hits(NARROW,s,24); neg=[x for x in v if x<=0]; pos=[x for x in v if x>0]; return (-max(neg) if neg else 3.2),(min(pos) if pos else 3.2)
HL=np.array([half(s) for s in st]); HL=np.clip(HL,3.0,12.)
def ease(a,g):  # never opens faster than g metres a waypoint, never narrower than traced
    a=a.copy()
    for k in range(1,len(a)): a[k]=min(a[k],a[k-1]+g)
    for k in range(len(a)-2,-1,-1): a[k]=min(a[k],a[k+1]+g)
    return a
HL[:,0]=ease(HL[:,0],0.8); HL[:,1]=ease(HL[:,1],0.8)
FL=[(7748,1.6),(7790,1.6),(7812,1.2),(7840,-0.3),(7856,-0.15),(7880,-0.8),(7896,-0.5),(7920,0.3),(7950,1.5),(7970,1.9),(8160,2.1),(8200,2.4),(8240,2.7),(8320,2.8),(8360,3.8),(8400,5.2),(8440,5.4),(8480,6.1),(8520,7.0),(8560,6.6),(8600,6.1),(8640,5.9),(8720,6.0),(8760,6.2),(8800,6.6),(8840,6.6),(8880,4.8),(8920,2.6),(8960,2.2),(9120,2.3),(9280,2.1),(9320,2.0),(9350,4.6),(9370,5.6),(9385,4.6),(9395,2.8),(9405,1.6),(9422,1.6)]
BK=[(7748,-1.6),(7784,-1.6),(7792,-1.8),(7800,-2.5),(7808,-3.4),(7816,-4.2),(7824,-4.9),(7832,-5.5),(7840,-5.9),(7856,-5.1),(7872,-5.8),(7888,-6.4),(7896,-6.8),(7904,-9),(7912,-13.2),(7920,-17),(7932,-18.6),(7944,-19),(7960,-18.9),(8000,-18.1),(8030,-15.6),(8060,-14.3),(8120,-14.3),(8200,-13.8),(8240,-13.7),(8280,-13.1),(8320,-12.3),(8360,-9.1),(8400,-6.5),(8440,-6.1),(8480,-5.5),(8520,-4.8),(8560,-5.1),(8600,-5.5),(8640,-5.7),(8720,-6.2),(8800,-5.8),(8840,-5.7),(8880,-9),(8920,-13),(8960,-16.8),(9000,-18.4),(9040,-20.1),(9080,-21.9),(9120,-25.4),(9160,-29.2),(9200,-30.6),(9280,-30.9),(9320,-30.4),(9360,-28.6),(9384,-27),(9400,-14),(9414,-3.2),(9422,-1.6)]
OF=[(7748,1.6),(7790,1.6),(7830,0.4),(7900,0),(8330,0.4),(8360,2.0),(8400,3.4),(8440,3.5),(8480,4.0),(8520,5.0),(8600,4.2),(8720,4.0),(8800,4.5),(8840,4.7),(8880,2.6),(8920,0.8),(8960,0.2),(9320,0.3),(9355,1.8),(9384,2.4),(9400,1.4),(9422,1.6)]
kn=lambda K: PI(*np.array(K,float).T)(np.clip(st,K[0][0],K[-1][0]))
fl,bk,of=kn(FL),kn(BK),kn(OF)
# a lane keeps a metre and a bit inside the traced pavement it runs on
J['i0']=int(i0); J['half0']=1.6
for k,a in (('wl',HL[:,0]),('wr',HL[:,1]),('lf',fl-1.6),('lb',bk+1.6),('own',of-1.6)): J[k]=[round(float(x),2) for x in a]
J['noBack']=[round(game(9384.),1),F1]; J['divided']=[round(game(7950.),1),F1]
J['drop']=[7926.7,7936.,8142.5,8890.8,9408.,9430.6,9875.9]; J['trim']=[7954.5,8274.5,8394.7,8418.4,8464.4]
def lidarx(q):   # the lidar at these very points and round them (the cache only, no request), the middle of nine
    import subprocess
    o=np.array([(a,b) for a in(-1.5,0,1.5) for b in(-1.5,0,1.5)]); X=(q[:,None]+o[None]).reshape(-1,2)-0; lo,la=S.ll(X[:,0],X[:,1]); a,b=W+'mesh/rq.json',W+'mesh/rh.json'
    json.dump([[round(x,8),round(y,8)] for x,y in zip(la,lo)],open(a,'w')); r=subprocess.run(['node',os.path.join(os.path.dirname(__file__),'lidar.mjs'),a,b],capture_output=True,text=True); assert r.returncode==0,r.stderr[-300:]
    h=np.array(json.load(open(b)),float).reshape(-1,9)-S.j['baseM']; assert np.isfinite(h).all() and np.abs(h).max()<600; return np.median(h,1)
def road_rec(name,cls,A,a,w0,w,src=None,pts=None,centre=0,edge=0,oneway=0,ln=None):
    # A: middle of the open end, a: the way out; joined to the stage's own line of that road by a smooth curve, or along pts
    A=np.asarray(A,float); a=np.asarray(a,float); a/=np.linalg.norm(a); rd=None
    if src is not None:
        rd=json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_side.json'))['roads'][src]; p=np.array(rd['xz']).reshape(-1,2); y=np.array(rd['y']); k0=int(np.argmin(np.hypot(*(p-A).T))); k=[i for i in range(k0,len(p)) if np.hypot(*(p[i]-A))>13][0]; q=p[k:]; yq=y[k:]
    else: q=np.asarray(pts,float); yq=lidarx(q)+land_off(q)-0.132; k=0
    t=(q[1]-q[0])/np.linalg.norm(q[1]-q[0]); L=np.linalg.norm(q[0]-A); n=max(3,int(round(L/4))); s=np.linspace(0,1,n+1)[:-1][:,None]
    B=(2*s**3-3*s**2+1)*A+(s**3-2*s**2+s)*a*L+(-2*s**3+3*s**2)*q[0]+(s**3-s**2)*t*L; yA=float(surf(A[None])[0])-0.132; yb=yA+(yq[0]-yA)*(3*s[:,0]**2-2*s[:,0]**3)
    X=np.vstack([B,q]); Yy=np.concatenate([yb,yq]); X[0]=A-a*0.2
    return dict(st=float(near_s(A[None])[0]),side=1,angle=90.,cls=cls,name=name or '',ref='',w=float(w),w0=float(w0),gravel=0,centre=centre,edge=edge,stop=0,through=0,oneway=oneway,st2=-1.,side2=0,cont=3,lenM=float(np.hypot(*np.diff(X,axis=0).T).sum()),meet=0,bridges=[],xz=[round(float(x),2) for x in X.ravel()],y=[round(float(v),3) for v in Yy])
def openend(P,inside):   # two corners of an open end, a point on the road side of it
    P=M(P); d=P[1]-P[0]; w=np.linalg.norm(d); n=np.array([d[1],-d[0]])/w; c=P.mean(0); n=n if (c-M(inside)[0])@n>0 else -n; return c,n,w
SR=[]
c,n,w=openend(V((-148,27.4),(-148,21.4)),V((-160,23))); SR.append(road_rec('West View Drive','residential',c,n,w,5.2,32))
c,n,w=openend(V((93.2,34.4),(98.6,40.2)),V((105,28))); SR.append(road_rec('Possum Hollow Road','tertiary',c,n,w,6.6,34,centre=1))
c,n,w=openend(V((241,-27),(248.5,-27)),V((246,-20))); SR.append(road_rec('','service',c,n,w,4.2,35))
c,n,w=openend(V((263.6,-26),(268.6,-27)),V((266,-20))); SR.append(road_rec('','service',c,n,w,4.0,36))
c,n,w=openend(Sf((8463,16),(8471.5,18)),Sf((8466,11))); SR.append(road_rec('','service',c,n,w,4.0,37))
c,n,w=openend(V((104.9,-62),(123.4,-62)),V((116,-50))); SR.append(road_rec('','service',c,n,w,12.,pts=M(V((111.5,-74),(107.5,-88),(101.5,-101),(93,-113),(82,-123),(70,-131),(57,-137),(44,-142))),centre=1))
c,n,w=openend(V((-405.8,34),(-394,34)),V((-400,20))); SR.append(road_rec('','service',c,n,w,8.,pts=M(V((-399.5,46),(-398.5,58),(-396.5,70),(-393,82),(-388,94),(-382,105))),centre=1))
c,n,w=openend(Sf((8922,14),(8929.2,14)),Sf((8925.6,8))); g_=road_rec('','service',c,n,w,5.2,pts=M(Sf((8924.6,22),(8922.4,29),(8920,35.5),(8917.6,42),(8914.6,50)))); _y9=g_['y']; g_['y']=[round(float(v),3) for v in np.interp(np.arange(len(_y9)),[0,len(_y9)-1],[_y9[0],_y9[-1]])]; print('drive 8925: heights',_y9,'->',g_['y']); SR.append(g_)
c,n,w=openend(Sf((9073.4,12.2),(9080.6,16.4)),Sf((9081,8))); SR.append(road_rec('','service',c,n,w,4.0,pts=M(Sf((9066,18.5),(9056,21.5),(9047,25.5),(9042,32)))))
c,n,w=openend(Sf((8942.6,-25.0),(8947.4,-26.6)),Sf((8947,-19))); g_=road_rec('','service',c,n,w,3.6,pts=M(Sf((8940.4,-36.6),(8937.2,-44),(8933.4,-51),(8928,-57)))); g_['gravel']=1; SR.append(g_)
c,n,w=openend(Gf((10.1,-55),(15.3,-55)),Gf((12.7,-45))); SR.append(road_rec('','service',c,n,w,5.0,pts=M(Gf((12.6,-62),(13.5,-69),(16,-76),(20.5,-82),(27,-87),(35,-90.6),(44,-92.6),(52,-93)))))
# Flat Top Road leaves the lap at 9,876 m as before and now ends in its own mouth on the southbound half
_f=dict(json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_side.json'))['roads'][43]); assert _f['name']=='Flat Top Road'
_p=np.array(_f['xz']).reshape(-1,2); _y=np.array(_f['y']); _E=M(Ff((13.85,-57)))[0]; _t=_fh*0-_fr*0+(M(Ff((13.85,-56)))[0]-_E); _t/=np.linalg.norm(_t); _k=[i for i in range(len(_p)) if np.hypot(*(_p[i]-_E))<22][0]; _q=_p[:_k]; _u=(_q[-1]-_q[-2])/np.linalg.norm(_q[-1]-_q[-2]); _L=np.linalg.norm(_E-_q[-1]); _n=max(3,int(round(_L/4))); _s=np.linspace(0,1,_n+1)[1:][:,None]
_B=(2*_s**3-3*_s**2+1)*_q[-1]+(_s**3-2*_s**2+_s)*_u*_L+(-2*_s**3+3*_s**2)*(_E+_t*0.25)+(_s**3-_s**2)*_t*_L; _ye=float(surf(_E[None])[0])-0.132; _yb=_y[_k-1]+(_ye-_y[_k-1])*(3*_s[:,0]**2-2*_s[:,0]**3)
_X=np.vstack([_q,_B]); _f['xz']=[round(float(x),2) for x in _X.ravel()]; _f['y']=[round(float(v),3) for v in np.concatenate([_y[:_k],_yb])]; _f['lenM']=float(np.hypot(*np.diff(_X,axis=0).T).sum()); SR.append({k:v for k,v in _f.items() if k in SR[0]}); print('Flat Top Road: cut at',_k,'of',len(_p),'end height',round(_ye,2),'was',round(float(_y[-1]),2))
J['roads']=SR; J['drop']+=J['trim']; J['trim']=[]
MAP=[Sl([(8900,-10.0),(8960,-14.6),(9010,-17.6),(9070,-19.8),(9130,-24.9),(9185,-28.6),(9300,-29.4),(9360,-26.8),(9378,-26.6)],16),cat(H((8,-29.3)),Hl([(20,-27.5),(60,-22.9),(100,-20.2),(156,-16.6)],16)),V((-206,-6),(-258,-7),(-320,-7),(-380,-6.5),(-440,-5),(-500,-1.5)),cat(Sf((9392,-4.6),(9403,-18)),Hl([(33,-2.0),(60,-0.7),(100,-0.2),(156,-1.3)],16))]
J['map']=[{'p':[round(float(x),1) for x in M(p).ravel()]} for p in MAP]
def flat(p): return [round(float(x),2) for x in np.asarray(p).ravel()]
def edgeline(P,w): return M(P)
FN=[{'kind':'rail','p':flat(M(Sl([(8440,-11.1),(8500,-10.2),(8560,-10.3),(8640,-11.0),(8720,-11.7),(8800,-11.3),(8850,-12.2),(8880,-14.2),(8905,-17.2)])))},
    {'kind':'fence','p':flat(M(V((98,-21.0),(80,-20.4),(50,-20.0),(20,-19.9),(9,-20.5))))},
    {'kind':'fence','p':flat(M(V((-97,-20.7),(-105,-21.3),(-115,-22.3),(-125,-23.1),(-140,-24.4),(-150,-24.8),(-188,-24.8),(-194,-25.0),(-200,-25.6),(-204,-27.1),(-207,-29.4),(-210,-32.6),(-212,-36.2),(-213.6,-41),(-215,-47),(-216.8,-53),(-219.2,-59),(-222.2,-65),(-225.4,-71),(-228.4,-77),(-231.6,-83))))},
    {'kind':'fence','p':flat(M(V((-206,5.6),(-240,5.45),(-258,5.45),(-300,5.45),(-340,5.45),(-378,5.6))))},
    {'kind':'rail','p':flat(M(V((-380,-21.2),(-400,-21),(-430,-20.6),(-458,-19.6),(-480,-18.2),(-498,-16.6))))}]
J['fences']=FN
MA=[]
for (a,b_,hd) in MASTS+[((-211,-28.5),(-221.5,-27),(4,7.5,10))]:
    MA.append({'foot':flat(M(V(a))),'end':flat(M(V(b_))),'at':[float(x) for x in hd]})
J['masts']=MA
_pw=unary_union([PAVE,WALKU]).simplify(0.03); J['pave']=[{'p':flat(np.array(r.coords)[:-1])} for g in getattr(_pw,'geoms',[_pw]) for r in [g.exterior]+list(g.interiors)]   # paved ground: the builder keeps the bridge's piers off it
o=sys.argv[1] if len(sys.argv)>1 else W+'mesh/brock_wide.json'
json.dump(J,open(o,'w'),separators=(',',':'),allow_nan=False); print('written',o,os.path.getsize(o)//1024,'kB')
s_=st; print('radius check: least pavement each side',HL.min(0).round(2),'most',HL.max(0).round(2))
