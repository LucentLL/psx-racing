import re
import os
# mtncheck.py <wide.json> <dump.txt> [waypoints.npy] : the checks every laid mountain road goes through, on the built stage (dump of MtnBoxRun.DumpGround with PSX_MTN_ALL=1)
#  1 folded faces, 2 open edges round the piece, 3 the stage's ground through it, 4 side roads' mouths against it, 5 things standing on it, 6 paint off its surface, 7 rock patches in the verge, 8 the lap's line on it: height, room, bumps
import sys,json,numpy as np,shapely
from collections import defaultdict
import soup
from scipy.ndimage import gaussian_filter1d
from shapely.ops import unary_union
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); fails=0
def say(n,bad,txt): 
    global fails
    fails+=bool(bad); print(('FAIL ' if bad else 'ok   ')+n+': '+txt)
HARD=('asphalt','gutter','walk','concrete','gravel','sand'); LAND=('verge','floor','median')
OWN=[k for k in G if k[0].startswith('SideRoad_W')]; own=np.concatenate([G[k] for k in OWN]); own=own[soup.up(own)]; PN=[k for k in OWN if 'SidePaint' in k[1]]; surfk=[k for k in OWN if k not in PN]; S_=np.concatenate([G[k] for k in surfk]); fold=~soup.up(S_); S_=S_[~fold]; ST=soup.Top(S_)
T=[];K=[];KK=[]
for p in d['parts']:
    if p['m'] in HARD+LAND: v=np.array(p['v'],float).reshape(-1,3); q=np.array(p['t']).reshape(-1,3); T.append(v[q]); K+=[p['m']]*len(q); KK+=[p['k']]*len(q)
T=np.concatenate(T); K=np.array(K); hard=np.isin(K,HARD); wp=np.load(sys.argv[3]) if len(sys.argv)>3 else None
def lap(P):
    if wp is None: return ''
    i=np.hypot(*(wp[:,[0,2]]-np.asarray(P)).T).argmin(); return '%d m'%(4*i)
def off_(x): 
    if wp is None: return ''
    i=np.hypot(*(wp[:,[0,2]]-x).T).argmin(); t=wp[min(i+1,len(wp)-1),[0,2]] if False else (wp[min(i+1,len(wp)-1)]-wp[max(i-1,0)])[[0,2]]; t=t/np.hypot(*t); e=x-wp[i,[0,2]]; return ' (%+.0f off)'%(e@np.array([t[1],-t[0]]))
def areas(T): a=T[:,1]-T[:,0]; b=T[:,2]-T[:,0]; return np.linalg.norm(np.cross(a,b),axis=1)/2
cr=(T[:,1,0]-T[:,0,0])*(T[:,2,2]-T[:,0,2])-(T[:,2,0]-T[:,0,0])*(T[:,1,2]-T[:,0,2]); f=cr>2e-2; say('faces turned over',f.any(),'%d'%f.sum()+(' at '+', '.join(sorted({lap(x) for x in T[f].mean(1)[:,[0,2]]})[:8]) if f.any() else ''))
# 2 open edges: just outside the piece's rim, what lies there
OTH=[k for k in G if k not in OWN and k[0].startswith(('GroundN','SideRoad_','SideRoadBridge','RoadEdge','Road','Kerb','Shoulder','Bank','Cut','Verge','Rock','Terrain','EndPad'))]; print('     other surfaces:',sorted({k[0].rstrip('0123456789_') for k in OTH})); OT=np.concatenate([G[k] for k in OTH]); OT=OT[soup.up(OT)]; OO=soup.Top(OT)
R3=np.round(T[:,:,[0,2]],2); cnt=defaultdict(int); at={}
for i in range(len(T)):
    for a in range(3): p,q=tuple(R3[i,a]),tuple(R3[i,(a+1)%3]); e=(min(p,q),max(p,q)); cnt[e]+=1; at[e]=(i,a)
E=[at[e] for e,n in cnt.items() if n==1]; P=[];O=[];LN=[]
for i,a in E:
    A,B,C=T[i,a][[0,2]],T[i,(a+1)%3][[0,2]],T[i,(a+2)%3][[0,2]]; L=np.hypot(*(B-A))
    if L<.02: continue
    n=np.array([(B-A)[1],-(B-A)[0]])/L; n=-n if n@(C-A)>0 else n; m=max(1,int(L/.5))
    for j in range(m): x=A+(B-A)*(j+.5)/m; P.append(x); O.append(n); LN.append(L/m)
