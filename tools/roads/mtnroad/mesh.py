# trace -> one welded road: brock_wide.json (map metres, heights above the stage's base)
from regions import *
import shapely
from shapely.prepared import prep
from scipy.spatial import Delaunay,cKDTree
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import gaussian_filter1d
LIFT=0.12; CURB=0.14; BAND=14.; GUT=0.45; CT=0.16
for i in FULL.interiors: print('hole in the outline',round(Polygon(i).area,1),np.round(uv(np.array(Polygon(i).centroid.coords))[0]))
ends={}      # the open ends: where the traced road goes on into a side road or out of sight; no curb there
def endbox(P,w=1.2): q=PG(P); return q.buffer(w)
END=[('drive 9335l',Gf((9.2,-55),(16.2,-55))),('flat top',Ff((9.6,-57),(18,-57))),('south',V((-500,-14),(-500,11))),('w',Sf((S0+.5,-6),(S0+.5,6))),('wl',Sf((S0,-3.2),(7790,-3.4))),('e',Sf((S1,-6),(S1,6))),('hws',H((170,-22),(170,-11))),('hwn',H((170,-9),(170,5))),('west view',V((-148,20.5),(-148,28.2))),('store',V((-406.5,34),(-393.3,34))),
     ('mall road',V((104,-62),(124.3,-62))),('possum',V((92.6,33.8),(99.2,40.8))),('inn',V((240.3,-27),(249.2,-27))),('works',V((262.8,-25.9),(269.3,-27.1))),('8465',Sf((8462.2,16),(8472.5,18.2))),('8925',Sf((8921.2,14),(8930,14))),('8945l',Sf((8942.6,-25.0),(8947.4,-26.6))),('9025',Sf((9016.2,13),(9028.8,13))),('9088',Sf((9073.4,12.2),(9080.6,16.4))),('yard',V((-354.6,-28),(-372.6,-28))),('lot',V((-58.0,-30.4),(-63.5,-30.4)))]
OPEN=unary_union([LineString(M(p)).buffer(0.8) for k,p in END])
# low curbs across drives do not matter here: the photo shows the gutter running through at the lots' aprons; the lots are open to the road
def dens(ring,step=3.0,tol=0.012):
    p=np.asarray(ring); p=p[:-1] if np.allclose(p[0],p[-1]) else p; p=np.array(LineString(np.vstack([p,p[:1]])).simplify(tol).coords)[:-1]; o=[]
    for a,b in zip(p,np.roll(p,-1,0)):
        n=max(1,int(np.ceil(np.hypot(*(b-a))/step)))
        for k in range(n): o.append(a+(b-a)*k/n)
    o=np.array(o); keep=np.hypot(*(o-np.roll(o,1,0)).T)>0.05; return o[keep]
def normals(p):       # unit miter to the LEFT of the way round
    a=p-np.roll(p,1,0); b=np.roll(p,-1,0)-p; a/=np.linalg.norm(a,axis=1,keepdims=True); b/=np.linalg.norm(b,axis=1,keepdims=True)
    na=np.stack([-a[:,1],a[:,0]],1); nb=np.stack([-b[:,1],b[:,0]],1); m=na+nb; l=np.linalg.norm(m,axis=1,keepdims=True); m=np.where(l>0.3,m/np.maximum(l,1e-6),na); c=np.maximum((m*na).sum(1,keepdims=True),0.5); return m/c
# ---- heights: lidar, smoothed over the pavement by local planes; then tied to the route's own height along the lap
P0=np.load(W+'mesh/pts.npy'); H0=np.array(json.load(open(W+'mesh/h.json')),float)-S.j['baseM']; _d,_i=cKDTree(S.at(np.arange(9424.,9470.))).query(P0); ok=np.isfinite(H0)&(np.abs(H0)<500)&(_d>15.0)   # the creek under the lap's bridge is no road; P0=P0[ok]; H0=H0[ok]
inp=shapely.contains_xy(PAVE,P0[:,0],P0[:,1]); Tp=cKDTree(P0[inp]); Hp=H0[inp]; print('lidar samples on the pavement',inp.sum())
# only points on the same sheet: the bridge over the highway is no bare earth here, so nothing to leave out
def plane(Q,T,P,Hh,k=60,sig=3.2):
    d,i=T.query(Q,k=k); w=np.exp(-(d/sig)**2/2); w/=w.sum(1,keepdims=True); X=P[i]-Q[:,None]; y=Hh[i]
    A=np.concatenate([np.ones(X.shape[:2]+(1,)),X],2); AtA=np.einsum('nki,nk,nkj->nij',A,w,A)+np.eye(3)*np.array([0,1e-3,1e-3]); b=np.einsum('nki,nk,nk->ni',A,w,y); return np.linalg.solve(AtA,b[...,None])[:,0,0]
