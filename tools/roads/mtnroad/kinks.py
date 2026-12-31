# WHERE DOES A LINE TURN A CORNER? Reads lines_<stage>.txt (Editor/MtnLineDump.cs: every line as it is drawn) and lists the places where a painted line
# changes its direction by more than 2 degrees within 10 ft, over and above the bend it lies in (the median of the 4 to 12 m before
# and after, and at least 2 degrees and a third of the whole more than 2.5 to 4 m beside it: the top of a round hairpin is no corner).
#   A  along the race road: middle, left and right edge line, read as one line each through the lap's strip and the laid stretches
#   B  every painted stripe's outline by itself: laid stretches and side roads
# kinks.py <folder> <stage[,stage..]> [_eased]        -> list on the screen, kinks_<stage><_eased>.txt beside the dump
import sys,math,numpy as np,collections
D=sys.argv[1].rstrip('/')+'/'; IDS=sys.argv[2].split(','); EX=sys.argv[3] if len(sys.argv)>3 else ''; LIM=2.; ST=.5; HALF3=3      # 3 steps of 0.5 m each way = 10 ft
def read(f):
    L=open(f).read().split('\n'); _,n,sp,w=L[0].split(); n=int(n); W=[]; M=[]; i=1; other=collections.Counter()
    while i<len(L) and L[i].startswith('w '): W.append([float(x) for x in L[i].split()[1:]]); i+=1
    while i<len(L):
        p=L[i].split()
        if not p: i+=1; continue
        if p[0]=='other': other[p[1]]+=1; i+=1; continue
        assert p[0]=='mesh',L[i]; t=int(p[4]); i+=1; T=None
        if p[5]=='1': T=np.array([x.split() for x in L[i:i+3*t]],float).reshape(-1,3,5); i+=3*t
        M.append((p[1],p[3],T,t))
    return np.array([r[:6] for r in W]),([r[6:] for r in W] if len(W[0])>6 else None),float(sp),float(w),M,other
class Lap:
    def __init__(s,W,sp):
        s.P=W[:,[0,2]]; s.y=W[:,1]; s.T=W[:,[3,5]]/np.linalg.norm(W[:,[3,5]],axis=1,keepdims=True); s.sp=sp; s.n=len(W); s.loop=np.hypot(*(s.P[0]-s.P[-1]))<2.5*sp; s.len=(s.n if s.loop else s.n-1)*sp
        from scipy.spatial import cKDTree
        s.F=8; f=np.arange(0,s.n if s.loop else s.n-1+1e-9,1./s.F); s.Q,_=s.curve(f); s.K=cKDTree(s.Q)
    def curve(s,u):
        # round, not the waypoints' polygon: Catmull-Rom like the ribbon itself; station = waypoint index x spacing
        i=np.floor(u).astype(int); i=i if s.loop else np.clip(i,0,s.n-2); k=(u-i)[...,None]; w=(lambda j:j%s.n) if s.loop else (lambda j:np.clip(j,0,s.n-1)); a,b,c,d=(s.P[w(i+j)] for j in(-1,0,1,2))
        if not s.loop: a=np.where((i==0)[...,None],2*b-c,a); d=np.where((i>=s.n-2)[...,None],2*c-b,d)
        return .5*(2*b+(c-a)*k+(2*a-5*b+4*c-d)*k*k+(3*b-a-3*c+d)*k**3),.5*((c-a)+2*(2*a-5*b+4*c-d)*k+3*(3*b-a-3*c+d)*k*k)
    def at(s,m):
        c,t=s.curve(np.asarray(m,float)/s.sp); t=t/np.linalg.norm(t,axis=-1,keepdims=True); return c,t,np.stack([t[...,1],-t[...,0]],-1)
    def of(s,q):
        d,i=s.K.query(q); m=i*s.sp/s.F
        for _ in range(9): c,t,r=s.at(m); m=m+np.clip(((q-c)*t).sum(-1),-4,4)*.8
        c,t,r=s.at(m); v=((q-c)*r).sum(-1); return (m%s.len if s.loop else np.clip(m,0,s.len)),v
