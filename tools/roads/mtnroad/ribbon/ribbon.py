# ribbon.py <road module> <out.json> [net]: a mountain road without curbs, laid from readings in its own frame: pavement with its shoulders and lay-bys, gravel, sand, every line, the land beside it on 1 m lidar, the rails, the side roads' mouths
import sys,importlib,subprocess,time
T00=time.time(); sys.path.insert(0,__import__('os').path.dirname(__file__))
from yframe import *
from refine import refine
from scipy.interpolate import CubicSpline as _CS
D=importlib.import_module(sys.argv[1]); OUT=sys.argv[2]; NET=sys.argv[3:]
LIFT=.12; BAND=14.; HW=3.35; I0,I1=D.I0,D.I1
WP=np.load(W+f'climb/wp_{D.PRE}.npy'); bk=json.load(open(W+f'climb/{D.PRE}_bank.json')); SS=st.s
_wt,_wv=toY(WP[:,[0,2]]); T0,T1=_wt[I0],_wt[I1]; V0,V1=_wv[I0],_wv[I1]; k_=np.arange(I0,I1+1)
def kn(K,t): K=np.array(K,float); return np.interp(t,K[:,0],K[:,1])
# ---- the frame, bent onto the lap's own two rings over the last metres
EASE=18.
def ends(t): return np.clip(1-(t-T0)/EASE,0,1),np.clip(1-(T1-t)/EASE,0,1)
sm=lambda k: k*k*(3-2*k)
def pos(t,v):
    t=np.asarray(t,float); v=np.broadcast_to(np.asarray(v,float),t.shape); P=Yf(t,v); a,b=ends(t)
    for k,tE,vE,i in ((sm(a),T0,V0,I0),(sm(b),T1,V1,I1)):
        m=k>0
        if not m.any(): continue
        s=np.interp(t[m],_wt[i-9:i+10],SS[i-9:i+10]); C=st.at(s); r=st.right(s); vc=np.interp(t[m],_wt[i-9:i+10],_wv[i-9:i+10]); Q=C+r*(v[m]-vc)[:,None]; P[m]+=(Q-P[m])*k[m][:,None]
    return P
# ---- edges
raw={n:np.array(getattr(D,n),float) for n in('EL','ER','DA')}; line={}
for n in('EL','ER'):
    t_,p_,ok,off=refine(raw[n],.7); line[n]=(t_,p_); print(n,'found on %.0f %% of its length, readings off by %.2f m in the middle, %.2f at 95 %%'%(ok*100,np.median(off),np.percentile(off,95)))
t_,p_,ok,off=refine(raw['DA'],.7,along=14.,smooth=12.,least=2.); line['DA']=(t_,p_); print('DA found %.0f %%, off %.2f, 95 %% %.2f'%(ok*100,np.median(off),np.percentile(off,95)))
RW=3.03      # the lap's own white line, metres from its middle
def LN(n,t):
    t=np.asarray(t,float); p=np.interp(t,*line[n]); a,b=ends(t); s=-1 if n=='EL' else 1
    if n!='DA': p=p+(V0+s*RW-p)*sm(a); p=p+(V1+s*RW-p)*sm(b)
    return p
def yel(t): a,b=ends(np.asarray(t,float)); return V0*sm(a)+V1*sm(b)
def edge(n,t):
    t=np.asarray(t,float); p=kn(getattr(D,n),t); s=-1 if n=='PL' else 1; l=LN('EL' if s<0 else 'ER',t); p=np.minimum(p,l-.30) if s<0 else np.maximum(p,l+.30); a,b=ends(t); e=lambda V: V+s*HW
    p=np.where(a>0,p+(e(V0)-p)*sm(a),p); return np.where(b>0,p+(e(V1)-p)*sm(b),p)
def loose(n,t): g=kn(getattr(D,n),t); p=edge('PL' if n=='GL' else 'PR',t); z=np.abs(g)<.01; s=-1 if n=='GL' else 1; g=np.where(z,p,g); return np.minimum(g,p) if s<0 else np.maximum(g,p)
# ---- rows: close where the road bends or an edge moves fast
KS=gaussian_filter1d(K,4); allk=sorted({float(a) for n in('PL','PR','GL','GR','EL','ER') for a,b in getattr(D,n) if T0+.4<a<T1-.4})
MOUTHS=getattr(D,'MOUTHS',[]); rows=[T0]
while rows[-1]<T1-.05:
    t=rows[-1]; q=np.arange(t,t+4.1,.25); rad=1/max(np.abs(np.interp(q,YT,KS)).max(),1e-4); h=np.clip(math.sqrt(.12*rad),1.2,4.); h=min(h,1.3) if any(a-3<t<b for a,b in MOUTHS) else h
    j=[a for a in allk if t+.3<a<=t+h+.3]; n=j[0] if j else t+h
    if n>T1-.8: n=T1
    rows.append(float(n))