P=np.array(P);O=np.array(O);LN=np.array(LN); yi,_=ST.at(P-O*.02); yo,_=OO.at(P+O*.03); ya,_=OO.at(P-O*.02); y2,_=OO.at(P+O*.30)
y3,_=ST.at(P+O*.03); own3=y3>-1e8; yo=np.where(own3,np.maximum(yo,y3+.20),yo)      # a curb's step down to its own gutter is no open edge
gap=yi-yo; op=(gap>.05)&(yi>ya+.0); hole=yo<-1e8
SK=[G[k] for k in G if k[0].endswith('_Skirt')]; steep=np.zeros(len(P),bool)
if SK:      # the builder's own closing faces: where one hangs from the edge and reaches down to what lies beside it, the edge is closed, however steep it is
    from scipy.spatial import cKDTree as _KD
    q_=np.concatenate(SK); e_=np.concatenate([q_[:,[0,1]],q_[:,[1,2]],q_[:,[2,0]]]); n_=np.maximum(1,np.ceil(np.linalg.norm(e_[:,1]-e_[:,0],axis=1)/.1).astype(int)); id_=np.repeat(np.arange(len(e_)),n_+1); fr=np.concatenate([np.linspace(0,1,k+1) for k in n_])[:,None]; X_=e_[id_,0]*(1-fr)+e_[id_,1]*fr
    c_=np.nonzero(op&~hole)[0]; dd,_=_KD(X_).query(np.stack([P[c_,0],yi[c_],P[c_,1]],1)); low=_KD(X_[:,[0,2]]); L_=np.array([X_[j,1].min() if len(j) else 9e9 for j in low.query_ball_point(P[c_],.3)]); steep[c_]=(dd<.12)&(L_<yo[c_]+.05); 
    hi=steep&(gap>.3); print('     closed by a steep face of earth: %.0f m, of it over 1 ft high %.0f m'%(LN[steep].sum(),LN[hi].sum())+(' at '+', '.join('%s %.0f in'%(lap(P[i])+off_(P[i]),gap[i]*39.4) for i in sorted(np.nonzero(hi)[0],key=lambda i:-gap[i])[:40:5]) if hi.any() else '')); op&=~steep; gap=np.where(steep,0,gap)
say('open edges',LN[op|hole].sum()>5,'%.0f m of %.0f stand more than 2 in over what lies beside them, %.0f m beside nothing at all'%(LN[op&~hole].sum(),LN.sum(),LN[hole].sum()))
W=defaultdict(lambda:[0,0.])
for x,l,g,h in zip(P,LN,gap,hole):
    if g>.05 or h: w=W[lap(x)+off_(x)]; w[0]+=l; w[1]=max(w[1],9.99 if h else g)
print('     '+', '.join('%s %.1f m %.0f in'%(k,a,b*39.4) for k,(a,b) in sorted(W.items(),key=lambda q:-q[1][0])[:14]))
# 3 the stage through the piece
c=T.mean(1); big=areas(T)>.02; pts=[c[big]]; w=np.array([[.6,.2,.2],[.2,.6,.2],[.2,.2,.6]]); pts+=[np.einsum('k,nkj->nj',q,T[big]) for q in w]; pts=np.concatenate(pts); kk=np.tile(K[big],4); ar=np.tile(areas(T[big])/4,4); ys,_=ST.at(pts[:,[0,2]]); yg,j=OO.at(pts[:,[0,2]]); nS=np.concatenate([np.full(int(soup.up(G[k]).sum()),k[0].startswith('SideRoad_') and 'Edge' not in k[0],bool) for k in OTH]); nE=np.zeros(len(j),bool) if wp is None else np.minimum.reduce([np.hypot(*(pts[:,[0,2]]-wp[min(max(int(d[k_]/4),0),len(wp)-1),[0,2]]).T) for k_ in('from','to')]+[np.hypot(*(pts[:,[0,2]]-wp[min(max(int(m_/4),0),len(wp)-1),[0,2]]).T) for m_ in (d.get('rest') or [])])<5; lapd=nS[np.maximum(j,0)]&(yg-ys<.15)|nE;      # (a drive's own strip goes on level where the laid corner under it falls away: up to 6 in; the wheels' way over it is tested in 'driven over on paper')
up=(yg>ys+.004)&(yg-ys<6)&(ys>-1e8)&~lapd;      # a side road laps its mouth by a hair
# at its two ends the new pavement dives 6 in under the old one on purpose, as it does under its own drives: there it is walked over instead
if wp is not None:
    RD=soup.Top(np.concatenate([G[k] for k in G if k[0]=='Road'])); w_=0;mi_=0
    for k_ in('from','to'):
        i0=min(max(int(d[k_]/4),1),len(wp)-2); a_=(wp[i0+1]-wp[i0-1])[[0,2]]; a_/=np.hypot(*a_); n_=np.array([a_[1],-a_[0]]); o_s=np.arange(-2.8,2.81,.2); t_=np.arange(-.6,.61,.02); X=np.array([[wp[i0,[0,2]]+a_*u_+n_*o for u_ in t_] for o in o_s]).reshape(-1,2); z_=np.maximum(ST.at(X)[0],RD.at(X)[0]).reshape(len(o_s),-1); ok_=z_>-1e8; mi_+=(~ok_).sum(); w_=max(w_,np.abs(np.where(ok_[:,1:]&ok_[:,:-1],np.diff(z_,axis=1),0)).max()*39.4)
    say('its two ends against the old road',w_>.4 or mi_>0,'greatest step %.1f in, %d places with nothing'%(w_,mi_))