Pp=P0[inp]
rs=np.append(np.arange(7734.,S1-0.5,2.),S1); RP=S.at(rs); RY=np.interp(rs,S.s,S.y); base=plane(RP,Tp,Pp,Hp); d_,_=Tp.query(RP); off=RY+LIFT-base; print('route height minus the smoothed lidar on it: median %.2f, 5 %% %.2f, 95 %% %.2f, most %.2f at %d'%(np.median(off),*np.percentile(off,[5,95]),np.abs(off).max(),rs[np.abs(off).argmax()]))
TR=cKDTree(RP)
# the last metres of both ends run onto the lap's own ring: its height and its bank there
from ends import I0,I1,WS
_WP=np.load(__import__('os').path.join(__import__('os').path.dirname(__file__),'brock_waypoints.npy')); _bk=json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_bank.json')); _ends=[]
for _a,_b,_len,_s in ((I0,I0+8,14.,S0),(I1-10,I1,30.,S1)):
    _k=np.arange(_a,_b+1); _q=np.arange(WS[_a],WS[_b]+.01,.25); _ends.append(dict(len=_len,s=_s,st=np.array([WS[i] for i in _k]),y=_WP[_k,1]+LIFT,l=np.array(_bk['left'])[_k]/1000*_bk['halfWidthM'],r=np.array(_bk['right'])[_k]/1000*_bk['halfWidthM'],q=_q,P=S.at(_q),R=S.right(_q)))
def surf(Q):
    Q=np.asarray(Q,float); y=surf0(Q)
    for e in _ends:
        d,i=cKDTree(e['P']).query(Q); s=e['q'][i]; v=((Q-e['P'][i])*e['R'][i]).sum(1); _P=S.at(e['s']); _r=S.right(e['s']); _a=np.abs((Q-_P)@np.array([-_r[1],_r[0]])); _v=(Q-_P)@_r; _n=(_a<0.1)&(np.abs(_v)<8); s=np.where(_n,e['s'],s); v=np.where(_n,_v,v); i=np.where(_n,int(np.abs(e['q']-e['s']).argmin()),i); k=1-np.clip(np.abs(s-e['s'])/e['len'],0,1); k=k*k*(3-2*k)*np.clip((16-np.abs(v))/9,0,1)*(d<30); m=k>1e-4
        if not m.any(): continue
        vc=np.clip(v[m],-3.2,3.2); C=e['P'][i[m]]+e['R'][i[m]]*vc[:,None]; ring=np.interp(s[m],e['st'],e['y'])+np.where(vc>=0,np.interp(s[m],e['st'],e['r'])*vc/3.2,np.interp(s[m],e['st'],e['l'])*-vc/3.2)
        y[m]+=k[m]*(ring-surf0(C))
    return y
def surf0(Q):
    Q=np.asarray(Q); y=plane(Q,Tp,Pp,Hp); d,i=TR.query(Q,k=6); w=1/(d+0.5)**2; w/=w.sum(1,keepdims=True); c=(off[i]*w).sum(1); far=np.clip((d[:,0]-30)/40,0,1); m=float(np.median(off)); return y+c*(1-far)+m*far
np.savez(W+'mesh/off.npz',rs=rs,off=off)
out={'v':{},'t':{},'uv':{}}
def tri_in(P,region):
    D=Delaunay(P); t=D.simplices; c=P[t].mean(1); k=shapely.contains_xy(region,c[:,0],c[:,1]); t=t[k]
    a,b,c_=P[t[:,0]],P[t[:,1]],P[t[:,2]]; ar=(b[:,0]-a[:,0])*(c_[:,1]-a[:,1])-(b[:,1]-a[:,1])*(c_[:,0]-a[:,0]); t=t[np.abs(ar)>1e-3]; ar=ar[np.abs(ar)>1e-3]; t[ar>0]=t[ar>0][:,::-1]; return t   # wound for a y-up, left-handed world