rows=np.array(rows); print('rows',len(rows),'between',round(T0,1),round(T1,1))
# ---- heights: lidar on a 1 m raster of the frame
VA=np.arange(-42.,43.,1.); TA=np.arange(math.floor(T0)-6,math.ceil(T1)+7,1.); G=Yf(np.repeat(TA,len(VA)),np.tile(VA,len(TA)))
def lidar(P,tag):
    lo,la=st.ll(P[:,0],P[:,1]); a,b=W+f'climb/{D.PRE}_{tag}_q.json',W+f'climb/{D.PRE}_{tag}_h.json'; q=[[round(x,7),round(y,7)] for x,y in zip(la,lo)]
    if not(os.path.exists(b) and os.path.exists(a) and json.load(open(a))==q):
        json.dump(q,open(a,'w')); r=subprocess.run(['node',W+'lidar.mjs',a,b]+NET,capture_output=True,text=True); assert r.returncode==0,r.stderr[-600:]; print('lidar',tag,r.stdout.strip()[-200:])
    h=np.array(json.load(open(b)),float)-st.j['baseM']; assert np.isfinite(h).all() and np.abs(h).max()<900; return h
H=lidar(G,'ras').reshape(len(TA),len(VA)); J=1+np.interp(TA,YT,KS)[:,None]*VA[None]      # J: how far the frame is from folding over there
lo,hi=np.minimum(edge('PL',TA),loose('GL',TA)),np.maximum(edge('PR',TA),loose('GR',TA)); hard=(VA[None]>=lo[:,None]+.2)&(VA[None]<=hi[:,None]-.2)
def msm(H,m,a,b): w=gaussian_filter1d(gaussian_filter1d(m.astype(float),a,0),b,1); return gaussian_filter1d(gaussian_filter1d(np.where(m,H,0.),a,0),b,1)/np.maximum(w,1e-6),w
Hp,wp=msm(H,hard,4.,1.1); d_=[]
from scipy.ndimage import map_coordinates,distance_transform_edt
ix=distance_transform_edt(wp<.02,return_distances=False,return_indices=True); Hp=Hp[tuple(ix)]; Hl=gaussian_filter1d(gaussian_filter1d(H,.7,0),.7,1)
def ras(A,t,v): return map_coordinates(A,[np.asarray(t,float)-TA[0],np.asarray(v,float)-VA[0]],order=1,mode='nearest')
off=WP[k_,1]+LIFT-ras(Hp,_wt[k_],_wv[k_]); print('lap height less the smoothed lidar on it: middle %.2f, 5 %% %.2f, 95 %% %.2f, most %.2f at lap %d'%(np.median(off),*np.percentile(off,[5,95]),np.abs(off).max(),4*k_[np.abs(off).argmax()]))
OF=gaussian_filter1d(off,2.5,mode='nearest'); offt=lambda t: np.interp(t,_wt[k_],OF)
def ring(i,v):      # height of the lap's own ring at waypoint i, v right of its middle, its edge carried on outside it
    x=np.clip(np.abs(v)/HW,0,1.); return WP[i,1]+LIFT+np.where(v<0,bk['left'][i],bk['right'][i])/1000*HW*x
def surf(t,v):
    t=np.asarray(t,float); v=np.asarray(v,float); y=ras(Hp,t,v)+offt(t); a,b=ends(t)
    for k,V,i in ((sm(a),V0,I0),(sm(b),V1,I1)):
        m=k>0
        if m.any(): y[m]+=(ring(i,v[m]-V)+(np.interp(t[m],_wt[i-9:i+10],WP[i-9:i+10,1])-WP[i,1])-y[m])*k[m]
    return y