def turns(X):
    # X points 0.5 m apart -> (corner within 10 ft, what is over the bend round it), degrees
    n=len(X); a=np.full(n,np.nan)
    if n<2*HALF3+1: return a,np.zeros(n)
    d0=X[HALF3:n-HALF3]-X[:n-2*HALF3]; d1=X[2*HALF3:]-X[HALF3:n-HALF3]; a[HALF3:n-HALF3]=np.degrees(np.arctan2(d0[:,0]*d1[:,1]-d0[:,1]*d1[:,0],(d0*d1).sum(1)))
    o=np.zeros(n); off=[k*q for q in range(8,25,2) for k in(-1,1)]; S=np.full((len(off),n),np.nan)
    for j,q in enumerate(off):
        if q>0: S[j,:max(n-q,0)]=a[q:]
        elif n+q>0: S[j,-q:]=a[:n+q]
    c=(~np.isnan(S)).sum(0); ok=(c>=6)&~np.isnan(a); m=np.zeros(n)
    if ok.any(): m[ok]=np.nanmedian(S[:,ok],axis=0)
    o[ok]=a[ok]-m[ok]
    # a corner, not the top of a round bend: 2.5 to 4 m on either side the line turns much less than here (a third of the turn at least is in the corner itself)
    N=np.full((8,n),np.nan)
    for j,q in enumerate((5,6,7,8)): N[j,:max(n-q,0)]=a[q:]; N[j+4,q:]=a[:n-q] if n>q else []
    side=np.stack([np.nanmean(np.where(np.isnan(N[:4]),0,N[:4]),0),np.nanmean(np.where(np.isnan(N[4:]),0,N[4:]),0)]); big=np.where(a>0,side.max(0),side.min(0)); c=a-big; round_=(np.abs(c)<LIM)|(c*a<0)|(np.abs(c)<np.abs(a)/3)
    o[round_&~np.isnan(a)]=0; return a,o
def runs(o,gap):
    k=np.flatnonzero(np.abs(o)>LIM); g=[]
    for i in k:
        if g and i-g[-1][-1]<=gap: g[-1].append(i)
        else: g.append([i])
    return [max(q,key=lambda i:abs(o[i])) for q in g]