h=up&np.isin(kk,HARD); say('stage through the pavement',ar[h].sum()>.5,'%.1f m2'%ar[h].sum()+(' at '+', '.join(sorted({lap(x) for x in pts[h][:,[0,2]]})[:10]) if h.any() else ''))
rim=np.isin(kk,LAND); print('     through the land beside: %.0f of %.0f m2 (its rim goes under on purpose)'%(ar[up&rim].sum(),ar[rim].sum()))
PITS=[]; fd_={(x,z):y for x,z,y in zip(d['gx'],d['gz'],d['gy'])}; FS_=lambda P:np.array([fd_.get((int(round(x/2)),int(round(z/2))),np.nan) for x,z in P])
_wn=os.path.basename(sys.argv[3]).split('.')[0] if len(sys.argv)>3 else ''; _st=sys.argv[4] if len(sys.argv)>4 else next((k for k in ('gap','swiss','brock','brp','mtm','swa','chimney','beech','lure') if k in _wn),'brock' if _wn=='waypoints' else None)
def FS(P):      # 12-29: the survey itself; the file's field is already graded to the road, and every steep hillside beside a drive counted as a pit
    if not _st: return FS_(P)
    global _SV
    if '_SV' not in globals():
        from stages import Stage; _SV=Stage(_st)
    import subprocess; W_=__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/'; lo,la=_SV.ll(P[:,0],P[:,1]); a,b=W_+'_tmp/cq_%d.json'%os.getpid(),W_+'_tmp/ch_%d.json'%os.getpid(); json.dump([[round(float(x),8),round(float(y),8)] for x,y in zip(la,lo)],open(a,'w')); r=subprocess.run(['node',W_+'lidarnan.mjs',a,b],capture_output=True,text=True)
    if r.returncode: print('     survey not read:',r.stderr[-120:]); return FS_(P)
    h=np.array([np.nan if x is None else x for x in json.load(open(b))],float)-_SV.j['baseM']; f=FS_(P); return np.where(np.isfinite(h)&(np.abs(h)<900+0*h),h,f)
# 4 mouths
HU=unary_union([shapely.Polygon(t) for t in T[hard][:,:,[0,2]]]); shapely.prepare(HU)
ARMS=[r for r in d['roads'] if r.get('cont')==3]
PV_=shapely.union_all([shapely.make_valid(shapely.Polygon(t)) for p in d['parts'] if p['m'] in ('asphalt','gravel','sand','gutter') for t in np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)[:,:,[0,2]]]).buffer(.02); shapely.prepare(PV_)
DR=[k for k in OTH if k[0].startswith('SideRoad_') and 'Edge' not in k[0]]; DR_=None
if DR: q=np.concatenate([G[k] for k in DR]); DR_=soup.Top(q[soup.up(q)])
for r in ARMS:
    # nine lines along the way, each walked across the very edge of the pavement (a drive may start under it)
    q=np.array(r['xz']).reshape(-1,2); a=(q[1]-q[0])/np.hypot(*(q[1]-q[0])); n=np.array([a[1],-a[0]]); hw=max(r['w']*.42,r['w0']*.3); v=np.linspace(-hw,hw,9); B=q[0]+n*v[:,None]; xs=np.arange(-1.,8.,.05); In=np.stack([shapely.contains_xy(PV_,*(B+a*x).T) for x in xs]); xc=np.array([xs[np.nonzero(In[:,i])[0].max()] if In[:,i].any() else 0. for i in range(9)])
    X_=np.arange(-1.2,1.201,.05); H=np.stack([np.maximum(OO.at(B+a*(xc+x)[:,None])[0],ST.at(B+a*(xc+x)[:,None])[0]) for x in X_]); ok=(H>-1e8).all(0); J=np.abs(np.diff(H[:,ok],axis=0)); J=np.maximum(J-.05*.3,0); gi,go=(H[12]-H[0])/.6,(H[-1]-H[36])/.6; k=np.abs(go-gi)[ok].max() if ok.any() else 9; m=J.max() if ok.any() else 9
    say('mouth of %s at %s'%(r['name'] or r['cls'],lap(q[0])),m>.05 or ok.sum()<5,'walked every 2 in, 4 ft before to 4 ft after: greatest step %.1f in; change of grade most %.0f %%; %d of 9 lines over the way itself (its flared corners may be curb)'%(m*39.4,k*100,ok.sum()))
    if DR_ is not None and d.get('wild'):      # earth between the pavement and the drive
        w=[]; B2=q[0]+n*(np.linspace(-.45,.45,9)*r['w0'])[:,None]; In=np.stack([shapely.contains_xy(PV_,*(B2+a*x).T) for x in xs]); xc=np.array([xs[np.nonzero(In[:,i])[0].max()] if In[:,i].any() else 0. for i in range(9)])
        for i in range(9): P=B2[i]+a*np.arange(xc[i]+.05,xc[i]+2.,.05)[:,None]; me=DR_.at(P)[0]; o=np.maximum(ST.at(P)[0],OO.at(P)[0]); w.append(float(((me<-1e8)|(o>me+.01)).sum()*.05))
        say('earth in the mouth of %s at %s'%(r['name'] or r['cls'],lap(q[0])),max(w)>.25,'%.1f ft at the widest of 9 lines'%(max(w)*3.28))