import shapely
from shapely.geometry import Polygon,LineString
from shapely.ops import unary_union
tf=np.unique(np.concatenate([rows,np.arange(T0,T1,2.)])); OUTL=Polygon(np.vstack([pos(tf,loose('GL',tf)),pos(tf,loose('GR',tf))[::-1]])).buffer(0); PAV=Polygon(np.vstack([pos(tf,edge('PL',tf)),pos(tf,edge('PR',tf))[::-1]])).buffer(0)
# ---- side roads
src=json.load(open(R+f'Assets/PSXRacing/Art/{D.ART}/{D.PRE}_side.json'))['roads']; SR=[]
def world(p,c): O=Yf(np.array([float(c)]),0.)[0]; p=np.array(p,float); return np.stack([O[0]+(p[:,0]-540)/12-SHF[0],O[1]-(p[:,1]-432)/12-SHF[1]],1)
def lidarx(q,tag):
    o=np.array([(a,b) for a in(-1.5,0,1.5) for b in(-1.5,0,1.5)]); return np.median(lidar((q[:,None]+o[None]).reshape(-1,2),tag).reshape(-1,9),1)
for n,s in enumerate(D.SIDE):
    if 'at' in s: A=Yf(np.array([float(s['at'][0])]),s['at'][1])[0]; q=np.stack([A,Yf(np.array([float(s['out'][0])]),s['out'][1])[0]])
    else: q=world(s['px'][1],s['px'][0])
    # every 3 m along the points read, on a smooth curve
    dd=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); cs=_CS(dd,q) if len(q)>2 else None; u=np.linspace(0,dd[-1],max(2,int(round(dd[-1]/3))+1)); q=cs(u) if cs is not None else q
    if s.get('src') is not None:      # goes on along the road the map has there
        old=next(r for r in src if abs(r['st']-s['src'])<1); p=np.array(old['xz']).reshape(-1,2); E=q[-1]; d=np.hypot(*(p-E).T); k0=int(d.argmin()); a=(q[-1]-q[-2])/np.linalg.norm(q[-1]-q[-2]); k=[i for i in range(k0,len(p)) if d[i]>10 and (p[i]-E)@a>4]; 
        if k:
            z_=p[k[0]:]; tt=(z_[1]-z_[0])/np.linalg.norm(z_[1]-z_[0]) if len(z_)>1 else a; L=np.linalg.norm(z_[0]-E); m_=max(3,int(round(L/3))); x_=np.linspace(0,1,m_+1)[1:-1][:,None]
            q=np.vstack([q,(2*x_**3-3*x_**2+1)*E+(x_**3-2*x_**2+x_)*a*L+(-2*x_**3+3*x_**2)*z_[0]+(x_**3-x_**2)*tt*L,z_]); print('side road',n,'joined to the map road',round(s['src']),'after',round(L,1),'m, at its point',k[0],'of',len(p))
        else: print('side road',n,'does not meet the map road',s['src'],'least',round(d.min(),1))
    # it starts on the outline of the laid ground
    ln=LineString(q); ins=shapely.contains_xy(OUTL,q[:,0],q[:,1]); 
    if ins.any(): cutp=ln.difference(OUTL); cutp=max(getattr(cutp,'geoms',[cutp]),key=lambda g:g.length); q=np.array(cutp.coords)
    e0=OUTL.boundary.project(shapely.Point(*q[0])); B0=np.array(OUTL.boundary.interpolate(e0).coords[0]); print('   mouth %.2f m from the outline'%np.linalg.norm(B0-q[0])); a=(q[1]-q[0])/np.linalg.norm(q[1]-q[0]); n_=np.array([a[1],-a[0]]); back=-.1
    # a drive that leaves at a flat angle: it starts far enough in that both corners of its square end lie under the pavement, or a wedge of earth stays between the two
    while back<7. and not all(shapely.contains_xy(OUTL,*(B0-a*back+n_*x)) for x in np.linspace(-.5,.5,5)*float(s['w0'])): back+=.1
    print('   starts %.1f m in'%back); q=np.vstack([B0-a*back,q[np.hypot(*(q-B0).T)>1.5]])
    t0_,v0_=toY(q[:1]); yA=float(surf(t0_,np.clip(v0_,loose('GL',t0_),loose('GR',t0_)))[0])-.132; t_q,_=toY(q); yq=lidarx(q,f's{n}')+offt(np.clip(t_q,T0,T1))-.132; dd=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); yq=gaussian_filter1d(yq,2.2,mode='nearest'); yy=yA+(yq-yA)*sm(np.clip(dd/14.,0,1)); gr=np.abs(np.diff(yy)/np.maximum(np.diff(dd),.1))
    s1=float(np.interp(t0_[0],_wt,SS)); side=1 if v0_[0]>0 else -1; print('side road',n,s['name'],'at lap %.0f'%s1,'side',side,'%.0f m long, steepest %.0f %%'%(dd[-1],gr.max()*100))
    SR.append(dict(st=s1,side=side,angle=90.,cls=s['cls'],name=s['name'],ref='',w=float(s['w']),w0=float(s['w0']),gravel=s['gravel'],centre=0,edge=0,stop=0,through=0,oneway=0,st2=-1.,side2=0,cont=3,lenM=float(dd[-1]),meet=0,bridges=[],xz=[round(float(q_),2) for q_ in q.ravel()],y=[round(float(q_),3) for q_ in yy]))