def raceline(lap,half,M,flags):
    N=int(lap.len/ST)+(0 if lap.loop else 1); A={k:np.full(N,np.nan) for k in 'YLR'}; ring=np.zeros(N,bool)
    def put(a,s0,v0,s1,v1,mark=False):
        for x0,y0,x1,y1 in zip(s0,v0,s1,v1):
            if lap.loop:
                if x1<x0-lap.len/2: x1+=lap.len
                elif x0<x1-lap.len/2: x0+=lap.len
            if x1<x0: x0,y0,x1,y1=x1,y1,x0,y0
            if x1-x0>12 or abs(y0)>6 or abs(y1)>6: continue
            k=np.arange(math.ceil(x0/ST-1e-3),int((x1+1e-3)/ST)+1)
            if len(k)==0: continue
            kk=k%N if lap.loop else k[k<N]; a[kk]=np.interp(k[:len(kk)]*ST,[x0,x1],[y0,y1])
            if mark: ring[kk]=True
    for nm,mat,T,t in M:
        if nm!='Road' or T is None: continue
        rows=collections.defaultdict(dict); seg=set()
        for tr in T:
            v=np.round(tr[:,4],4); 
            for q in tr: rows[round(q[4],4)][round(q[3],2)]=q[[0,2]]
            a,b=sorted(set(v))[0],sorted(set(v))[-1]; seg.add((a,b))
        for key,u in (('Y',.5),('L',None),('R',None)):
            P0=[];P1=[]
            for a,b in seg:
                if not all(x in rows[a] and x in rows[b] for x in((.5,) if u else (0.,.5) if key=='L' else (.5,1.))): continue       # (0.08: the edge line taken off there)
                f=(half-.065)/half; g=lambda r:r[.5] if u else r[.5]+(r[0.]-r[.5])*f if key=='L' else r[.5]+(r[1.]-r[.5])*f; P0.append(g(rows[a])); P1.append(g(rows[b]))
            if P0: s0,v0=lap.of(np.array(P0)); s1,v1=lap.of(np.array(P1)); c0=0 if u else half-.065; k=(np.abs(np.abs(v0)-c0)<1)&(np.abs(np.abs(v1)-c0)<1); put(A[key],s0[k],v0[k],s1[k],v1[k],key=='Y')
    if flags is None: return A,ring,[]
    fl=np.array([f[0] for f in flags]); J=[(i if fl[i] else i+1)*lap.sp for i in range(lap.n-(0 if lap.loop else 1)) if (fl[i]!=0)!=(fl[(i+1)%lap.n]!=0)]
    X={'y':collections.defaultdict(list),'w':collections.defaultdict(list)}
    for nm,mat,T,t in M:
        if T is None or not nm.startswith('SideRoad_W') or 'SidePaint' not in mat: continue
        s,v=lap.of(T[:,:,[0,2]].reshape(-1,2)); s=s.reshape(-1,3); v=v.reshape(-1,3)
        for q in np.flatnonzero((np.abs(v)<15).all(1)&(np.ptp(s,1)<30)):
            c='y' if T[q,0,3]>.25 else 'w'
            for k in range(math.ceil(s[q].min()/ST),int(s[q].max()/ST)+1):
                h=[]
                for a,b in((0,1),(1,2),(2,0)):
                    x0,x1=s[q,a]-k*ST,s[q,b]-k*ST
                    if x0*x1<=0 and abs(x0-x1)>1e-6: h.append(v[q,a]+(v[q,b]-v[q,a])*x0/(x0-x1))
                if h: X[c][k%N].append((min(h),max(h)))
    for d in X.values():
        for k in d:
            u=[]
            for a,b in sorted(d[k]):
                if u and a<u[-1][1]+.02: u[-1][1]=max(u[-1][1],b)
                else: u.append([a,b])
            d[k]=u
    idx=(lambda k:k%N) if lap.loop else (lambda k:min(max(k,0),N-1))
    for j in J:
        j0=round(j/ST)
        for w in(1,-1):
            if ring[idx(j0+2*w)]: continue
            for key,c in(('Y','y'),('L','w'),('R','w')):
                a=A[key]; last=a[idx(j0)]; sl=0.; blank=0
                if np.isnan(last): continue
                for q in range(1,int(3000/ST)):
                    k=idx(j0+q*w)
                    if ring[k] and q>8: break
                    want=last+sl*(blank+1); got=None; l=X[c].get(k,[]); e=[abs((x+y)/2-want) for x,y in l]
                    if e and min(e)<.5+.05*blank:
                        x0,x1=l[int(np.argmin(e))]
                        if c=='y':
                            for x,y in l:
                                if (x>x1-.01 and y<x0+.8) or (y<x0+.01 and x>x1-.8): x0,x1=min(x0,x),max(x1,y)
                        got=(x0+x1)/2
                    if got is None:
                        blank+=1
                        if blank>24: break
                        continue
                    sl+=.35*(min(max((got-last)/(blank+1),-.25),.25)-sl)
                    for m in range(1,blank+1): a[idx(j0+(q-blank-1+m)*w)]=last+(got-last)*m/(blank+1)
                    a[k]=got; last=got; blank=0
    return A,ring,J
