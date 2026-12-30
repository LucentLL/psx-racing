# soft_heights.py FILE OUT PROFILE.tsv [LIMIT in] [SURFACE.npz] : takes the bends out of a street's own heights (GROUND 12-30, the humps on the University City lap).
# The heights come from lidar every 10 m; where a street crosses another one's crown, or where two readings differ by a few inches, a car felt a hump. A road may bend LIMIT (1.8 in) in a chord of 16 m;
# a side street (its name ends in < or >) as a 25 mph street may, 3 in; where it bends more, its heights are smoothed there and only there (fading out within 35 m), and whatever meets it at a joint comes along by the same amount and runs out over 30 m.
# Roads: those of a lap's profile (road, station_m, piece, piece_s_m). Only section RPRF changes. Run after nose_heights.py.
# The two halves of a divided street (two roads of the profile, one name, opposite ways, middles under 32 m apart, under 0.5 m off each other) first get ONE height, the mean of both, fading in and out over 40 m: the game's own rule
# (CityElevation.HoldStreetHalves) lifts the lower half to the higher one, piece by piece and back to nothing at each piece's end, and every piece had a hump of its own.
# SURFACE.npz (per road '|g' stations and '|y' heights, one row a line along the road, read from baked tiles): second pass. What the game adds itself (lifts at crossings, the fit of a side road to the through road) shows only there;
# the bend that is left in the baked surface is taken out of the stored heights the same way. No leveling of halves then, one round.
import sys,os,csv,struct,collections,numpy as np; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import county_pavement as cp; from nose_heights import rprf,enc
from scipy.ndimage import gaussian_filter1d as gf
def main(F,O,PF,LIM=1.8,SF=None):
    b=open(F,'rb').read(); N,_,E,NE=cp.read_map(F); S,p0,ln,R=rprf(b); H={e:np.array(v[0],float) for e,v in R.items()}; H0={e:v.copy() for e,v in H.items()}; LEN={}
    def length(e):
        if e not in LEN: LEN[e]=float(np.hypot(*np.diff(np.asarray(E[e]['pts'],float)[:,:2],axis=0).T).sum())
        return LEN[e]
    rd=collections.OrderedDict()
    for r in csv.DictReader(open(PF),delimiter='\t'):
        if r['piece'] and int(r['piece']) in H: rd.setdefault(r['road'],[]).append((float(r['station_m']),int(r['piece']),float(r['piece_s_m'])))
    def on(n,back):   # a divided street goes on past the end of the lap's list: up to 400 m of the same half more
        A=rd[n]; st,e,q=A[0 if back else -1]; nm0=E[e].get('name'); left=400.; X=[]
        if not nm0 or not E[e]['oneway']: return
        fw=np.median([(b[2]-a[2]) for a,b in zip(A,A[1:]) if a[1]==b[1]] or [1])>0; seen={x[1] for x in A}
        while left>0:
            L=length(e); go=(L-q if fw else q) if not back else (q if fw else L-q); m=int(go//4)
            for i in range(1,m+1): d=4.*i; X.append((st+(-d if back else d),e,q+(d if fw!=back else -d)))
            st+=-go if back else go; left-=go; nd=E[e]['b'] if fw!=back else E[e]['a']
            w=[x for x in NE[nd] if x not in seen and x in H and E[x]['oneway'] and not E[x]['link'] and E[x].get('name')==nm0 and (E[x]['a']==nd)==(fw!=back)]
            if len(w)!=1: break
            e=w[0]; seen.add(e); q=0. if E[e]['a']==nd else length(e)
        rd[n]=X[::-1]+A if back else A+X
    mid=lambda y:np.r_[np.zeros(8),(y[8:-8]-(y[:-16]+y[16:])/2)/.0254,np.zeros(8)]
    def route(n):   # stations every 1 m, height, piece and place on it
        A=rd[n]; s=np.array([a[0] for a in A]); g=np.arange(s[0],s[-1],1.); i=np.clip(np.searchsorted(s,g,side='right')-1,0,len(s)-1); h=np.array([np.interp(q,np.linspace(0,length(e),len(H[e])),H[e]) for _,e,q in A]); return g,np.interp(g,s,h),A,s
    def place(n):   # where the stations of a road lie, and which way it goes
        A=rd[n]; X=[]
        for st,e,q in A: P=np.asarray(E[e]['pts'],float)[:,:2]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=min(max(q,0),c[-1]); X.append((np.interp(q,c,P[:,0]),np.interp(q,c,P[:,1])))
        X=np.array(X); s=np.array([a[0] for a in A]); g=np.arange(s[0],s[-1],1.); Q=np.c_[np.interp(g,s,X[:,0]),np.interp(g,s,X[:,1])]; t=np.gradient(gf(Q,3.,axis=0),axis=0); return Q,t/np.maximum(np.hypot(*t.T),1e-9)[:,None]
    def put(n,g,A,c,only=None):   # adds c (metres, by station) to a road's pieces; whatever meets it comes along
        C=collections.defaultdict(list); moved={}
        for st,e,q in A: C[e].append((q,float(np.interp(st,g,c))))
        for e,v in C.items():
            v.sort(); q=np.array([a for a,_ in v]); z=np.array([a for _,a in v]); L=length(e); x=np.linspace(0,L,len(H[e])); H[e]=H[e]+np.interp(x,q,z)
            for nd,t in((E[e]['a'],0.),(E[e]['b'],L)): moved.setdefault(nd,[]).append(float(np.interp(t,q,z)))
        for nd,v in moved.items():
            o=float(np.mean(v))
            if abs(o)<.002: continue
            for e in NE[nd]:
                if e in C or e not in H: continue
                L=length(e); x=np.linspace(0,L,len(H[e])); x=x if E[e]['a']==nd else L-x; z=np.clip(x/max(1.,min(30.,.8*L)),0,1); H[e]=H[e]+o*(1-z*z*(3-2*z))
    from scipy.spatial import cKDTree
    for n in list(rd):
        if n[-1] not in '<>': on(n,True); on(n,False)
    TW=[]; big=[n for n in rd if n[-1] not in '<>']; nm=lambda n:collections.Counter(E[e].get('name') for _,e,_ in rd[n]).most_common(1)[0][0]
    for i,a_ in enumerate(big):
        for b_ in big[i+1:]:
            if not nm(a_) or nm(a_)!=nm(b_): continue
            Pa,ta=place(a_); Pb,tb=place(b_)
            if len(Pa)<64 or len(Pb)<64: continue
            for n,m,P,t,Q,u in((a_,b_,Pa,ta,Pb,tb),(b_,a_,Pb,tb,Pa,ta)):
                d,j=cKDTree(Q).query(P); TW.append((n,m,d,j,(d<32)&((t*u[j]).sum(1)<-.7)&(j>1)&(j<len(Q)-2)))
    def level():   # half the difference to each half
        W=[]; top=0.
        for n,m,d,j,ok in TW:
            g,y,A,s=route(n); _,z,_,_=route(m); dy=z[np.minimum(j,len(z)-1)]-y; k=ok&(np.abs(dy)<.5)
            if not k.any(): W.append(None); continue
            f=np.flatnonzero(~k); far=np.abs(g[:,None]-g[f][None]).min(1) if len(f) else np.full(len(g),99.); w=np.clip(np.minimum(far,np.minimum(g-g[0],g[-1]-g))/40,0,1); w=w*w*(3-2*w); W.append((n,g,A,gf(np.where(k,dy,0)*w/2,3.))); top=max(top,float(np.abs(dy*w).max()))
        for q in W:
            if q: put(*q)
        return top
    first={}; seen=0; apart=[]
    if SF:
        Z=np.load(SF); TW=[]
        for n in rd:
            if n+'|g' not in Z or n in os.environ.get('SKIP','').split(','): continue   # SKIP="Harris back,Harris out": roads to leave alone (halves the game levels itself answer the wrong way)
            gs,Y=Z[n+'|g'],Z[n+'|y']; g,_,A,s=route(n); cs=[]; ms=[]
            for y in Y:
                ok=np.isfinite(y)
                if ok.sum()<40: continue
                y=np.interp(gs,gs[ok],y[ok]); m=mid(y); near=np.abs(gs[:,None]-gs[~ok][None]).min(1)<9 if (~ok).any() else np.zeros(len(gs),bool); m[near]=0; ms.append(np.abs(m)); cs.append(gf(np.pad(y,30,mode='reflect',reflect_type='odd'),7.)[30:-30]-y)
            if not ms: continue
            ms=np.array(ms); cs=np.array(cs); lim=LIM if n[-1] not in '<>' else max(LIM,2.2); bad=(ms>lim).any(0); first[n]=ms.max()
            if not bad.any(): continue
            k=np.flatnonzero(bad); d=np.abs(gs[:,None]-gs[k][None]).min(1); w=np.clip((35-d)/20,0,1); w=w*w*(3-2*w); v=gf(ms,8.,axis=1)+.05; c=(cs*v).sum(0)/v.sum(0)*w*np.clip(np.minimum(gs-gs[0],gs[-1]-gs)/12.,0,1)
            if n[-1] in '<>' and n[:-1]+'<>'['<>'.index(n[-1])-1]+'|g' in Z: c*=.5   # both ways of a two-way street lie on one piece
            put(n,g,A,np.interp(g,gs,c,left=0,right=0)); print('  %-20s baked bend %.1f in, heights moved by up to %.1f in'%(n,first[n],np.abs(c).max()/.0254))
    it=0; first={} if SF else first
    for it in range(0 if SF else 8):
        any_=0
        apart.append(level() if TW and it<6 else 0.)
        for n in rd:
            g,y,A,s=route(n)
            if len(g)<64: continue
            m=mid(y); first.setdefault(n,np.abs(m).max()); lim=LIM if n[-1] not in '<>' else max(LIM,3.); bad=np.abs(m)>lim
            if not bad.any(): continue
            any_+=1; k=np.flatnonzero(bad); d=np.abs(g[:,None]-g[k][None]).min(1); w=np.clip((35-d)/20,0,1); w=w*w*(3-2*w); c=(gf(np.pad(y,30,mode='reflect',reflect_type='odd'),7.)[30:-30]-y)*w; e0=np.minimum(g-g[0],g[-1]-g)/12.; c*=np.clip(e0,0,1)          # the ends of a road stay
            put(n,g,A,c)
        if not any_ and apart[-1]<.03: break
    ch=[e for e in H if np.abs(H[e]-H0[e]).max()>.004]; new=b''.join(enc(e,H[e],R[e][1]) if e in set(ch) else R[e][2] for e in R); sec=b[p0:p0+4]+new; shift=len(sec)-ln; hdr=bytearray(b[:12])
    for tg,o,l in S: hdr+=struct.pack('<4sii',tg,o+(shift if o>p0 else 0),l+(shift if tg==b'RPRF' else 0))
    open(O,'wb').write(bytes(hdr)+b[len(hdr):p0]+sec+b[p0+ln:]); print('%d rounds, %d pieces changed, most (in, piece)'%(it+1,len(ch)),sorted([(round(float(np.abs(H[e]-H0[e]).max()/.0254),1),e) for e in ch],reverse=True)[:6])
    if TW: print('  halves of one street apart, round by round, m:',[round(v,2) for v in apart])
    for n in rd:
        g,y,_,_=route(n)
        if n in first and first[n]>(LIM if n[-1] not in '<>' else 3.): print('  %-20s bend over 16 m at most %.1f in, was %.1f'%(n,np.abs(mid(y)).max(),first[n]))
if __name__=='__main__': a=sys.argv; main(a[1],a[2],a[3],float(a[4]) if len(a)>4 else 1.8,a[5] if len(a)>5 else None)