rings=[]
for g in getattr(PAVE,'geoms',[PAVE]):
    for r,hole in [(g.exterior,False)]+[(i,True) for i in g.interiors]:
        p=dens(r.coords); A=0.5*np.sum(p[:,0]*np.roll(p[:,1],-1)-np.roll(p[:,0],-1)*p[:,1]); p=p[::-1] if (A<0)!=hole else p     # pavement always on the left
        rings.append((p,normals(p)))
inner=[p+n*GUT for p,n in rings]; core=PAVE.buffer(-GUT,join_style=2)
GS=3.0; xs=np.arange(PAVE.bounds[0]-1,PAVE.bounds[2]+1,GS); zs=np.arange(PAVE.bounds[1]-1,PAVE.bounds[3]+1,GS); X,Z=np.meshgrid(xs,zs,indexing='ij'); X[:, ::2]+=GS/2; G=np.stack([X.ravel(),Z.ravel()],1)
deep=PAVE.buffer(-GUT-0.75); G=G[shapely.contains_xy(deep,G[:,0],G[:,1])]
CP=np.vstack(inner+[G]); ct=tri_in(CP,core)
# a ring edge beside a narrow island may be no Delaunay edge (a point across the island lies in its circle): what is left open is closed with the points that are there
_u=unary_union([Polygon(q) for q in CP[ct]]).buffer(1e-4); _K=cKDTree(CP); _add=[]
for g_ in getattr(core.buffer(-1e-3).difference(_u),'geoms',[core.buffer(-1e-3).difference(_u)]):
    if g_.is_empty or g_.area<0.02: continue
    d_,i_=_K.query(np.array(g_.exterior.coords)[:-1]); i_=[k for k,dd in zip(i_,d_) if dd<0.05]; i_=list(dict.fromkeys(i_)); print('asphalt left open %.2f m2 at %s, %d corners'%(g_.area,np.round(g_.centroid.coords[0],1),len(i_)))
    if len(i_)<3: continue
    q_=np.array(i_)
    if Polygon(CP[q_]).buffer(0).area<0.5*g_.area: print('  corners do not span it'); continue
    D_=Delaunay(CP[q_],qhull_options='QJ') if len(q_)>3 else None; T_=q_[D_.simplices] if D_ is not None else q_[None]
    pg=Polygon(CP[q_]).buffer(1e-3); T_=np.array([t_ for t_ in T_ if pg.contains(Polygon(CP[t_]).centroid)]).reshape(-1,3)
    e1=CP[T_[:,1]]-CP[T_[:,0]]; e2=CP[T_[:,2]]-CP[T_[:,0]]; ar_=e1[:,0]*e2[:,1]-e1[:,1]*e2[:,0]; T_[ar_>0]=T_[ar_>0][:,::-1]; _add.append(T_)
if _add: ct=np.vstack([ct]+_add)
a=CP[ct]; area=np.abs(np.cross(a[:,1]-a[:,0],a[:,2]-a[:,0])).sum()/2; print('asphalt core %d triangles, %.0f m2 of %.0f'%(len(ct),area,core.area))
cy=surf(CP); Yp=LinearNDInterpolator(Delaunay(CP),cy)
parts={}      # name -> list of (P,y,t)
def add(name,P,y,t,uvs=None): parts.setdefault(name,[]).append((np.asarray(P),np.asarray(y),np.asarray(t).reshape(-1,3),uvs))
add('asphalt',CP,cy,ct)
def strip_q(name,A,ya,B,yb,mask,flip=False,uvs=None):   # quads between two rings of the same count; mask per segment k -> k+1
    n=len(A); k=np.nonzero(mask)[0]; k1=(k+1)%n; t=np.concatenate([np.stack([k,k1,k+n],1),np.stack([k1,k1+n,k+n],1)]); 
    if flip: t=t[:,::-1]
    add(name,np.vstack([A,B]),np.concatenate([ya,yb]),t,uvs)