def rimy(P):      # the pavement's height at the point of its outline nearest to a place outside it
    b=OUTL.exterior; p_=shapely.points(P); e=shapely.get_coordinates(shapely.line_interpolate_point(b,shapely.line_locate_point(b,p_))); t,v=toY(e); t=np.clip(t,T0,T1); return surf(t,np.clip(v,loose('GL',t),loose('GR',t)))
# the land gives way to them: level with a side road to 1.6 m past its edges, then no steeper than 37 degrees up or down to the hill as it is
def giveway(P,t,v,h):
    P=np.asarray(P,float); h=np.array(h,float)
    for r in SR:
        q=np.array(r['xz']).reshape(-1,2); y=np.array(r['y']); ln=LineString(q); p_=shapely.points(P); d=shapely.distance(ln,p_); m=d<14.
        if not m.any(): continue
        s_=shapely.line_locate_point(ln,p_[m]); cum=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); own=np.interp(s_,cum,y)+.132-.015*np.minimum(d[m],r['w']/2); tt=np.clip(np.asarray(t,float)[m],T0,T1); ed_=rimy(P[m]); sd_=shapely.distance(OUTL,p_[m]); w=sm(np.clip((sd_-.4)/9.6,0,1)); ys=ed_+(own-ed_)*w-.12
        hw=r['w0']/2+(r['w']/2-r['w0']/2)*sm(np.clip(s_/16,0,1)); e=np.maximum(d[m]-hw-1.6,0)*.75; h[m]=np.clip(h[m],ys-e,ys+e)
    return h
# ---- the land beside: 14 m, less where the bend's inside would fold over
def reach(s): return np.array([ (min(BAND,max(3.,.74/max(1e-4,(-s*KS[(YT>t-7)&(YT<t+7)]).max())-abs(e))) if (-s*KS[(YT>t-7)&(YT<t+7)]).max()>0 else BAND) for t,e in zip(rows,(np.maximum(loose('GR',rows),0) if s>0 else np.maximum(-loose('GL',rows),0)))])
RL,RR=gaussian_filter1d(np.minimum(reach(-1),BAND),1.5),gaussian_filter1d(np.minimum(reach(1),BAND),1.5); print('land beside: left %.1f to %.1f m, right %.1f to %.1f m'%(RL.min(),RL.max(),RR.min(),RR.max()))
LF=np.array([.05,.16,.29,.45,.64,.82,1.])
VX=[];VY=[];VT=[];VV=[];VW=[]; n_=0
def addv(t,v,y,w=0.):
    global n_
    v=np.atleast_1d(np.asarray(v,float)); t=np.full(len(v),float(t)); VX.append(pos(t,v)); VY.append(np.broadcast_to(y,v.shape).copy()); VT.append(t); VV.append(v); VW.append(np.broadcast_to(w,v.shape).copy()); n_+=len(v); return np.arange(n_-len(v),n_)
def railoff(s,t,e):      # how far from the edge of the ground laid at t a rail stands on that side (0: none within 4 m)
    o=[abs(np.interp(t,*np.array(q,float).T)-e) for q in D.RAILS if q[0][0]-1<=t<=q[-1][0]+1 and np.sign(q[0][1])==s and (np.interp(t,*np.array(q,float).T)-e)*s>-.6]; o=[x for x in o if x<4.]; return max(min(o),.35) if o else 0.
