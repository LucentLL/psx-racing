# what every trace of a small junction needs (readings are map places off the north-up photo views of ../mapview.py, or distances from the lap)
import numpy as np
from scipy.ndimage import gaussian_filter1d
from yframe import toY,Yf,st,OFF
def view(m,w,h,ppm):      # the pixel reader of a view made with "mapview.py <stage> <out> <m> <w> <h> <ppm>"; m = lap metre or (x,z)
    c=np.array(m,float) if np.ndim(m) else st.at(np.array([float(m)]))[0]; x0,z1=c[0]-w/2,c[1]+h/2; return lambda *p: [(x0+x/ppm,z1-y/ppm) for x,y in p]
def lap(t0,t1,v,h=4.): t=np.arange(t0,t1+(.1 if t1>t0 else -.1),h if t1>t0 else -h); return [tuple(p) for p in st.at(t)+st.right(t)*(np.interp(t,*np.array(v,float).T)[:,None] if np.ndim(v) else v)]
def dens(P,h=.5): P=np.array(P,float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; u=np.arange(0,d[-1]+h/2,h); return np.stack([np.interp(u,d,P[:,k]) for k in(0,1)],1)
def off_(P,o): a=np.gradient(P,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; return P+np.stack([-a[:,1],a[:,0]],1)*o
def sm_(L,sig=1.2):
    P=np.array(L,float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; u=np.arange(0,d[-1]+.25,.5); Q=np.stack([np.interp(u,d,P[:,k]) for k in(0,1)],1); n=min(int(6*sig),len(Q)-1); X=np.vstack([2*Q[0]-Q[n:0:-1],Q,2*Q[-1]-Q[-2:-n-2:-1]]); return gaussian_filter1d(X,sig*2,axis=0)[n:-n]
class Tr:      # t = Tr(i0,i1): the piece from waypoint i0 to i1; t.edges(left white, right white, yellow): lists of (lap metre, metres right of the lap)
    def __init__(s,i0,i1): s.I0,s.I1=i0,i1; s.s0,s.s1=(4.*i0 if i0<0 else float(st.s[i0])),float(st.s[i1]); s.T0,s.T1=OFF+s.s0,OFF+s.s1; s.MORE=[]; s.lt,s.lv=toY(st.at(np.arange(s.s0-4,s.s1+4,1.)))
    def edges(s,L,R,Y,wide=.42):      # paved edges a foot and a half outside the white lines
        assert np.median([b for _,b in L])<np.median([b for _,b in R]),'left and right edge changed places: left is left in driving direction'
        f=lambda K,d: [(OFF+a,b+d) for a,b in ([(K[0][0]-60,K[0][1])]+list(K)+[(K[-1][0]+60,K[-1][1])])]; s.EL,s.ER=f(L,0),f(R,0); s.CL,s.PR=f(L,-wide),f(R,wide); s.YV=f(Y,0); s.k=(L,R,Y)
    def ends(s,P,to):      # over the same 25 m as the pavement's edge (regions_j NECK): the line stays on its asphalt
        if to is None: return P
        P=np.array(P); t,v=toY(P); k=np.maximum(np.clip(1-(s.T1-t)/25.,0,1),np.clip(1-(t-s.T0)/25.,0,1) if s.I0>=0 else 0)*(np.abs(v)<8); k=k*k*(3-2*k); to=to+np.interp(t,s.lt,s.lv); m=(np.abs(v)>=8)|(t<=s.T1)&(t>=s.T0); return np.where(k[:,None]>0,Yf(t,v+(to-v)*k),P)[m]
    def white(s,L,da=None,to=None,w=.12): s.MORE.append(('w',w,da,[tuple(p) for p in s.ends(sm_(L),to)]))
    def pair(s,L,to=None): P=s.ends(sm_(L),to); [s.MORE.append(('y',.10,None,[tuple(p) for p in off_(P,o)])) for o in(-.09,.09)]
    def main(s,lgap=(),rgap=(),ygap=(),white=True):      # the race road's own three lines, with openings (a, b[, dash]) in lap metres
        for K,gaps,to in((s.k[0],lgap,-3.03),(s.k[1],rgap,3.03),(s.k[2],ygap,0.))[0 if white else 2:]:
            a=s.s0-3; cut=sorted(gaps)+[(s.s1+3,None)]
            for g in cut:
                if g[0]-a>1.: (s.pair if to==0. else s.white)(lap(a,g[0],K),**({'to':to} if to==0. else {'to':to}))
                if g[1] is None: break
                if len(g)>2: s.white(lap(g[0],g[1],K,2.),g[2]) if to!=0. else s.MORE.append(('y',.10,g[2],lap(g[0],g[1],K,2.)))
                a=g[1]
    def out(s,G):      # the names regions_j.py reads
        G.update(I0=s.I0,I1=s.I1,T0_=s.T0,T1_=s.T1,MORE=s.MORE,CL=s.CL,PR=s.PR,YV=s.YV,EL=s.EL,ER=s.ER)
        for n in 'YEL WHITE BAR CROSS LADDER BIKES WALKL WALKR WALKC OVER OVERR GRAVEL CURBED MAP MASTS OPENG ISLANDS FENCES DROP'.split(): G.setdefault(n,[])
        x=np.array([p for p in st.P[max(s.I0,0):s.I1+1]]); G.setdefault('NOCURB',[(x[:,0].min()-300,x[:,0].max()+300,x[:,1].min()-300,x[:,1].max()+300)]); G.setdefault('EASE',12.); G.setdefault('TRIM',(6.,6.)); G.setdefault('ARMS',{}); G.setdefault('FAR',{}); G.setdefault('GOES',{})
def rel(P,step=3.): t,v=toY(dens(P)); k=np.argsort(t); t,v=t[k]-OFF,v[k]; q=np.arange(t[0],t[-1],step); return [(float(a),float(b)) for a,b in zip(q,gaussian_filter1d(np.interp(q,t,v),1.,mode='nearest'))]      # a line read in the view -> (lap metre, metres right of the lap)
def mid(L,R): L,R=np.array(L),np.array(R); m=np.arange(max(L[0,0],R[0,0]),min(L[-1,0],R[-1,0]),3.); return [(float(a),float(b)) for a,b in zip(m,(np.interp(m,*L.T)+np.interp(m,*R.T))/2)]      # no yellow to be read: the middle
def auto(m0,m1,step=6.,H=9.,lo=2.3,hi=4.7,yel=True):      # the race road's yellow line and its two paved edges measured on the photo: colour across the road, the middle of 6 m along it. The edges are searched from the YELLOW line, not from the lap: the real
    # road swings up to 1.5 m to either side of it (12-29: Mount Mitchell 3,750 m, the left edge 6 ft off, the middle 2.6 ft). Where a side place opens (or a shadow hides the edge) the half width runs on from the places before and behind
    from yframe import ST,SHF; q=np.arange(m0,m1+.1,step); Y=[]; SA=[]
    for m in q:
        s=np.arange(m-3,m+3,.1); v=np.arange(-H,H+.01,.08); P,r=ST.frame(st,s); I=ST.sample(st,P[:,None,0]+r[:,None,0]*v+SHF[0],P[:,None,1]+r[:,None,1]*v+SHF[1],12).astype(float); d=np.median(I[...,0],0)-np.median(I[...,2],0); sat=gaussian_filter1d(d,2)
        side=np.maximum(np.interp(v-.55,v,sat),np.interp(v+.55,v,sat)); pk=np.where(np.abs(v)<1.9,gaussian_filter1d(d,1)-side,-99.); Y.append(v[pk.argmax()] if yel and pk.max()>4 else np.nan); SA.append(sat)      # a line is narrow: grass at the search's end is not
    Y=np.array(Y); k=np.isfinite(Y); smooth=lambda f: gaussian_filter1d(np.array([np.median(f[max(0,i-2):i+3]) for i in range(len(f))]),1.,mode='nearest'); c=smooth(np.interp(q,q[k],Y[k])) if k.sum()>1 else np.zeros(len(q)); o=[]
    for nm,sg in(('left',-1),('right',1)):
        e=[]
        for y,sat in zip(c,SA): w=sg*(v-y); g=np.median(sat[np.abs(w-1.6)<.5]); z=np.where((w>1.9)&(np.abs(sat-g)>12))[0]; z=z if sg>0 else z[::-1]; e.append(w[z[0]] if len(z) else np.nan)
        e=np.array(e); ok=np.isfinite(e)&(e>lo)&(e<hi); near=np.isfinite(e)&(e<=lo)
        if near.mean()>.3: print('FAIL auto: the %s edge seems nearer than %.1f m to the yellow line at %d of %d places: read it by hand'%(nm,lo,near.sum(),len(q)))
        assert ok.sum()>1,('no edge found',nm,e.round(1)); h=smooth(np.interp(q,q[ok],e[ok])); o.append(list(zip(q.tolist(),(c+sg*h).tolist()))); print('  %s edge seen at %d of %d places, half width %.1f to %.1f m'%(nm,ok.sum(),len(q),h.min(),h.max()))
    o.append(list(zip(q.tolist(),c.tolist()))); print('  yellow seen at %d of %d places, %.1f to %.1f m from the lap'%(k.sum(),len(q),c.min(),c.max())); return tuple(o)
def auto_lap(m0,m1,step=6.,H=9.,lo=2.5,hi=4.7,yel=True):      # the earlier measurement, searched from the lap: kept for the pieces that were laid with it and do not differ (edgeagain.py). The race road's paved edges and its yellow line measured on the photo: colour across the road, the middle of 6 m along it; where a side place opens the edge runs straight on
    from yframe import ST,SHF; q=np.arange(m0,m1+.1,step); L=[];R_=[];Y=[]
    for m in q:
        s=np.arange(m-3,m+3,.1); v=np.arange(-H,H+.01,.08); P,r=ST.frame(st,s); I=ST.sample(st,P[:,None,0]+r[:,None,0]*v+SHF[0],P[:,None,1]+r[:,None,1]*v+SHF[1],12).astype(float); d=np.median(I[...,0],0)-np.median(I[...,2],0); sat=gaussian_filter1d(d,2); mid=np.abs(v)<1.6; g=np.median(sat[mid]); e=[]
        for sg in(-1,1): k=np.where((sg*v>2.2)&(np.abs(sat-g)>12))[0]; k=k if sg>0 else k[::-1]; e.append(sg*v[k[0]] if len(k) else 99.)
        L.append(e[0]); R_.append(e[1]); Y.append(v[mid][d[mid].argmax()] if yel and d[mid].max()-g>5 else np.nan)
    def fill(a,ok,sgn):
        a=np.array(a,float); ok=ok(a); assert ok.sum()>1,('no edge found',a); f=np.interp(q,q[ok],a[ok]); f=np.array([np.median(f[max(0,i-2):i+3]) for i in range(len(f))]); return list(zip(q.tolist(),(sgn*gaussian_filter1d(f,1.,mode='nearest')).tolist()))
    good=lambda a: (a>lo)&(a<hi)
    for n_,a_ in(('left',L),('right',R_)):      # the road lies beside the lap: the search ends at its limits and returns them as if they were the road (12-29, Lake Lure marina: 1.4 m off all along, seen on the plan only)
        b_=np.array(a_,float); k_=np.isfinite(b_)&(b_<90)&~good(b_)
        if k_.mean()>.3: print('FAIL auto: the %s edge lies outside %.1f to %.1f m at %d of %d places (middle %.1f m): read it by hand'%(n_,lo,hi,k_.sum(),len(b_),np.median(b_[k_])))
    o=fill(L,good,-1),fill(R_,good,1),(fill(Y,lambda a:np.isfinite(a)&(np.abs(a)<1.),1) if np.isfinite(Y).sum()>1 else [(m0,0.),(m1,0.)])
    print('measured edges, left',[round(b,1) for a,b in o[0]],'right',[round(b,1) for a,b in o[1]],'yellow',[round(b,1) for a,b in o[2]]); return o
def between(a,b,side,v=1.): t,_=toY(np.array([a,b],float)); return lap(t[0]-OFF,t[1]-OFF,side*v,2.)      # points inside the race road from beside a to beside b
class Lots:      # overlooks, pull-outs and lots along the race road: outer edge K read in the view, with a curb and a walk behind it, islands of grass or stone
    def __init__(s): s.ARMS={}; s.CURBL=[]; s.WALKC=[]; s.ISLANDS=[]; s.STONE=[]
    def add(s,name,side,K,curb=False,walk=None,w=1.):
        s.ARMS[name]=(side,list(K)+between(K[-1],K[0],side)); 
        if curb: s.CURBL.append(list(K))
        if walk: P=sm_(walk,.8); d=lambda Q: np.abs(toY(Q)[1]).mean(); o=max((off_(P,z*(.16+w/2)) for z in(-1,1)),key=d); s.WALKC.append(([tuple(p) for p in o],w/2+.1))
    def island(s,K,curb=True,stone=False):
        s.ISLANDS.append(list(K)); s.STONE+= [list(K)] if stone else []; s.CURBL+= [list(K)+[K[0]]] if curb else []
    def out(s,G): G.update(ARMS=dict(G.get('ARMS',{}),**s.ARMS),CURBL=s.CURBL,WALKC=s.WALKC,ISLANDS=s.ISLANDS,STONE=s.STONE)