def outlines(M):
    # the stripes' outlines as open lines: edges that belong to one triangle, joined where they go on straight (under 45 degrees)
    for col in 'yw':
        tri=[(nm,T) for nm,mat,T,t in M if T is not None and nm.startswith('SideRoad_') and 'aint' in mat]
        if not tri: continue
        V=np.vstack([T[(T[:,0,3]>.25)==(col=='y')][:,:,[0,2]].reshape(-1,2) for nm,T in tri]); tag=np.concatenate([[nm]*(3*int(((T[:,0,3]>.25)==(col=='y')).sum())) for nm,T in tri])
        if len(V)==0: continue
        key,inv=np.unique(np.round(V,2),axis=0,return_inverse=True); inv=inv.reshape(-1,3); name={}
        for i,k in enumerate(inv.ravel()): name.setdefault(k,tag[i])
        cnt=collections.Counter(); 
        for a,b,c in inv:
            for p,q in((a,b),(b,c),(c,a)):
                if p!=q: cnt[(min(p,q),max(p,q))]+=1
        adj=collections.defaultdict(list)
        for (p,q),c in cnt.items():
            if c==1: adj[p].append(q); adj[q].append(p)
        used=set()
        def go(p,q):
            line=[p,q]
            while True:
                d=key[line[-1]]-key[line[-2]]; best=None
                for r in adj[line[-1]]:
                    e=(min(line[-1],r),max(line[-1],r))
                    if r==line[-2] or e in used: continue
                    f=key[r]-key[line[-1]]; c=(d@f)/max(np.linalg.norm(d)*np.linalg.norm(f),1e-9)
                    if c>.7 and (best is None or c>best[0]): best=(c,r,e)
                if best is None: return line
                used.add(best[2]); line.append(best[1])
        for (p,q),c in list(cnt.items()):
            if c!=1 or (p,q) in used or np.linalg.norm(key[p]-key[q])<.3: continue
            used.add((p,q)); l=go(q,p)[::-1]; l=l[:-1]+go(p,q)[1:] if len(l)>1 else go(p,q)
            P=key[l]; d=np.hypot(*np.diff(P,axis=0).T); keep=np.concatenate([[True],d>1e-3]); P=P[keep]; m=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(P,axis=0).T))])
            if m[-1]<6: continue
            g=np.arange(0,m[-1],ST); yield col,name[p],np.stack([np.interp(g,m,P[:,0]),np.interp(g,m,P[:,1])],1)
for id in IDS:
    W,flags,sp,w,M,other=read(D+f'lines_{id}{EX}.txt'); lap=Lap(W,sp); out=[]; say=lambda t:(out.append(t),print(t))
    A,ring,J=raceline(lap,w/2,M,flags); say(f'{id}{EX}: {lap.len:.0f} m, {"loop" if lap.loop else "with ends"}, joints of laid stretches at '+(', '.join('%.0f'%j for j in J) or 'none'))
    s=np.arange(len(A['Y']))*ST; C,t,r=lap.at(s); nA=0
    for key,nm in(('Y','middle'),('L','left line'),('R','right line')):
        X=C+r*A[key][:,None]; X=np.vstack([X[-40:],X,X[:40]]) if lap.loop else X; a,o=turns(X)
        if lap.loop: a,o=a[40:-40],o[40:-40]
        nA+=sum(1 for k in runs(o,20) if ring[k] or any(abs(s[k]-j)<12 for j in J))      # (inside a laid stretch list B reads every line by itself)
        for k in [k for k in runs(o,20) if ring[k] or any(abs(s[k]-j)<12 for j in J)]: say(f'  A {s[k]:7.1f} m  {nm:10} {abs(o[k]):4.1f} deg within 10 ft over its bend ({a[k]:+.1f} in all), {A[key][k]:+.2f} m from the race line'+(', JOINT' if any(abs(s[k]-j)<12 for j in J) else ''))
        for j in J:
            k=int(round(j/ST)); q=[abs(x) for x in o[max(k-24,0):k+25]]; b=[x for x in np.abs(np.diff(X[(k if not lap.loop else k+40)-24:(k if not lap.loop else k+40)+25],axis=0)).sum(1)]
            if q: say(f'    joint {j:.0f} m, {nm}: at most {max(q):.1f} deg within 12 m of it'+('' if not np.isnan(A[key][max(k-24,0):k+25]).any() else ' (the line is not there all the way)'))
    B=[]
    for col,nm,X in outlines(M):
        a,o=turns(X)
        for k in runs(o,20): sx,v=lap.of(X[k][None]); B.append((float(sx[0]),float(v[0]),col,nm,abs(o[k])))
    B.sort(); g=[]
    for b in B:
        if g and b[0]-g[-1][-1][0]<4 and abs(b[1]-g[-1][-1][1])<3 and b[3]==g[-1][-1][3]: g[-1].append(b)
        else: g.append([b])
    for q in g: m=max(q,key=lambda b:b[4]); say(f'  B {m[0]:7.1f} m  {m[1]:+6.1f} m  {"yellow" if m[2]=="y" else "white":6} {m[4]:5.1f} deg  {m[3]}  ({len(q)} outlines)')
    say(f'{id}{EX}: A {nA}, B {len(g)}'); open(D+f'kinks_{id}{EX}.txt','w').write('\n'.join(out)+'\n')