SEC=[]
for r,t in enumerate(rows):
    pl,pr,gl,gr=(float(f(n,np.array([t]))[0]) for f,n in((edge,'PL'),(edge,'PR'),(loose,'GL'),(loose,'GR'))); y0=float(yel(np.array([t]))[0]); el,er=(float(LN(n,np.array([t]))[0]) for n in('EL','ER'))
    c={pl,pr,y0}; 
    if el-pl>.8: c.add(el)
    for a,b in ((pl,el if el-pl>.8 else y0),(el if el-pl>.8 else pl,y0),(y0,pr)):
        n=int(math.ceil((b-a)/3.6)); c|={a+(b-a)*k/n for k in range(1,n)}
    c=np.array(sorted(c)); S_={'asphalt':addv(t,c,surf(np.full(len(c),t),c))}
    for nm,g,p,s in (('gl',gl,pl,-1),('gr',gr,pr,1)):
        if abs(g-p)<.02: S_[nm]=None; continue
        n=max(1,int(math.ceil(abs(g-p)/3.5))); v=np.linspace(g,p,n+1) if s<0 else np.linspace(p,g,n+1); y=surf(np.full(len(v),t),v); S_[nm]=addv(t,v,y)
    cut=1-min(t-T0,T1-t)/3.
    for nm,e,s,Rr in (('ll',gl,-1,RL[r]),('lr',gr,1,RR[r])):
        d=np.concatenate([[0],LF*Rr]); dr=railoff(s,t,e)
        if dr: d[2]=min(max(dr+.7,1.2),d[3]-.4); d[1]=d[2]*.45
        else:      # the mown strip: 8 ft on level ground, 4 ft at the foot or the edge of a steep bank
            r_=np.array([t]); up=abs(float((ras(Hl,r_,np.array([e+s*2.6]))+offt(r_))[0])-float(surf(r_,np.array([e]))[0])); d[2]=min(d[2],np.interp(up,[.5,1.3],[2.4,1.2])); d[1]=d[2]*.45
        v=e+s*d; t9=np.full(len(v),t); ye=float(surf(np.array([t]),np.array([e]))[0]); L=giveway(pos(t9,v),t9,v,ras(Hl,t9,v)+offt(t9)); y=ye+(L-ye)*sm(np.clip((d-.1)/1.5,0,1)); w=np.clip((d/Rr-.66)/.34,0,1)
        if dr: y=np.maximum(y,ye-.08*np.minimum(d,d[2])-np.maximum(d-d[2],0)*1.05)      # the posts stand on the shoulder; behind them it falls no steeper than soil
        if cut>0: w=np.maximum(w,np.clip(cut,0,1)*np.clip((d-.3)/.8,0,1))
        o=np.argsort(v); S_[nm]=addv(t,v[o],y[o],w[o])
    SEC.append(S_)
X=np.vstack(VX); Y=np.concatenate(VY); VT=np.concatenate(VT); VV=np.concatenate(VV); VW=np.concatenate(VW)
def kind(K,t): k=[b for a,b in K if a<=t]; return k[-1]
TRI={}
def zipper(a,b,key):       # triangles between two rows' runs of points, whatever their numbers
    o=[]; i=j=0; ka,kb=key(a),key(b)
    while i<len(a)-1 or j<len(b)-1:
        if j==len(b)-1 or (i<len(a)-1 and ka[i+1]<=kb[j+1]): o.append((a[i],b[j],a[i+1])); i+=1
        else: o.append((a[i],b[j],b[j+1])); j+=1
    return o
frac=lambda q: np.linspace(0,1,len(q)) if len(q)>1 else np.array([0.])
vkey=lambda q: VV[q]
for r in range(len(rows)-1):
    A,B=SEC[r],SEC[r+1]; tm=(rows[r]+rows[r+1])/2; TRI.setdefault('asphalt',[]).extend(zipper(A['asphalt'],B['asphalt'],vkey))
    for nm,e,Kk in (('gl',0,D.GLK),('gr',-1,D.GRK)):
        a,b=A[nm],B[nm]
        if a is None and b is None: continue
        a=A['asphalt'][[e]] if a is None else a; b=B['asphalt'][[e]] if b is None else b; TRI.setdefault(kind(Kk,tm),[]).extend(zipper(a,b,frac))
    for nm,s in (('ll',-1),('lr',1)):
        a,b=A[nm],B[nm]; col={x:(len(q)-1-i if s<0 else i) for q in (a,b) for i,x in enumerate(q)}      # the grass is the first two strips, from end to end: chosen by strip, never by triangle (that gave saw teeth)
        for q in zipper(a,b,frac):
            TRI.setdefault('verge' if max(col[x] for x in q)<=2 else 'floor',[]).append(q)
for k,q in TRI.items():
    q=np.array(q); P=X[q]; ar=(P[:,1,0]-P[:,0,0])*(P[:,2,1]-P[:,0,1])-(P[:,1,1]-P[:,0,1])*(P[:,2,0]-P[:,0,0]); bad=ar>1e-3; print(k,len(q),'triangles, thin',(np.abs(ar)<=1e-3).sum(),'folded over',bad.sum(),'at',np.unique(np.round(VT[q[bad][:,0]]/10)*10)[:12] if bad.any() else ''); TRI[k]=q[np.abs(ar)>1e-3]; [print('   fold',np.round(VT[x],1),np.round(VV[x],1),round(float(a_),2)) for x,a_ in zip(q[bad],ar[bad])]