def curbh(p):
    h=np.full(len(p),CURB)
    for s_,sg in ((S0,1),(S1,-1)):
        P=S.at(s_); r=S.right(s_); t=np.array([-r[1],r[0]])*sg; a=(p-P)@t; v=(p-P)@r; n=(np.abs(v)<9)&(a<3)&(a>-1); h[n]=np.minimum(h[n],0.002+CURB*np.clip(a[n]/3,0,1))
    return h
NOROAD=unary_union([LineString(M(p)).buffer(0.8) for k,p in END if k in ('9025','yard','lot','south','wl')])   # lots and ends without a road that goes on: closed against the land behind
curbs=[]
for (p,n),q in zip(rings,inner):
    mid=(p+np.roll(p,-1,0))/2; cur=~shapely.contains_xy(OPEN,mid[:,0],mid[:,1])
    _e=np.minimum(np.hypot(*(p-S.at(S0)).T),np.hypot(*(p-S.at(S1)).T))<3.6; yo=surf(p)-np.where(_e,0.,0.012); yi=surf(q); strip_q('gutter',q,yi,p,yo,cur); strip_q('asphalt',q,yi,p,yo,~cur)      # no pale gutter across an open end
    o=p-n*CT; CB=curbh(p); no_=shapely.contains_xy(NOROAD,mid[:,0],mid[:,1]); strip_q('curbface',p,yo-0.05,p-n*0.03,yo+CB,cur); strip_q('curb',p-n*0.03,yo+CB,o,yo+CB+0.004,cur); curbs.append((p,n,o,yo,cur,CB)); strip_q('asphalt',p,yo,o,yo+np.where(cur|np.roll(cur,1),CB+0.004,0)+0.004,no_); strip_q('asphalt',p,yo,o,yo-0.03,~cur&~no_); strip_q('ramp',p+n*0.25,yi+(yo-yi)*0.45+0.002,o,yo+CB+0.004,cur)
json.dump([],open(W+'mesh/x.json','w'))
# ---- the raised ground: islands' insides, walks, verge band
def edge_y():     # height of the nearest curb top (or the bare edge at an open end)
    P=np.vstack([o for p,n,o,yo,c,cb in curbs]); y=np.concatenate([yo+np.where(c|np.roll(c,1),cb+0.004,0) for p,n,o,yo,c,cb in curbs]); return cKDTree(P),y