# 4b the laid land over a side road
SO=[k for k in OTH if k[0].startswith('SideRoad_') and 'Edge' not in k[0]]
if SO:
    q=np.concatenate([G[k] for k in SO]); SR_=soup.Top(q[soup.up(q)])
    for r in ARMS:
        q=np.array(r['xz']).reshape(-1,2); c=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); s=np.arange(1.,min(c[-1]-7,45.),.5); C=np.stack([np.interp(s,c,q[:,k]) for k in (0,1)],1); a=np.gradient(C,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; n=np.stack([a[:,1],-a[:,0]],1); v=np.linspace(-.42,.42,7)*r['w']; P=(C[:,None]+n[:,None]*v[None,:,None]).reshape(-1,2); o=ST.at(P)[0]; me=SR_.at(P)[0]; g=OO.at(P)[0]; b=(me>-1e8)&((o>me+.005)|(g>me+.03))&~shapely.contains_xy(HU,P[:,0],P[:,1]); say('side road %s at %s uncovered'%(r['name'] or r['cls'],lap(q[0])),b.mean()>.005,'%.1f %% of its first %.0f m under land%s'%(b.mean()*100,s[-1],(" at (metres out, metres right) "+str([(round(float(s[z//7]),1),round(float(v[z%7]),1),"laid" if o[z]>me[z]+.005 else "ground",round(float((max(o[z],g[z])-me[z])*39.4),1)) for z in np.nonzero(b)[0][:6]])) if b.any() else ""))
        if C.shape[0]>8 and shapely.length(shapely.LineString(C))>8:      # no pit beside it, in the laid land or where that ends and the stage's own ground begins: the ground 3 to 7 ft past its edge no more than 20 in lower than the survey has it against the road
            hw_=r['w']/2; PV=np.array([1.,1.5,2.1]); vv=np.r_[-hw_-PV,hw_+PV]; Q=(C[:,None]+n[:,None]*vv[None,:,None]).reshape(-1,2); tp=np.maximum(np.maximum(ST.at(Q)[0],OO.at(Q)[0]),SR_.at(Q)[0]).reshape(len(C),-1); mid=np.maximum(SR_.at(C)[0],ST.at(C)[0]); sv=FS(Q).reshape(len(C),-1); s0_=FS(C)
            dr=mid[:,None]-tp; ds=np.nan_to_num(s0_[:,None]-sv,nan=9.); own=np.maximum(ST.at(Q)[0],SR_.at(Q)[0]).reshape(len(C),-1)>=tp-.01; pit=(dr>.5)&(dr-np.maximum(ds,0)>.5)&(mid[:,None]>-1e8)&~shapely.contains_xy(HU,Q[:,0],Q[:,1]).reshape(len(C),-1); PITS.append((pit.any(1).sum()*.5,np.where(pit,dr-np.maximum(ds,0),0).max()*39.4,r['name'] or r['cls'],lap(q[0]),float(s[pit.any(1)][0]) if pit.any() else 0.,'laid land' if (pit&own).sum()*2>pit.sum() else 'the stage\'s own ground'))
# 5 things on the pavement
HP=unary_union([shapely.Polygon(t) for t in T[hard][:,:,[0,2]]]).buffer(-.15); shapely.prepare(HP); st=defaultdict(int); wh={}
# 12-29: a town's houses and the cars in its lots stand on laid lots on purpose; for them only the street counts: its walk, its gutter and the asphalt within 20 ft of the lap's own line (parts from 29 on = lots and the land around them)
KK=np.array(KK); cT=T.mean(1)[:,[0,2]]; nearlap=(shapely.distance(shapely.LineString(wp[:,[0,2]]),shapely.points(cT))<6.) if wp is not None else np.ones(len(T),bool)
HT_=unary_union([shapely.Polygon(t) for t in T[hard&(KK<29)&(np.isin(K,('gutter','walk'))|nearlap)][:,:,[0,2]]]).buffer(-.15); shapely.prepare(HT_)
for (n,m),t in G.items():
    if (n,m) in OWN or (n,m) in OTH or n.startswith(('Wide','Paint','Line','Collider')): continue
    b=t.reshape(-1,3); y,_=ST.at(b[:,[0,2]]) if len(b)<200000 else (np.full(len(b),-1e9),0); i=shapely.contains_xy(HT_ if n.startswith(('Town','Body','Wheel','Glass')) else HP,b[:,0],b[:,2])&(b[:,1]<y+4.5)&(b[:,1]>y+.03)
    if i.any(): st[n]+=int(i.sum()); wh[n]=lap(b[i][0][[0,2]])
say('things standing on it',st,'none' if not st else ', '.join(f'{n} ({c} corners, {wh[n]})' for n,c in sorted(st.items(),key=lambda q:-q[1])[:12]))
b_=[p for p in PITS if p[0]>1]; say('no pit beside the side roads',bool(b_),', '.join('%s at %s: %.0f m long from %.0f m out, %.0f in lower than the survey has it (%s)'%(p[2],p[3],p[0],p[4],p[1],p[5]) for p in sorted(b_,key=lambda p:-p[1])[:8]) or '%d looked at'%len(PITS))
# 6 paint
q=np.concatenate([G[k] for k in PN]) if PN else np.zeros((0,3,3)); c=q.mean(1); y,_=ST.at(c[:,[0,2]]); h=c[:,1]-y; b=(h<.004)|(h>.06); say('paint on its surface',b.sum()>5,'%d of %d faces under it or in the air (least %.1f mm, most %.1f)'%(b.sum(),len(q),h.min()*1000 if len(h) else 0,h.max()*1000 if len(h) else 0)+(' at '+', '.join(sorted({lap(x) for x in c[b][:,[0,2]]})[:8]) if b.any() else ''))
# 7 rock patches
land=[k for k in surfk if any(w in k[1].split('_',1)[-1] for w in ('Bank','Rock','Cut'))]
if land:
    R=np.concatenate([G[k] for k in land]); R=R[soup.up(R)]; u=unary_union([shapely.Polygon(t).buffer(.02) for t in R[:,:,[0,2]]]); HB=HP.buffer(.15); iso=[g for g in getattr(u,'geoms',[u]) if .5<g.area<15 and g.distance(HB)<8]; print('     rock on the land: %.0f m2 in %d places, %d small ones within 26 ft of the pavement: '%(u.area,len(getattr(u,'geoms',[u])),len(iso))+', '.join('%s %.0f m2'%(lap(np.array(g.centroid.coords[0])),g.area) for g in iso[:12]))
# 8 the lap's line
if wp is not None:
    i0,i1=max(0,int(d["from"]/4)),int(d["to"]/4); W=wp[i0:i1+1]; s=np.arange(0,(i1-i0)+.01,.125); X=np.stack([np.interp(s,np.arange(len(W)),W[:,k]) for k in range(3)],1); _R=d.get('rest') or []; REST=lambda m,e=0.: np.any([(np.asarray(m,float)>a+e)&(np.asarray(m,float)<b-e) for a,b in zip(_R[::2],_R[1::2])],0) if _R else np.zeros(np.shape(m),bool)      # a joined file: the plain lap between its laid stretches is not its business
    y,_=ST.at(X[:,[0,2]]); ko=~REST(4*(i0+s)); s,X,y=s[ko],X[ko],y[ko]; ok=y>-1e8; e=y-X[:,1]-.12; say('height on the lap line',np.abs(e[ok]).max()>.25 or (~ok[4:-4]).any(),'off the lap by %.2f m in the middle, %.2f most (%d m), %d of %d places not on it'%(np.median(np.abs(e[ok])),np.abs(e[ok]).max(),4*(i0+s[ok][np.abs(e[ok]).argmax()]),(~ok).sum(),len(s)))
    z=np.interp(s,s[ok],y[ok]); g=np.diff(z)/.5; k=np.abs(np.diff(g)); k[(np.diff(s)[1:]>.2)|(np.diff(s)[:-1]>.2)]=0; g[np.diff(s)>.2]=0; print('     sharpest change of grade over 1.6 ft: %.1f %% at %d m; steepest grade %.1f %%'%(k.max()*100,4*(i0+s[1:-1][k.argmax()]),np.abs(g).max()*100)); say('bumps',k.max()>.04,'%d places over 4 %%'%(k>.04).sum())
    wl_,wr_,lf_,lb_=(np.array(d[k],float) for k in('wl','wr','lf','lb')); rw=wr_-(1.6+lf_); rb=np.where(-1.6+lb_<-wl_-.3,9,wl_+(-1.6+lb_)); r=np.minimum(rw,rb); r[REST(d['from']+4*np.arange(len(r)),-1.)]=9; i_=int(r.argmin())      # by the lanes' own middle lines: the lap's line is not the middle of a road that shifts its lanes
    say('room of the lanes',r.min()<1.2,'the middle of a lane is at least %.2f m from the edge (%d m), the two together leave %.1f m at the least'%(r.min(),d['from']+4*i_,(wl_+wr_)[r<9].min()))
    # 9 the whole room of the race driven over on paper: lines 1.6 ft apart, a point every 4 in, over whatever lies uppermost
    s=np.arange(0,(i1-i0)+.001,.025); C=np.stack([np.interp(s,np.arange(len(W)),W[:,k]) for k in (0,2)],1); A=np.gradient(gaussian_filter1d(C,30,axis=0,mode='nearest'),axis=0); A/=np.linalg.norm(A,axis=1)[:,None]; N=np.stack([A[:,1],-A[:,0]],1); wl,wr=(np.interp(s,np.arange(len(W)),np.array(d[k])[i0-int(round(d['from']/4)):][:len(W)]) for k in ('wl','wr'))
    if ((ST.at(C+N*4)[0]>-1e8).mean()<.5): N=-N
    ly=np.interp(s,np.arange(len(W)),W[:,1]); ho=[];st_=[];n=0; ALL=soup.Top(np.concatenate([ST.T,OT]))
    for o in np.arange(-14,14.01,.5):
        m=(o>=-wl+.1)&(o<=wr-.1)&~REST(4*(i0+s),-.3)
        if m.sum()<20: continue
        y=np.full(len(s),np.nan); y[m]=ALL.at((C+N*o)[m])[0]; hi=m&(np.nan_to_num(y,nan=-1e9)>ly+2.5); y[hi]=ST.at((C+N*o)[hi])[0] if hi.any() else y[hi]; n+=int(m.sum()); b=m&(y<-1e8); ho+=[(round(o,1),int(4*(i0+q))) for q in s[b]]; y[b]=np.nan; g=np.abs(y[2:]-2*y[1:-1]+y[:-2]); z=np.nonzero(g>.0254)[0]; st_+=[(round(o,1),int(4*(i0+s[q+1])),round(float(g[q])*39.4,1)) for q in z]
    say('driven over on paper',ho or st_,'%d points; holes %d %s; steps over 1 in %d (in the lanes %d: %s) %s'%(n,len(ho),ho[:4],len(st_),sum(abs(q[0])<=3 for q in st_),sorted([q for q in st_ if abs(q[0])<=3],key=lambda q:-q[2])[:6],sorted(st_,key=lambda q:-q[2])[:8]))
    # 10 the rest of the lap where it runs near the piece: nothing lies on its pavement
    RD=[k for k in G if k[0]=='Road']
    if RD:
        RT=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in RD])); LO=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in list(OTH)+surfk if k[0]!='Road' and not k[0].startswith('Kerb')])); s=np.concatenate([np.arange(0,i0-6,.25),np.arange(i1+6,len(wp)-1.01,.25)]+[np.arange(a/4+6,b/4-6,.25) for a,b in zip(_R[::2],_R[1::2]) if b-a>60]); C=np.stack([np.interp(s,np.arange(len(wp)),wp[:,k]) for k in (0,2)],1); near=shapely.distance(HU,shapely.points(C))<60; s,C=s[near],C[near]
        if len(s): q=np.searchsorted(np.arange(len(wp)),s,side='right')-1; A=wp[q+1][:,[0,2]]-wp[q][:,[0,2]]; A/=np.linalg.norm(A,axis=1)[:,None]; N=np.stack([A[:,1],-A[:,0]],1); o=np.linspace(-2.9,2.9,7); P=(C[:,None]+N[:,None]*o[None,:,None]).reshape(-1,2); r=RT.at(P)[0]; g=LO.at(P)[0]; b=(r>-1e8)&(g>r+.01)&(g<r+4); say('the lap beside the piece',b.any(),'%d places of %d under something%s'%(b.sum(),(r>-1e8).sum(),' at '+', '.join(sorted({str(int(4*s[z//7])) for z in np.nonzero(b)[0]})[:10]) if b.any() else ''))
    # 11 the hill behind the laid land: no crest with a trench behind it where the survey's hill goes on
    f_=[(np.array(p['v'],float).reshape(-1,3),np.array(p['w'])) for p in d['parts'] if p['m'] in ('verge','floor')]; R=np.unique(np.round(np.concatenate([v[w>.999] for v,w in f_])[:,[0,2]],2),axis=0); GN=[k for k in OTH if k[0].startswith('GroundN')]; GT=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in GN])); LD=shapely.boundary(HU); p_=shapely.points(R); O_=shapely.get_coordinates(shapely.line_interpolate_point(LD,shapely.line_locate_point(LD,p_))) if LD.geom_type=='LineString' else np.array([shapely.get_coordinates(shapely.shortest_line(q,LD))[1] for q in p_])
    e=R-O_; L=np.linalg.norm(e,axis=1); g_=L>6; R,e,L=R[g_],e[g_],L[g_]; e/=L[:,None]; fd={(x,z):y for x,z,y in zip(d['gx'],d['gz'],d['gy'])}; F=lambda P:np.array([fd.get((int(round(x/2)),int(round(z/2))),np.nan) for x,z in P])
    top=np.maximum(ST.at(R-e*3)[0],ST.at(R-e*1.5)[0]); f0=F(R-e*3); tr=np.zeros(len(R))
    # a trench is ground that falls AND rises again behind (measured as a pond: the lower of the crest and of what comes behind it); a hillside that goes on down is none
    K=list(range(2,41,2)); YY=np.stack([GT.at(R+e*k)[0] for k in K]); YY=np.where(YY>-1e8,YY,np.nan)
    for n_,k in enumerate(K[:8]):
        y=YY[n_]; f1=F(R+e*k); back=np.nanmax(np.where(np.isnan(YY[n_:]),-1e9,YY[n_:]),0); lip=np.minimum(top,back)
        tr=np.maximum(tr,np.where(np.isfinite(y)&(top>-1e8)&(f1>f0-.5),lip-np.nan_to_num(y,nan=1e9),0))
    bad=tr>2.5; say('the hill goes on behind the laid land',bad.mean()>.01,'a trench over 8 ft behind %.1f %% of its rim%s'%(bad.mean()*100,', most %.0f ft at %s'%(tr.max()*3.28,lap(R[tr.argmax()])) if bad.any() else ''))
# 12 the rails: posts to a string, feet in the ground
PO=[k for k in G if k[1]=='RailPost' and k[0]=='WideFences']
if PO:
    q=np.concatenate([G[k] for k in PO]).reshape(-1,36,3); c=q.mean(1)[:,[0,2]]; lo,hi=q[:,:,1].min(1),q[:,:,1].max(1); g=np.maximum(ST.at(c)[0],OO.at(c)[0]); L=np.hypot(*(np.diff(c,axis=0)).T); j=np.nonzero((L[1:]<2.6)&(L[:-1]<2.6))[0]; k=np.abs(hi[j]-2*hi[j+1]+hi[j+2]); f_=lo-g; b=(f_>-.1)|(hi-g<.40)|(hi-g>1.35); say('rails',(k>.12).any() or b.mean()>.01,'%d posts; sharpest bend between three %.1f in%s; feet in the air, or tops under 16 or over 53 in: %d%s'%(len(c),k.max()*39.4,' at '+lap(c[j[k.argmax()]+1]),b.sum(),' at '+', '.join(sorted({lap(x) for x in c[b]})[:8]) if b.any() else ''))
# 13 the edge between grass and soil: a line along the road, no saw teeth
def edges_(m):
    e={}
    for p in d['parts']:
        if p['m']!=m: continue
        v=np.round(np.array(p['v'],float).reshape(-1,3)[:,[0,2]],2); t=np.array(p['t']).reshape(-1,3)
        for a,b in ((0,1),(1,2),(2,0)):
            for x,y in zip(v[t[:,a]],v[t[:,b]]): k=tuple(sorted((tuple(x),tuple(y)))); e[k]=e.get(k,0)+1
    return {k for k,n in e.items() if n==1}
if d.get('wild'):
    ee=np.array(sorted(edges_('verge')&edges_('floor')))
    if len(ee):
        L=np.linalg.norm(ee[:,1]-ee[:,0],axis=1); ee,L=ee[L>.05],L[L>.05]; u=(ee[:,1]-ee[:,0])/L[:,None]; c=ee.mean(1); from scipy.spatial import cKDTree as KD_; i=np.clip(KD_(wp[:,[0,2]]).query(c)[1],1,len(wp)-2); a=wp[i+1][:,[0,2]]-wp[i-1][:,[0,2]]; a/=np.linalg.norm(a,axis=1)[:,None]; x=np.abs((a*u).sum(1))<.7; say('edge of the grass',L[x].sum()>.05*L.sum(),'%.1f %% of its %.0f m runs across the road%s'%(100*L[x].sum()/L.sum(),L.sum(),', first at '+', '.join(sorted({lap(q) for q in c[x]})[:6]) if x.any() else ''))
if d.get('wild'):
    q=np.concatenate([np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)[:,:,[0,2]] for p in d['parts'] if p['m']=='verge']); c=q.mean(1); PV=shapely.union_all([shapely.make_valid(shapely.Polygon(t)) for p in d['parts'] if p['m'] in ('asphalt','gravel','sand') for t in np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)[:,:,[0,2]]]); e=shapely.distance(shapely.points(c),PV); ar=np.abs((q[:,1,0]-q[:,0,0])*(q[:,2,1]-q[:,0,1])-(q[:,1,1]-q[:,0,1])*(q[:,2,0]-q[:,0,0]))/2; w=e>3.; say('width of the grass',ar[w].sum()>.02*ar.sum(),'%.0f of %.0f m2 lie further than 10 ft from the pavement%s'%(ar[w].sum(),ar.sum(),' at '+', '.join(sorted({lap(x) for x in c[w]})[:8]) if w.any() else ''))
PF=sys.argv[2]+'.plants'
if os.path.exists(PF):
    # the plants stand on the ground one sees: root against the laid land, small ones (under 1.2 m) and all
    q=[l.split() for l in open(PF)]; X=np.array([[float(a) for a in l[:4]] for l in q]); nm=np.array([l[4] for l in q]); kf=[k for k in G if k[0].startswith('SideRoad_W') and ('Floor' in k[0] or 'KerbLand' in k[0])]; top_=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in kf])); y,_=top_.at(X[:,[0,2]])
    all_=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in G if k[0].startswith(('SideRoad_','GroundN','RoadEdge','Bank'))])); y=np.where(y>-1e8,np.maximum(y,all_.at(X[:,[0,2]])[0]),y)      # at the rim the land dips under the stage's own ground: the uppermost of both
    on=(y>-1e8)&(X[:,3]>.05)&~np.array([bool(re.search('cliff|fence|rail|post|chasse',a,re.I)) for a in nm]); dy=X[:,1]-y; sm=on&(X[:,3]<1.2); bur=sm&(dy<-.6*X[:,3]-.03); air=on&(dy>.12)
    say('plants stand on the laid land',bur.sum()>.05*max(sm.sum(),1) or air.sum()>.01*max(on.sum(),1),'%d on it, %d under 1.2 m tall: %d of those more than half in the ground, root %.2f m (middle) against it; %d in the air%s'%(on.sum(),sm.sum(),bur.sum(),float(np.median(dy[sm])) if sm.any() else 0,air.sum(),' at '+', '.join('%.0f,%.0f %s %.2f m'%(X[j,0],X[j,2],nm[j],dy[j]) for j in np.nonzero(air)[0][::max(1,air.sum()//12)][:12]) if air.any() else ''))
ROCK=[k for k in G if k[0].startswith('SideRoad_W') and any(w in k[1].split('_',1)[-1] for w in ('Bank','Rock','Cut'))]
if d.get('wild') and ROCK:
    R=np.concatenate([G[k] for k in ROCK]); R=R[soup.up(R)]; u=unary_union([shapely.Polygon(t).buffer(.02) for t in R[:,:,[0,2]]])
    A3=np.linalg.norm(np.cross(R[:,1]-R[:,0],R[:,2]-R[:,0]),axis=1)/2; nn=np.cross(R[:,1]-R[:,0],R[:,2]-R[:,0]); sl=np.degrees(np.arccos(np.clip(np.abs(nn[:,1])/np.linalg.norm(nn,axis=1),0,1))); c=R.mean(1)[:,[0,2]]; w=[]
    for g in getattr(u,'geoms',[u]):
        i_=shapely.contains_xy(g.buffer(.05),c[:,0],c[:,1])
        if A3[i_].sum()>2 and ((sl[i_]*A3[i_]).sum()/A3[i_].sum()<56 or sl[i_].max()<61 or A3[i_].sum()<240): w.append('%s (%.0f m2, %.0f deg)'%(lap(np.array(g.centroid.coords[0])),A3[i_].sum(),(sl[i_]*A3[i_]).sum()/A3[i_].sum()))
    say('rock only where no earth holds',len(w)>0,'%d faces of rock, %d too flat for it%s'%(len(getattr(u,'geoms',[u])),len(w),': '+', '.join(w[:10]) if w else ''))
print('CHECKS '+('PASSED' if not fails else f'{fails} FAILED'))