# ---- paint, on the very faces of the pavement
ROWP=[(VV[s['asphalt']],X[s['asphalt']],Y[s['asphalt']]) for s in SEC]
def onmesh(t,v):
    i=int(np.clip(np.searchsorted(rows,t,side='right')-1,0,len(rows)-2)); f=(t-rows[i])/(rows[i+1]-rows[i]); o=[]
    for c,P,y in (ROWP[i],ROWP[i+1]): o.append([np.interp(v,c,P[:,0]),np.interp(v,c,P[:,1]),np.interp(v,c,y)])
    return np.array(o[0])*(1-f)+np.array(o[1])*f
import soup
FACE=soup.Top(np.concatenate([np.stack([X[TRI[k]][:,:,0],Y[TRI[k]],X[TRI[k]][:,:,1]],2) for k in ('asphalt',)]))
def onface(P):
    y,_=FACE.at(P,.004); bad=y<-1e8
    if bad.any(): y[bad]=np.interp(np.nonzero(bad)[0],np.nonzero(~bad)[0],y[~bad]) if (~bad).any() else 0
    return y
PAINT={'white':[[],[],[],0],'yellow':[[],[],[],0]}
def paint(col,f,a,b,w,o=0.):
    a,b=max(a,T0),min(b,T1)
    if b-a<.3: return
    t=np.unique(np.concatenate([[a,b],rows[(rows>a+.05)&(rows<b-.05)]])); c=f(t)+o; h=np.clip(np.gradient(c,t),-1.2,1.2) if len(t)>1 else 0; hw=w/2*np.sqrt(1+h*h); q=PAINT[col]
    fr=np.array([.17,.33,.5,.67,.83])
    for _ in range(6):      # the faces between two rows fold along their diagonals: a cut wherever the strip would leave them by more than 4 mm
        x_=(t[:-1,None]+np.diff(t)[:,None]*fr).ravel(); c_=np.interp(x_,t,c); h_=np.interp(x_,t,hw); worst=np.zeros((len(t)-1,5))
        for sg in(-1,1): 
            g=onface(np.array([onmesh(x,y)[:2] for x,y in zip(x_,c_+sg*h_)])); e=onface(np.array([onmesh(x,y)[:2] for x,y in zip(t,c+sg*hw)])); worst=np.maximum(worst,np.abs(g-np.interp(x_,t,e)).reshape(-1,5))
        add=worst.max(1)>.004
        if not add.any(): break
        x2=x_.reshape(-1,5)[np.arange(len(worst)),worst.argmax(1)][add]; t2=np.sort(np.concatenate([t,x2])); c=np.interp(t2,t,c); hw=np.interp(t2,t,hw); t=t2
    M=np.array([onmesh(x,y-z) for x,y,z in zip(t,c,hw)]+[onmesh(x,y+z) for x,y,z in zip(t,c,hw)]); M[:,2]=onface(M[:,:2]); n=len(t); k=np.arange(n-1); q[2].append(np.concatenate([np.stack([k,k+n,k+1],1),np.stack([k+1,k+n,k+n+1],1)])[:,[0,2,1]]+q[3]); q[0].append(M+np.array([0,0,.012])); q[1].append(np.concatenate([np.stack([np.zeros(n),t],1),np.stack([np.ones(n),t],1)])); q[3]+=2*n
DASH={'d':(3.05,12.19),'s':(.91,3.66)}
from refine import white,kinks
_tg=np.arange(T0,T1,.25); [kinks(_tg,LN(n,_tg),n) for n in ('EL','ER')]; kinks(*line['DA'],'DA')
def phase(f,a,b,da):      # the starts of the marks along f: the row of marks that lies on the most white, steps within 8 % of the standard one
    m,g=DASH[da]; tt,vv,W_=white(3262.,5482.); h=tt[1]-tt[0]; q=(tt>=a-g)&(tt<=b+g); t=tt[q]; j=np.clip(np.round((f(t)[:,None]+np.array([-.1,-.05,0,.05,.1])[None]-vv[0])/.05).astype(int),0,len(vv)-1); w=np.clip(np.take_along_axis(W_[q],j,1).max(1),-5,40); n=int(round(m/h)); c=np.concatenate([[0],np.cumsum(w)]); s=np.full(len(t),-1e9); s[:len(t)-n]=(c[n:]-c[:-n])[:len(t)-n]/n
    st_=np.arange(int(g*.92/h),int(g*1.08/h)+2); best=s.copy(); pr=np.full(len(t),-1); fst=t<a-g+g*1.05
    for i in range(len(t)):
        if fst[i]: continue
        k=i-st_; k=k[k>=0]
        if len(k)==0: continue
        z=best[k]-(((t[i]-t[k])/g-1)*18)**2; x=int(z.argmax()); best[i]=s[i]+z[x]; pr[i]=k[x]
    e=np.nonzero(t>t[-1]-g*1.05-m)[0]; i=int(e[best[e].argmax()]); o=[]
    while i>=0: o.append(t[i]); i=pr[i]
    o=np.array(o[::-1]); print('marks',da,'from %.0f to %.0f: %d, mean step %.2f m'%(a,b,len(o),np.diff(o).mean())); return o[(o>=a-.5)&(o<b-.3)]