Te,Ye=edge_y()
def near_edge(Q): d,i=Te.query(Q,k=3); w=1/(d+0.05)**2; w/=w.sum(1,keepdims=True); return d[:,0],(Ye[i]*w).sum(1)
RAW=cKDTree(P0)
def lidar(Q,sig=1.2): return plane(np.asarray(Q),RAW,P0,H0,k=16,sig=sig)
def land_off(Q): d,i=TR.query(Q); return off[i]
RIM=PAVE.buffer(CT); W2=unary_union([WALKU,PAVE]).buffer(0.35).buffer(-0.35).difference(PAVE.buffer(CT+0.02)).buffer(-0.05).buffer(0.05)
W2=unary_union([g for g in getattr(W2,'geoms',[W2]) if g.area>3 and g.intersection(WALKU).area>0.5*g.area])
sideP=[]
for i,rd in enumerate(json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_side.json'))['roads']):
    if i in (32,34,35,36,37,40,42,41): sideP.append(LineString(np.array(rd['xz']).reshape(-1,2)).buffer(rd['w']/2+0.9,cap_style=2))
OPENR=[]
for rd in json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_wide.json'))['roads']:
    l_=LineString(np.array(rd['xz']).reshape(-1,2)[:60]); sideP.append(l_.buffer(rd['w']/2+0.9,cap_style=2)) if rd['name']!='Flat Top Road' else None
    if rd['name']!='Flat Top Road': q_=np.array(l_.coords)[:3]; OPENR.append(LineString([q_[0],q_[0]+(q_[1]-q_[0])/np.linalg.norm(q_[1]-q_[0])*1.6]).buffer(max(rd['w0'],rd['w'])/2+0.02,cap_style=2))
SIDEB=unary_union(sideP); OPENR=unary_union(OPENR)
BANDP=FULL.buffer(BAND).difference(PAVE.buffer(CT)).difference(ISLU.buffer(-CT)).difference(SIDEB.difference(FULL.buffer(1.0))).difference(OPENR).difference(cutbox(S0,False,17.5)).difference(cutbox(S1,True,17.5))     # past the ends the lap's own shoulder and ground lie
ISLIN=ISLU.buffer(-CT+0.001)
HARDW=unary_union([PAVE,W2]); 
stats_=[]
LAWN=HARDW.buffer(3.5).buffer(2.0).buffer(-2.0).simplify(0.3)     # mown strip beside curb and walk; past it the hillside's own floor
def raised(region,name_of,gstep,rim=False,extra=None):
    for g in getattr(region,'geoms',[region]):
        if g.area<0.3: continue
        pts=[dens(r.coords) for r in [g.exterior]+list(g.interiors)]
        wl=W2.intersection(g) if not W2.is_empty else None
        if wl is not None and not wl.is_empty:
            for w in getattr(wl,'geoms',[wl]):
                if w.geom_type!='Polygon' or w.area<0.5: continue
                for r in [w.exterior]+list(w.interiors):
                    q=dens(r.coords); pts.append(q)
        if extra is not None:
            x_=extra.intersection(g)
            for w in getattr(x_,'geoms',[x_]):
                if w.geom_type=='Polygon' and w.area>0.5:
                    for r in [w.exterior]+list(w.interiors): pts.append(dens(r.coords,tol=0.05))
        b=g.bounds; xs=np.arange(b[0],b[2],gstep); zs=np.arange(b[1],b[3],gstep); X,Z=np.meshgrid(xs,zs,indexing='ij'); X[:,::2]+=gstep/2; Q=np.stack([X.ravel(),Z.ravel()],1); Q=Q[shapely.contains_xy(g,Q[:,0],Q[:,1])]
        if len(Q) and gstep<1.7: dq=shapely.distance(FULL,shapely.points(Q)); ij=np.round((Q-np.array([b[0],b[1]]))/gstep*2).astype(int); far=dq>4.5; Q=Q[~far|((ij[:,1]%4==0)&((ij[:,0]//2)%2==0))]
        rl=unary_union([LineString(np.vstack([q,q[:1]])) for q in pts if len(q)>1])
        if len(Q): Q=Q[shapely.distance(rl,shapely.points(Q))>gstep*0.45]
        # every edge of the region and of the walks is an edge of the mesh: a missing one gets its middle point until none is missing
        for turn in range(9):
            P=np.vstack(pts+[Q]); D=Delaunay(P); ed=set(); 
            for i,j in ((0,1),(1,2),(2,0)): ed.update(map(tuple,np.sort(D.simplices[:,[i,j]],1).tolist()))
            at=0; miss=0; np_=[]
            for q in pts:
                n=len(q); o=[]
                for k in range(n):
                    o.append(q[k]); e=(at+k,at+(k+1)%n); L_=np.hypot(*(q[(k+1)%n]-q[k]))
                    if L_>0.12 and (min(e),max(e)) not in ed: o.append((q[k]+q[(k+1)%n])/2); miss+=1
                np_.append(np.array(o)); at+=n
            pts=np_
            if miss==0: break
        P=np.vstack(pts+[Q]); t=tri_in(P,g); a_=P[t]; stats_.append((g.area,np.abs(np.cross(a_[:,1]-a_[:,0],a_[:,2]-a_[:,0])).sum()/2)); yield g,P,t
wp=W2; stats=[]
CURBB=PAVE.boundary
_cp=[];_ch=[]
for p_,n_,o_,yo_,c_,cb_ in curbs:      # the curb's back edge, a point every 0.1 m, with its height (as it is drawn: straight from corner to corner)
    h_=yo_+cb_+0.004; j_=np.roll(np.arange(len(o_)),-1)
    for k in np.nonzero(c_)[0]:
        q_=np.linspace(0,1,max(2,int(np.hypot(*(o_[j_[k]]-o_[k]))/0.1)+1)); _cp.append(o_[k]+(o_[j_[k]]-o_[k])*q_[:,None]); _ch.append(h_[k]+(h_[j_[k]]-h_[k])*q_)
_cp=np.vstack(_cp); _ch=np.concatenate(_ch); _cK=cKDTree(_cp); _lift=[]
def under(P,y):     # the raised land's edge along a curb never stands above the curb's back edge: it left a black slit there
    d,i=_cK.query(P); m=(np.abs(shapely.distance(CURBB,shapely.points(P))-CT)<0.03)&(d<0.12); z=np.minimum(y[m],_ch[i[m]]-0.008); _lift.append((y[m]-_ch[i[m]]).max() if m.any() else 0.); y=y.copy(); y[m]=z; return y
def cutw(P):      # 1 on the two cut lines: the land goes down into the lap's own ground there
    w=np.zeros(len(P))
    for s_,sg in ((S0,1),(S1,-1)):
        C=S.at(s_); r=S.right(s_); t=np.array([-r[1],r[0]])*sg; a=(P-C)@t; v=np.abs((P-C)@r); w=np.maximum(w,np.where((v<18.5)&(a<3)&(a>-1),np.clip(1-a/3,0,1)*np.clip((v-3.5)/1.0,0,1),0))
    P1=S.at(S1); w=np.where((np.hypot(*(P-P1).T)<9.5),0,w)     # there it meets the lap's shoulder instead (tolap)
    return w
YV={}
def tolap(P,y):
    P1=S.at(S1); r=S.right(S1); t=-np.array([-r[1],r[0]]); a=(P-P1)@t; v=(P-P1)@r; d=np.abs(v)-3.4; m=(a>-0.5)&(a<8)&(d>0)&(d<9)
    if m.any():
        e=_WP[I1,1]+LIFT+np.where(v>0,_bk['right'][I1],_bk['left'][I1])/1000*3.2; q=e-0.05*np.minimum(d,1.4)-0.25*np.maximum(d-1.4,0)-0.02; k=1-np.clip(a/8,0,1); k=k*k*(3-2*k)*np.clip((9-d)/3,0,1); y=np.where(m,y+k*(np.maximum(q,y)-y),y)
    return y
for g,P,t in raised(BANDP,None,1.6,extra=LAWN):
    d,ye=near_edge(P); iw=shapely.distance(W2,shapely.points(P)) if not W2.is_empty else np.full(len(P),99.); dh=np.minimum(d,iw); L=lidar(P)+land_off(P)
    ys=ye+0.01*np.minimum(d,2.5)                              # curb strip and walk: a hair up from the curb's top
    y=np.where(dh<0.25,ys,ys+(L-ys)*np.clip((dh-0.25)/2.6,0,1)**2*(3-2*np.clip((dh-0.25)/2.6,0,1)))
    y=under(P,tolap(P,y)); c=P[t].mean(1); w=shapely.contains_xy(W2,c[:,0],c[:,1]); add('walk',P,y,t[w]); rimw=np.column_stack([P,np.clip((shapely.distance(FULL,shapely.points(P))-(BAND-4.2))/4.0,0,1)]); rimw[:,2]=np.maximum(rimw[:,2],cutw(P)); lawn=shapely.contains_xy(LAWN,c[:,0],c[:,1]); add('verge',P,y,t[~w&lawn],rimw); add('floor',P,y,t[~w&~lawn],rimw); YV.setdefault('v',[]).append((P,y))
for g,P,t in raised(ISLIN,None,1.6):
    d,ye=near_edge(P); c=P[t].mean(1); grass=shapely.contains_xy(GR.buffer(0.05),c[:,0],c[:,1]); w=shapely.contains_xy(W2,c[:,0],c[:,1])
    L=lidar(P)+land_off(P); wide=np.clip((d-0.6)/3.0,0,1); y=ye+0.07*np.minimum(d,1.2)*(1-wide)+(np.maximum(L,ye-1.5)-ye)*wide*0.9
    y=under(P,y); add('walk',P,y,t[w]); add('median',P,y,t[grass&~w]); add('concrete',P,y,t[~grass&~w]); YV.setdefault('v',[]).append((P,y))
print('land edge over the curb before: most %.3f m'%max(_lift)); print('raised ground: region %.0f m2, meshed %.0f'%tuple(np.sum(stats_,0)))
# ---- paint
def yof(P):
    y=Yp(P); bad=~np.isfinite(y)|~shapely.contains_xy(core,P[:,0],P[:,1]); 
    if bad.any(): y[bad]=surf(P[bad])
    return y
def poly_len(p): return np.concatenate([[0],np.cumsum(np.hypot(*np.diff(p,axis=0).T))])
def ribbon(name,P,w,s0,s1,lift=0.012):
    s=poly_len(P); n=max(1,int(np.ceil((s1-s0)/2.0))); q=np.linspace(s0,s1,n+1); C=np.stack([np.interp(q,s,P[:,0]),np.interp(q,s,P[:,1])],1); e=0.4
    a=np.stack([np.interp(q-e,s,P[:,0]),np.interp(q-e,s,P[:,1])],1); b=np.stack([np.interp(q+e,s,P[:,0]),np.interp(q+e,s,P[:,1])],1); T=b-a; l=np.linalg.norm(T,axis=1,keepdims=True); T=T/np.maximum(l,1e-6); r=np.stack([T[:,1],-T[:,0]],1)
    A=C-r*w/2; B=C+r*w/2; k=np.arange(n); t=np.concatenate([np.stack([k,k+1,k+n+1],1),np.stack([k+1,k+n+2,k+n+1],1)]); add(name,np.vstack([A,B]),np.concatenate([yof(A),yof(B)])+lift,t,np.concatenate([np.stack([np.zeros(n+1),q],1),np.stack([np.ones(n+1),q],1)]))
DASH={'d':(3.05,12.19),'n':(3.05,12.19),'s':(0.91,3.66)}
paint=[]
for c,w,da,p in LINES:
    p=M(p); L=poly_len(p)[-1]; nm='white' if c=='w' else 'yellow'
    if da is None: ribbon(nm,p,w,0,L); paint.append((nm,p,w,None))
    else:
        m,g=DASH[da]; k=0.
        while k+0.5<L: ribbon(nm,p,w,k,min(k+m,L)); k+=g
        paint.append((nm,p,w,(m,g)))
for p in BARS: p=M(p); ribbon('white',p,0.45,0,poly_len(p)[-1])
def sym(kind,at,hd):   # road arrows, 2.44 m long, drawn point by point, tip along the heading
    f=np.array([math.sin(hd),math.cos(hd)]); r=np.array([f[1],-f[0]]); at=np.asarray(at)
    shaft=[(-0.06,-1.2),(0.06,-1.2),(0.06,0.5),(-0.06,0.5)]
    if kind=='S': S_=[shaft,[(-0.3,0.45),(0.3,0.45),(0.0,1.25)]]
    else:
        g=1 if kind=='R' else -1; S_=[[(-0.06,-1.2),(0.06,-1.2),(0.06,0.35),(-0.06,0.35)],[(-0.06,0.35),(0.06,0.35),(0.5*g,0.72),(0.5*g,0.92),(-0.06*g,0.55)],[(0.42*g,0.45),(0.42*g,1.2),(0.95*g,0.82)]]
    for q in S_:
        P=np.array([at+f*v+r*x for x,v in q]); t=np.array([[0,k,k+1] for k in range(1,len(q)-1)]); a=P[t]; ar=(a[:,1,0]-a[:,0,0])*(a[:,2,1]-a[:,0,1])-(a[:,1,1]-a[:,0,1])*(a[:,2,0]-a[:,0,0]); t[ar>0]=t[ar>0][:,::-1]; add('white',P,yof(P)+0.012,t,np.zeros((len(P),2))+0.5)
hv=math.atan2(h[0],h[1])
for k,(u,v),a in ARROWS: sym(k,M(V((u,v)))[0],hv+math.radians({0:0,180:180}.get(a,0)) if a in (0,180) else hv+math.radians(a if u<0 else a))
for k,(s,v),a in SARROWS:
    r=S.right(s); sym(k,M(Sf((s,v)))[0],math.atan2(-r[1],r[0])+math.radians(a))