def dashed(col,f,a,b,w,da):
    if da is None: return paint(col,f,a,b,w)
    for k in phase(f,a,b,da): paint(col,f,k,min(k+DASH[da][0],b),w)
for o in(-.10,.10): paint('yellow',yel,T0,T1,.10,o)
x=T0
for a,b,da in sorted(D.ELGAP)+[(T1,T1,None)]:
    paint('white',lambda t: LN('EL',t),x,a,.12); 
    if da: dashed('white',lambda t: LN('EL',t),a,b,.12,da)
    x=b
paint('white',lambda t: LN('ER',t),T0,T1,.12); dashed('white',lambda t: LN('DA',t),*D.OPEN[0],.12,'s'); dashed('white',lambda t: LN('DA',t),D.OPEN[0][1]+1.5,D.DA[-1][0],.12,'d'); dashed('white',lambda t: kn(D.DROP,t),D.DROP[0][0],D.DROP[-1][0],.12,'s')
for c,da,K_ in D.LINES:
    tt,pp,ok,of_=refine(K_,.6,along=2.5,smooth=3.); print('lay-by line from %.0f: found %.0f %%, readings off %.2f'%(K_[0][0],ok*100,np.median(of_))); kinks(tt,pp,'lay-by %.0f'%K_[0][0],5.); dashed('white' if c=='w' else 'yellow',lambda t,tt=tt,pp=pp: np.interp(t,tt,pp),K_[0][0],K_[-1][0],.12,da)
# ---- the file
CL=230.; F0,F1=I0*4.,I1*4.; J_={'from':F0,'to':F1,'cl':CL,'wild':1,'parts':[]}; tri=0
def part(name,v3,uv,w,t,c):
    global tri
    k=np.floor((c-T0)/CL).astype(int)
    for kk in np.unique(k):
        tt=t[k==kk]; ui,inv=np.unique(tt.ravel(),return_inverse=True); tri+=len(tt)
        J_['parts'].append({'k':int(kk),'m':name,'w':[round(float(q),2) for q in w[ui]] if w is not None else [],'v':[round(float(q),3) for q in v3[ui].ravel()],'u':[round(float(q),3) for q in uv[ui].ravel()],'t':[int(q) for q in inv.ravel()]})
V3=np.column_stack([X[:,0],Y,X[:,1]]); UV=np.column_stack([VV,VT])
for k in sorted(TRI): part(k,V3,UV,VW if k in('verge','floor') else None,TRI[k],VT[TRI[k]].mean(1))
for c,q in PAINT.items(): M=np.vstack(q[0]); U=np.vstack(q[1]); t=np.vstack(q[2]); part(c,M[:,[0,2,1]],U,None,t,U[t][:,:,1].mean(1))
print('triangles',tri)
# ---- the field: every 2 m within 46 m, distance to the outline (minus inside), the road's height, the ground's
import shapely
from shapely.geometry import Polygon,LineString
from shapely.ops import unary_union
b=OUTL.buffer(46).bounds; gx=np.arange(math.floor(b[0]/2),math.ceil(b[2]/2)+1); gz=np.arange(math.floor(b[1]/2),math.ceil(b[3]/2)+1); GI=np.stack(np.meshgrid(gx,gz,indexing='ij'),-1).reshape(-1,2); N=GI*2.; m=shapely.contains_xy(OUTL.buffer(46),N[:,0],N[:,1])
for i,sg,V in ((I0,-1,V0),(I1,1,V1)):
    C=st.at(SS[i]); r_=st.right(SS[i]); t_=np.array([-r_[1],r_[0]])*sg; p_=shapely.points(N); m&=~(((N-C)@t_>.01)&(shapely.distance(LineString([C-r_*3.3,C+r_*3.3]),p_)<=shapely.distance(OUTL,p_)+.1))
N=N[m]; GI=GI[m]; p_=shapely.points(N); sd=shapely.distance(OUTL.boundary,p_); sd=np.where(shapely.contains_xy(OUTL,N[:,0],N[:,1]),-sd,sd)
tn,vn=toY(N); tn=np.clip(tn,T0,T1); gl_,gr_=loose('GL',tn),loose('GR',tn); vc=np.clip(vn,gl_,gr_); ry=surf(tn,vc)-LIFT; _o=(sd>0)&(sd<16); ry[_o]=rimy(N[_o])-LIFT
HN=lidar(N,'nod'); gy=giveway(N,tn,vn,HN+offt(tn)); de=np.abs(vn-vc); ins=sd<0; gy=np.where(ins,ry+LIFT,ry+LIFT+(gy-ry-LIFT)*sm(np.clip((de-.1)/1.5,0,1)))
for s_ in(-1,1):
    e_=loose('GL',tn) if s_<0 else loose('GR',tn); q_=np.nonzero((sd>0)&(sd<12)&((vn-e_)*s_>0))[0]
    for i_ in q_:
        dr=railoff(s_,float(tn[i_]),float(e_[i_]))
        if dr: b_=max(dr+.7,1.2); gy[i_]=max(gy[i_],ry[i_]+LIFT-.08*min(de[i_],b_)-max(de[i_]-b_,0)*1.05)
J_['gx']=[int(q) for q in GI[:,0]]; J_['gz']=[int(q) for q in GI[:,1]]
for n,a in (('sd',sd),('ry',ry),('gy',gy)): J_[n]=[round(float(q),2) for q in a]
J_['band']=BAND; print('field nodes',len(N))
# ---- the race's tables, one value a waypoint: room left and right, middle of the way up (traffic), of the way down, of the own side
tw,vw=_wt[k_],_wv[k_]; el,er,da=LN('EL',tw),LN('ER',tw),np.interp(tw,*line['DA']); two=(tw>D.DA[0][0]+15)&(tw<D.DA[-1][0]); PLw,PRw=edge('PL',tw),edge('PR',tw)
def nar(p,l,s): return l+s*np.minimum(np.abs(p-l),1.0)      # a lay-by is no racing room: the lines and a metre
wl=np.clip(vw-nar(PLw,el,-1),2.4,14.); wr=np.clip(nar(PRw,er,1)-vw,2.4,14.); y_=yel(tw)
fl=np.where(two,(da+er)/2,(np.maximum(y_,0*y_)+np.minimum(er,y_+3.6))/2); fl=gaussian_filter1d(fl,4,mode='nearest')-vw; bk_=(y_+np.maximum(el,y_-4.4))/2-vw; ow=(y_+er)/2-vw
J_['i0']=int(I0); J_['half0']=1.6
for n,a in (('wl',wl),('wr',wr),('lf',fl-1.6),('lb',bk_+1.6),('own',ow-1.6)): J_[n]=[round(float(q),2) for q in a]
J_['noBack']=[-10.,-10.]; J_['divided']=[-10.,-10.]; J_['drop']=D.DROPPED; print('race room: left %.1f to %.1f, right %.1f to %.1f'%(wl.min(),wl.max(),wr.min(),wr.max()))
J_['roads']=SR; J_['map']=[]; J_['masts']=[]; J_['clear']=[]
fl2=lambda p: [round(float(q),2) for q in np.asarray(p).ravel()]
J_['fences']=[]
for nr,rl in enumerate(D.RAILS): a=np.array(rl,float); t=np.unique(np.concatenate([a[:,0],np.arange(a[0,0],a[-1,0],2.)])); J_['fences'].append({'kind':'rail','p':fl2(pos(t,np.interp(t,a[:,0],a[:,1]) if nr in getattr(D,'FREE',[]) else np.minimum(np.interp(t,a[:,0],a[:,1]),edge('PL',t)-.35)))})
pv=unary_union([PAV]).simplify(.03); J_['pave']=[{'p':fl2(np.array(r_.coords)[:-1])} for g in getattr(pv,'geoms',[pv]) for r_ in [g.exterior]+list(g.interiors)]
json.dump(J_,open(OUT,'w',newline=''),separators=(',',':'),allow_nan=False); print('written',OUT,os.path.getsize(OUT)//1024,'kB in %.0f s'%(time.time()-T00))
