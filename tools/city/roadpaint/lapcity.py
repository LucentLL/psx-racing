# lapcity.py : WHOLE STREETS BY PROGRAM, the city pass (12-30). Nobody measures a place by hand.
#   HOW MANY lanes: the photo readers ("yes" only), else the state table where it agrees with the map. A stretch without either keeps today's count: under SHORTU metres it is laid in line with its neighbors, longer ones stay as they are today, piece by piece.
#   WHERE they lie ("lanes inward", agreed with GROUND): one-way halves from the surveyed right curb inward, what is left over goes to the median side; two-way streets share the room between both curbs. Lanes 10 to 12 ft, one width that changes slowly along the street.
#   Under 10 ft the piece stays as today and is listed with the missing feet. env CITYNAME = names, | between them (empty = all) ; CURBS = curb table ; LAPCITY = street file ; CPLAN = today's plan
import os,csv,time,collections,math,numpy as np,street as St,profile as PF,roadline as RL,twoway as TW
from scipy.ndimage import gaussian_filter1d as GF,median_filter as MF
FT=.3048; GUT=.45; GUTL=.30; SHORTU=150.; S10='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/'; CB='C:/Users/mcgee/PSXWork/batch1/from_ground/wholecity/'
EXIT,SHORT,ONE={},{},{}; LOGP=[]; STAY={}; NARROW=[]; JOINT=[]; STREETS=[]
class WRoad(PF.Road):   # a road whose lanes change their width slowly: all places are computed with one width w and come out scaled by f about the left line of the through lanes
    f=1.; cr=cl=None
    def xy(s,y,a=0,b=None):
        k=slice(a,b); y=np.asarray(y)[k]; r0=s.r0[k]; f=s.f[k] if np.ndim(s.f) else s.f; return s.B.M[k]+s.B.N[k]*(r0+(y-r0)*f)[:,None]
    def true(s,y): return s.r0+(y-s.r0)*s.f
    fill=fillR=None
    def finish(s): super().finish(); s.clip()
    def bands(s): super().bands(); s.clip()
    def clip(s):
        if s.fill is not None: s.EL=np.fmax(s.EL,s.fill)
        if s.cr is not None: s.ER=np.where(np.isfinite(s.cr)&(np.abs(s.cr-s.true(s.ER))<1.2),s.r0+(np.fmax(s.cr,s.true(s.ER))-s.r0)/s.f,s.ER); s.ER=np.fmin(s.ER,s.lo2-.15)
        if s.fillR is not None: s.ER=np.fmin(s.ER,s.fillR)   # never outside the curb
class Curbs:
    def __init__(s,f):
        s.R=collections.defaultdict(list); g=lambda v:float(v) if v else np.nan
        for q in csv.DictReader(open(f),delimiter='\t'): s.R[int(q['piece'])].append((g(q['s_m']),int(q['crossing'] or 0),g(q['right_m']) if q['right_kind'] in('curb','median') else np.nan,g(q['left_m']) if q['left_kind'] in('curb','median') else np.nan,g(q['right_m']),g(q['left_m'])))
    def on(s,r,P):   # places of both curbs per metre of a road, in its own frame (+ left); nan where none is known
        n=len(r.g); O=np.full((n,2),np.nan)
        for (i,f),a,b in zip(r.ch,r.s0,r.s0[1:]):
            v=s.R.get(i)
            if not v: continue
            X=np.array(P[i],float); K=RL.cum(X); v=np.array(v,float); L=K[-1]; m=np.clip(v[:,0],.05,L-.05); p=RL.at(X,K,m); t=np.array([St.tan(X,q) for q in m]); N=np.c_[-t[:,1],t[:,0]]
            for col,(q,sg) in enumerate(((v[:,2],-1),(v[:,3],1))):
                ok=np.isfinite(q)&(v[:,1]==0)
                if not ok.any(): continue
                Z=p[ok]+N[ok]*(q[ok]*sg)[:,None]; st=a+(m[ok] if f else L-m[ok])*(b-a)/L; y=np.array(r.B.off(Z,list(st))); c=col if f else 1-col
                for u,w in zip(st,y):
                    j=int(round(u)); 
                    for h in(0,1):
                        if 0<=j+h<n and not np.isfinite(O[j+h,c]): O[j+h,c]=w
        return O[:,0],O[:,1]
def known(files='tmp/wcity.tsv'):   # piece -> [(from,to,proven?)]
    K=collections.defaultdict(list)
    for q in csv.DictReader(open(files),delimiter='\t'): w=q['what']; K[int(q['piece'])].append((float(q['from_m']),float(q['to_m']),2 if 'crossing' in w else 1 if w.startswith('photo sure') or w=='not read, state table = map' else 0,w))
    return K
def frac(r,kind,side=None):   # how many lanes of a kind stand open at each metre
    v=np.zeros(len(r.g))
    for z in r.slots:
        if z.kind==kind: v+=z.w(r.g)
    return v
def today(c,PL,P,rd,ch,w):   # line at the right of the through lanes as it lies in today's game
    o=[]
    for i,fw in ch:
        k=PL.get(i,c.L[i]); F,B=rd.piece(i); X=P[i]; K=RL.cum(X)
        for m in np.arange(4.,c.L[i],8.):
            v=(F if fw else B[::1])[min(len(F)-1,int(m))]
            if v is None or v=='J': continue
            s=float(np.interp(m,k[:,0],np.nan_to_num(k[:,3]))); y=s-sum(v)*w/2+v[2]*w; p=RL.at(X,K,np.array([m]))[0]; t=np.array(St.tan(X,m)); o.append(p+np.array([-t[1],t[0]])*y)
    return o
def runs(v): return PF.runs(list(v))
TURNRUN=100.
def settle(c,rd,KN,h,fw=True):   # RULE (12-30): the map's lane count is the count of ALL lanes at the widest place, turn lanes included. Beside a stretch the readers have proven, an unproven one takes ITS through lanes, and its turn lanes run on from there, TURNRUN metres at most; else a through lane would stand there for 30 m and vanish again
    A=[]   # [value, proven 0 no | 1 photo | 2 crossing | 3 state = map, which list, metre in it]
    for i,f in (h if fw else [(i,not f) for i,f in h[::-1]]):
        F,B=rd.piece(i); V=F if f else B; ok=np.zeros(len(V),int)
        # photo or map: from the reading table itself; a stretch of the map is proven when the state table agrees there (asked at its middle: the borders of the two tables lie a metre apart)
        for u,v,x,g in rd.R.get(i,()):
            m0,m1=max(0,int(round(u))),min(len(V),int(round(v)) if v<c.L[i]-1.5 else len(V)); q=(u+v)/2; pr=3 if any(p0<=q<=p1 and k==1 for p0,p1,k,w in KN.get(i,[])) else 0
            for m in range(m0,m1): ok[m]=ok[m] or (2 if x=='J' else 1 if g=='S' else 10+pr)
        ok=np.where(ok>=10,ok-10,ok)
        A+=[[V[m],int(ok[m]),V,m] for m in (range(len(V)) if f else range(len(V)-1,-1,-1))]
    n=len(A); T=lambda x:x[0][1] if x[0] not in(None,'J') else None; ph=[a[1]==1 and T(a) is not None for a in A]; pv=[a[1] in(1,3) and T(a) is not None for a in A]; un=[a[1] in(0,2) and T(a) is not None for a in A]; ch=0
    for a,b,x in runs(un):
        if not x or b-a>=SHORTU and not any(A[m][1]==2 for m in range(a,b)): continue
        l=next((m for m in range(a-1,max(-1,a-400),-1) if pv[m]),None); r=next((m for m in range(b,min(n,b+400)) if pv[m]),None)
        if l is None and r is None: continue
        t0,tl,tr=T(A[(a+b)//2]),T(A[l]) if l is not None else None,T(A[r]) if r is not None else None
        t=tl if tr is None else tr if tl is None else tl if tl==tr else t0 if t0 in(tl,tr) else (tr if r-b<=a-l else tl)
        for m in range(a,b):
            nx=r is not None and r-m<TURNRUN and ph[r] and r-b<3; z=(A[r][0][0] if nx else 0,t,A[r][0][2] if nx else 0)
            if A[m][0]!=z: ch+=1; A[m][2][A[m][3]]=z; A[m][0]=z
    v=[T(a) for a in A]; k=[m for m in range(n) if v[m] is not None]; Q=runs([v[m] for m in k])   # what is left: a through lane more or less for under 60 m between two equal stretches, not seen on a photo
    for (a0,b0,x0),(a,b,x),(a1,b1,x1) in zip(Q,Q[1:],Q[2:]):
        if x0==x1!=x and b-a<60 and not any(ph[k[m]] for m in range(a,b)):
            for m in range(a,b): z=A[k[m]]; z[2][z[3]]=(z[0][0],x0,z[0][2]); ch+=1
    # RULE (12-31): a turn lane read on the photo on both sides of a stretch nobody has looked at (under 160 m, no crossing in it) runs through it. Albemarle Road's bridge at 9,900 m: both sides read, the lane closed on the bridge and opened again behind it
    for a,b,x in runs([m_[1]==1 for m_ in A]):
        if x or a==0 or b==n or b-a>160 or any(A[m][1]==2 or T(A[m]) is None for m in range(a,b)) or T(A[a-1]) is None or T(A[b]) is None: continue
        nl,nr=min(A[a-1][0][0],A[b][0][0]),min(A[a-1][0][2],A[b][0][2])
        if nl+nr==0: continue
        for m in range(a,b):
            z=A[m][0]; q=(max(z[0],nl),z[1],max(z[2],nr))
            if q!=z: A[m][2][A[m][3]]=q; A[m][0]=q; ch+=1; EXT.append((id(A[m][2]),A[m][2],A[m][3],z))
    # RULE (12-31): a turn lane that stands at full width where a reader's stretch begins has opened before it: it goes back 45 m into the stretch nobody has looked at (up to the crossing before it). Albemarle Road at 8,836 m: the photo has it full from 8,810 m, the plan opened it at 8,836 m
    for m in range(n-1,0,-1):
        if A[m][1]!=1 or A[m-1][1] in(1,2) or T(A[m]) is None or T(A[m-1]) is None: continue
        z=A[m][0]; back=0
        while m-1-back>=0 and back<45 and A[m-1-back][1] not in(1,2) and T(A[m-1-back]) is not None: back+=1
        if back<20: continue
        for j in range(m-back,m):
            v_=A[j][0]; q=(max(v_[0],z[0]),v_[1],max(v_[2],z[2]))
            if q!=v_: A[j][2][A[j][3]]=q; A[j][0]=q; ch+=1; EXT.append((id(A[j][2]),A[j][2],A[j][3],v_))
    return ch
EXT=[]
SETS={0:2,1:3,2:4,3:5,4:6,5:1,6:2,7:3,8:4,9:1,10:2,11:3,12:2,13:3,14:4,15:2,16:3,17:4,18:5,19:6,20:7,21:5,22:5}; NEW={}; EASED=[]
def mids_today(c,PL,P,i,fw,end):   # a one-way piece as today: the middles of its lanes at its beginning (end 0) or end (1) in the way of travel, world, left to right
    if not hasattr(PL,'d38'):
        PL.d38=collections.defaultdict(lambda:collections.defaultdict(list)); [PL.d38[q[0]][q[1]&1,q[2]].append((q[4],q[5])) for q in St.rules(PL)[0] if q[3]==38]
    if i in PL.d38 and c.E[i]['oneway']:
        X=np.array(P[i],float); K=RL.cum(X); L=K[-1]; m=L-.05 if end else .05; G={k[1]:sorted(v) for k,v in PL.d38[i].items() if k[0]==0}; E_=[float(np.interp(min(max(m,1.),L-1.),*map(np.array,zip(*G[k])))) for k in sorted(G)]; p=RL.at(X,K,np.array([m]))[0]; t=np.array(St.tan(X,m)); N=np.array([-t[1],t[0]]); return [p+N*(u+v)/2 for u,v in zip(E_,E_[1:]) if abs(u-v)>1.2]
    r=PL.r[i]; code=r[0] if r[1]==255 else r[1]; n=(r[3]+r[4]+(1 if (r[5]&15)==2 else 0)) if r[2]&8 else SETS.get(code)
    if n is None or not c.E[i]['oneway']: return None
    X=np.array(P[i],float); K=RL.cum(X); L=K[-1]; m=L-.05 if end else .05; k=np.array(PL.get(i,L)); S=float(np.interp(m,k[:,0],np.nan_to_num(k[:,3]))); p=RL.at(X,K,np.array([m]))[0]; t=np.array(St.tan(X,m)); N=np.array([-t[1],t[0]]); return [p+N*(S+n*1.8288-(q+.5)*3.6576) for q in range(n)]
def mids_new(r,g):   # the through lanes of a new road at one station
    g=int(np.clip(g,2,len(r.g)-3)); o=[]
    for z,x,y in r.band:
        if z.kind=='T' and np.isfinite(x[g]) and abs(x[g]-y[g])>1.2: m=np.full(len(r.g),(x[g]+y[g])/2); o.append(r.xy(m,g,g+1)[0])
    t=r.B.N[g]; return sorted(o,key=lambda p:-float(p@t))
def step(A,B,N):   # how far to the left lanes A must go to lie on lanes B, in their order, the shorter way
    a,b=[float(p@N) for p in A],[float(p@N) for p in B]; f=1
    if len(a)>len(b): a,b,f=b,a,-1
    return f*float(np.mean(min(([y-x for x,y in zip(a,b[k:])] for k in range(len(b)-len(a)+1)),key=lambda v:max(map(abs,v)))))
def borders(c,h,P,r,PL,mph):   # RULE (the coordinator, 12-30): the new street meets what goes on beyond it without a sideways jump. Where it goes on as today (a piece that stays, another street) or in a new street already laid, the lanes and both edges ease over by the step, over |step| x mph (mph squared / 60 below 45) x 1.25, at least 40 m. The other side never moves
    n=len(r.g); B=[]; own=[i for i,_ in h]; out=lambda i:i in STAY
    for q,((i,f),a,b) in enumerate(zip(h,r.s0,r.s0[1:])):
        if out(i): continue
        for end,s in((0,a),(1,b)):
            nb=q+(1 if end else -1)
            if 0<=nb<len(h):
                if out(h[nb][0]): B.append((end,s,[mids_today(c,PL,P,h[nb][0],h[nb][1],1-end)],h[nb][0]))
                continue
            nd=c.E[i]['b' if f==bool(end) else 'a']; g=int(np.clip(s,2,n-3)); T=r.B.T[g]; best=None
            for j in range(len(c.E)):
                e=c.E[j]
                if j in own or nd not in(e['a'],e['b']) or len(c.P[j])<2 or e['oneway'] and (e['a'] if end else e['b'])!=nd: continue
                X=np.array(P[j],float); X=X if e['a']==nd else X[::-1]; u=X[min(3,len(X)-1)]-X[0]; d=float(u@T)/max(1e-6,np.hypot(*u))*(1 if end else -1)
                if d<.93 or e['link'] and e['name']!=c.E[i]['name']: continue
                if best is None or (e['name']==c.E[i]['name'],d)>best[0]: best=((e['name']==c.E[i]['name'],d),j)
            if best is None: continue
            j=best[1]
            if j in NEW: o=next((o for o in NEW[j] if any(k==j and (c.E[k]['a'] if fw==bool(end) else c.E[k]['b'])==nd for k,fw in o.ch)),None); M=mids_new(o,next((x if end else y) for (k,_),x,y in zip(o.ch,o.s0,o.s0[1:]) if k==j)+(3 if end else -3)) if o is not None else None
            else: M=mids_today(c,PL,P,j,True,1-end)
            B.append((end,s,[M],j))
    add=np.zeros(n)
    for end,s,(M,),j in B:
        if not M: EASED.append((r.name,round(s),j,'lanes there not known')); continue
        g=int(np.clip(s-1 if end else s+1,2,n-3)); A=mids_new(r,g)
        if not A: continue
        d=step(A,M,r.B.N[g]); f=abs(d)/FT*(mph if mph>=45 else mph**2/60)*1.25*FT; D=min(max(40.,f),r.L*.6); e=PF.ease(1-(s-r.g)/D) if end else PF.ease(1-(r.g-s)/D); add=np.where(np.abs(e*d)>np.abs(add),e*d,add); EASED.append((r.name,round(s),j,'%.1f ft over %.0f ft'%(d/FT,D/FT)))
    if np.abs(add).max()>.01: r.r0=r.r0+add; r.finish()
class One:   # a turn road has one lane from its beginning to its end
    def __init__(s,rd,ids): s.rd,s.ids,s.R=rd,set(ids),rd.R
    def __getattr__(s,k): return getattr(s.rd,k)
    def piece(s,i): F,B=s.rd.piece(i); return ([(0,1,0)]*len(F),[None]*len(B)) if i in s.ids else (F,B)
TURNS=[]; STOPPED=[]; YEL34=True
def turnroads(c,O,P,rd,cut):   # RULE (the coordinator, 12-30: one rule, not 13 places): a left-turn lane in the median that the map carries as a road of its own (a link). The main street keeps its line and never swerves; the turn road's beginning is laid from the main street: it starts in the street's inner through lane, lies in its turn lane where that opens, and takes the lane over where the two part. From there on it carries its own lines (yellow left, white right) and the main street's left line beside it is white, not yellow
    ang=lambda u,v:math.degrees(math.acos(max(-1,min(1,float(u@v)/max(1e-9,np.hypot(*u)*np.hypot(*v))))))
    for nm,r in list(O.items()):
        if not isinstance(r,WRoad) or not hasattr(r,'wv'): continue
        for st,d,sd,i,far,je,named in r.lk:
            e=c.E[i]
            if st+30>len(r.g) and d=='out': TURNS.append((nm,i,'leaves at the end of the street, as today')); continue
            if d!='out' or not e['link'] or any(k in STAY for k,_ in r.ch if e['a'] in(c.E[k]['a'],c.E[k]['b'])): continue
            sg=1 if sd=='L' else -1   # -1: a right-turn slip, the same rule mirrored (12-31): the street's right-turn lane runs on to where the slip takes it over; without a turn lane the slip only begins in the right through lane (easeside.py)
            X=np.array(P[i],float)[:,:2]; K=RL.cum(X); L=K[-1]; u=np.arange(0,L,1.); p=RL.at(X,K,u); t=np.array([St.tan(X,min(max(q,.05),L-.05)) for q in u]); q0=st; S,Y=[],[]
            for z in p: a=max(0,int(q0)-8); b=min(len(r.g),int(q0)+12); j=a+int(np.hypot(*(r.B.M[a:b]-z).T).argmin()); q0=j; S.append(j); Y.append(float((z-r.B.M[j])@r.B.N[j]))
            S,Y=np.array(S),np.array(Y); A=np.array([ang(t[k],r.B.T[S[k]]) for k in range(len(u))]); ke=next((k for k in range(10,len(u)) if A[k]>25),len(u)-1)   # where it turns into the opening
            if ke<(35 if sg>0 else 14): TURNS.append((nm,i,'too short beside the street, as today')); continue
            thr=r.true(r.r0-r.p0*r.w if sg>0 else r.r0-(r.p0+np.array(r.nT))*r.w); ww=r.wv; own=sg*(Y-thr[S])-1.8288   # how far the turn lane's right side lies left of the through lanes
            kc=next((k for k in range(ke) if own[k]>-.3),None)
            if kc is None: TURNS.append((nm,i,'lies on the through lanes to its end, as today')); continue
            at_=lambda z:int(min(len(r.g)-1,z.c1-3 if z.c1>3 else 0)); bay=[z for z in r.slots if z.kind=='L' and z.o0<S[ke] and z.c1>st-5 and z.k==r.p0[at_(z)]-1] if sg>0 else [z for z in r.slots if z.kind=='R' and z.o0<st-5 and z.c1>st-45 and z.c0<S[ke]+30 and z.k==r.p0[at_(z)]+r.nT[at_(z)]]; new=False
            kx=next((k for k in range(ke) if sg*(Y[k]-thr[S[k]])>=ww[S[k]]/2),ke-6); X_=float(S[min(kx,ke-6)])   # here the turn road's own line has reached the middle of the turn lane: here it takes over, no sideways step
            if bay:
                z=max(bay,key=lambda z:z.c1); H=float(np.clip(X_,z.o0+20,max(z.o0+21,S[ke]-5)))
                if z.o1>H-2: z.o1=H-2
                z.c0=z.c1=H
            elif sg<0: TURNS.append((nm,i,'right-turn slip without a turn lane, begins in the through lane')); continue
            else:   # nobody has read a turn lane, but the map has the turn road: its lane opens beside the through lanes from the node on
                H=max(X_,st+24.); k=int(r.p0[int(H)])-1; z=PF.Slot('L',k,max(st+3.,H-47.),H-2,H,H,'L'); r.slots.append(z); new=True
            kh=int(np.abs(S[:ke]-H).argmin()); j=int(H)-1; r.bands(); bb=next(b for b in r.band if b[0] is z); yb=float(r.true((bb[1]+bb[2])/2)[max(0,j-1)]); T0=[b for b in r.band if b[0].kind=='T' and np.isfinite(b[1][int(st)+2])]; t_=max(T0,key=lambda b:sg*b[1][int(st)+2]); yt=float(r.true((t_[1]+t_[2])/2)[int(st)+2])
            # the middle of the turn lane, in the main street's frame up to the place where they part, then over to the turn road's own line
            y=np.array(Y); f=PF.ease(u[:kh+1]/max(1.,u[kh])) if kh else np.array([1.]); mb=r.true((bb[1]+bb[2])/2); 
            yt=float(mb[int(st)+2]) if np.isfinite(mb[int(st)+2]) and z.w(r.g)[int(st)+2]>.97 else yt   # its turn lane stands open already at the node: it begins in that lane
            for k in range(kh+1): v=mb[S[k]] if np.isfinite(mb[S[k]]) and z.w(r.g)[S[k]]>.97 else yb; y[k]=yt+(v-yt)*f[k]
            dl=yb-Y[kh]; D=max(30.,min(L-u[kh]-3,abs(dl)/FT*45*1.25*FT)) if sg>0 else max(4.,min(30.,u[ke]-u[kh]-2)); k=np.arange(kh+1,len(u)); y[k]=Y[k]+dl*PF.ease(1-(u[k]-u[kh])/D)
            C=r.B.M[S]+r.B.N[S]*y[:,None] if ke==len(u)-1 else np.r_[r.B.M[S[:ke]]+r.B.N[S[:ke]]*y[:ke,None],p[ke:]]; w=float(np.clip(ww[int(H)],10*FT,12*FT)); tt=np.gradient(C,axis=0); tt/=np.hypot(*tt.T)[:,None]; R_=C+np.c_[tt[:,1],-tt[:,0]]*w/2
            m=PF.Road(c,[(i,True)],P,One(rd,[i]),[],r.mph or 40.,'turn road %d'%i,wl=30.,trace=[tuple(q) for q in R_[::3]],w=w); m.lk=[]; m.edge=sg>0; m.shR=.45; m.miss=[]; m.real=[]; hs=float(u[kh])*m.L/L; es=float(u[ke])*m.L/L
            m.blank=((0,max(0.,hs-4)),(es+2,m.L+1)) if sg>0 else ((0,m.L+1),);   # its own yellow takes over 4 m before the street's ends, and stops where it turns into the opening (it ran on across the other half's lanes)
            m.wh=(); m.eoff=((0,hs),(min(es+4,m.L-6),m.L+1)); m.finish(); tg=mb[int(st)+2] if np.isfinite(mb[int(st)+2]) and z.w(r.g)[int(st)+2]>.97 else yt; A_=mids_new(m,2); d0=float((r.B.M[int(st)+2]+r.B.N[int(st)+2]*tg-A_[0])@m.B.N[2]) if A_ else 0.; m.r0=m.r0+d0*PF.ease(1-m.g/max(20.,min(hs,45.))); m.finish(); m.photo_arrows=[(q,1) for q in(m.L-18.,m.L-55.) if q>hs+8 and sg>0]; O[m.name]=m; cut[m.name]=[(i,0.,float(m.s0[1]))]
            # the main street beside it: white line; the strip between the two lines is paved until it is 8 ft wide
            if sg<0:
                o0=int(H); s1=int(S[ke]); lo=r.true(r.lo); F=np.full(len(r.g),np.nan); yl=np.interp(np.arange(o0,s1+1),S[:ke+1],y[:ke+1])+w/2; gap=lo[o0:s1+1]-yl; ok=(gap>-.5)&(gap<2.44); sp=np.arange(o0,s1+1)[(gap>-.5)&(gap<4.5)]; yo=np.interp(sp,S[:ke+1],y[:ke+1])-w/2-GUT; sf=np.arange(o0,s1+1)[ok]   # sp: here the street's pavement reaches to the slip's outer side; the slip's own pavement begins only behind that
                F[sp]=r.r0[sp]+(yo-r.r0[sp])/(r.f[sp] if np.ndim(r.f) else r.f); r.fillR=F if r.fillR is None else np.fmin(r.fillR,F); ge=float(np.interp(sf[-1] if len(sf) else s1,S[:ke+1],u[:ke+1]))*m.L/L; m.wh=(); m.finish(); r.bands()
                TURNS.append((nm,i,'right-turn slip, its lane runs on to %.0f m (node %.0f), over to its own line %.1f ft'%(H,st,dl/FT))); continue
            o_=o0=int(H); s1=int(S[ke]); hi=r.true(r.hi); F=np.full(len(r.g),np.nan); yl=np.interp(np.arange(o0,s1+1),S[:ke+1],y[:ke+1])-w/2; gap=yl-hi[o0:s1+1]; ok=(gap>-.5)&(gap<2.44); sf=np.arange(o0,s1+1)[ok]
            F[sf]=r.r0[sf]+(yl[ok]-.1-r.r0[sf])/(r.f[sf] if np.ndim(r.f) else r.f); r.fill=F if r.fill is None else np.fmax(r.fill,F); r.wh=tuple(r.wh)+((H,float(min(s1,sf[-1]+6 if len(sf) else s1)),0),); r.bands(); hm=mids_new(m,max(2,int(hs))); hd=abs(float((hm[0]-(r.B.M[j-1]+r.B.N[j-1]*yb))@r.B.N[j-1]))/FT if hm else 99.; TURNS.append((nm,i,'%s, parts at %.0f m, white to %.0f m, step where the lane changes hands %.1f ft, over to its own line %.1f ft'%('turn lane of the map' if new else 'turn lane read',H,r.wh[-1][1],hd,dl/FT)))
MOUTHS=[]
def mouths(c,O,P,PL):   # RULE (12-31): no road begins or ends in the grass. Where a one-way road leaves or joins at the right under a flat angle, the street's pavement reaches to that road's outer side from the node to where the two stand apart, and opens (or closes) to it over a taper on the other side of the node (Central Avenue out of Albemarle, (6440,2110))
    for nm,r in list(O.items()):
        if getattr(r,'two',None) or nm.startswith('turn road') or not hasattr(r,'wv'): continue
        for st,d,sd,i,*_ in r.lk:
            if sd!='R' or 'turn road %d'%i in O or any(k in STAY for k,_ in r.ch if (c.E[i]['a'] if d=='out' else c.E[i]['b']) in(c.E[k]['a'],c.E[k]['b'])): continue
            X=np.array(P[i],float)[:,:2]; K=RL.cum(X); L=K[-1]; u=np.arange(0,min(L,160.),1.)
            if len(u)<6: continue
            u=u if d=='out' else L-u; p=RL.at(X,K,u); t=np.array([St.tan(X,min(max(q,.05),L-.05)) for q in u]); q_=NEW.get(i) if i not in STAY else None
            if q_:
                o=q_[0]; a=next(x for (k,_),x in zip(o.ch,o.s0) if k==i); j=np.clip(np.round(a+u).astype(int),1,len(o.g)-2); eL,eR=o.xy(o.EL)[j],o.xy(o.ER)[j]
            else:
                k=np.array(PL.get(i,L)); n=np.c_[-t[:,1],t[:,0]]; m=np.interp(u,k[:,0],np.nan_to_num(k[:,3])); h=PL.r[i][3]*1.83 if PL.r[i][2]&8 else 3.66
                f=lambda v,z: np.interp(u,k[np.isfinite(v),0],v[np.isfinite(v)]) if np.isfinite(v).any() else z
                eL=p+n*f(k[:,1],m+h)[:,None]; eR=p-n*f(k[:,2],h-m)[:,None]
            q0=st; S=[]
            for z in eR: a,b=max(0,int(q0)-8),min(len(r.g),int(q0)+12); j=a+int(np.hypot(*(r.B.M[a:b]-z).T).argmin()); q0=j; S.append(j)
            S=np.array(S); y=lambda e:((e-r.B.M[S])*r.B.N[S]).sum(1); yL,yR=y(eL),y(eR); lo=r.true(r.ER)[S]; A=np.abs((t*r.B.T[S]).sum(1)); ke=next((k for k in range(3,len(u)) if lo[k]-yL[k]>.3 or A[k]<.87),len(u))
            if ke>=len(u)-1 and len(u)>150: continue   # never apart: another carriageway beside it
            w=lo-yR; ok=np.arange(len(u))<ke; ok&=w>.3
            if ok.sum()<2: continue
            nt=r.r0+0*r.r0; F=np.full(len(r.g),np.nan); s_,i_=np.unique(S[ok],return_index=True); g0,g1=s_[0],s_[-1]; F[g0:g1+1]=np.interp(np.arange(g0,g1+1),s_,yR[ok][i_]); w0=float(w[ok][0]) if ok[:4].any() else 0.
            if w0>.3 and not r.iJ[int(np.clip(st+(-3 if d=='out' else 3),0,len(r.g)-1))]:
                D=max(15.,min(60.,w0*9)) if d=='out' else max(30.,min(160.,w0/FT*45*FT)); T_=r.true(r.ER); rg=np.arange(max(0,int(st-D)),g0+1) if d=='out' else np.arange(g1,min(len(r.g)-1,int(st+D))+1); e_=PF.ease(1-np.abs(rg-(g0 if d=='out' else g1))/D); F[rg]=np.fmin(np.nan_to_num(F[rg],nan=99.),T_[rg]-w0*e_)
            v=r.r0+(F-r.r0)/(r.f if np.ndim(r.f) else r.f); r.fillR=v if r.fillR is None else np.fmin(r.fillR,v); r.bands(); MOUTHS.append((nm,i,d,round(st),round(float(np.nanmax(w[ok]))/FT,1),round(w0/FT,1),int(ok.sum()),*(round(float(v_)) for v_ in r.B.M[min(int(st),len(r.g)-1)])))
def openings(O):   # RULE (12-31): where a turn road crosses the left line of the other half there is an opening: no yellow line across it
    n=0
    for nm,o in O.items():
        if getattr(o,'two',None) or nm.startswith('turn road'): continue
        nd={}
        for (k,f),a_,b_ in zip(o.ch,o.s0,o.s0[1:]): e=o.c.E[k]; nd[e['a'] if f else e['b']]=a_; nd[e['b'] if f else e['a']]=b_
        for m in [q for k,q in O.items() if k.startswith('turn road')]:
            e=o.c.E[m.ch[0][0]]; st=nd.get(e['b'])
            if st is None or e['a'] in nd: continue
            q=m.B.M+m.B.N*np.asarray(m.r0)[:,None]; hi=o.true(o.hi) if hasattr(o,'wv') else o.hi; X=[]
            for v in(-m.w/2-.5,m.w/2+.5):
                Z=q+m.B.N*(v-m.w/2); a,b=int(max(0,st-60)),int(min(len(o.g),st+30)); s_=[]
                for z in Z[-int(min(len(Z),45)):]: j=a+int(np.hypot(*(o.B.M[a:b]-z).T).argmin()); s_.append((j,float((z-o.B.M[j])@o.B.N[j])-hi[j]))
                k=next((k for k in range(1,len(s_)) if s_[k-1][1]>0>=s_[k][1]),None)
                if k is not None: X.append(s_[k][0])
            if X: a,b=min(X)-1,max(X)+1; a,b=(a,b) if b-a>=6 else ((a+b)/2-3,(a+b)/2+3); o.open=list(o.open)+[(float(a),float(b))]; n+=1
    return n
MISS=None
def missing(c,r,P):   # streets the photo shows and our map has not (GROUND's street_missing.tsv): per road [(station, 1 left | 4 right)], and the real streets of the map that leave it: [(station, side bits)]
    global MISS
    if MISS is None:
        MISS=collections.defaultdict(list)
        for q in csv.DictReader(open(os.environ.get('MISSING',CB+'street_missing.tsv'),encoding='utf-8'),delimiter='\t'):
            if q['state']!='laid': MISS[int(q['piece']),q['travel'].startswith('f')].append((float(q['s_m']),1 if q['turn']=='left' else 4))
    r.miss=[]; r.real=[]; own={i for i,_ in r.ch}; hd=lambda v:v/max(1e-6,np.hypot(*v))
    for (i,f),a,b in zip(r.ch,r.s0,r.s0[1:]):
        L=c.L[i]; r.miss+=[(a+(s if f else L-s)*(b-a)/L,bit) for s,bit in MISS.get((i,f),())]
    if not hasattr(c,'at_'):
        c.at_=collections.defaultdict(list); [(c.at_[e['a']].append((e['i'],0)),c.at_[e['b']].append((e['i'],1))) for e in c.E]
    for (i,f),b in zip(r.ch,r.s0[1:]):
        n=c.E[i]['b' if f else 'a']; X=P[i] if f else P[i][::-1]; t=hd(X[-1]-X[-2]); bits=0
        for j,en in c.at_[n]:
            if j in own or len(c.P[j])<2 or c.E[j]['oneway'] and en==1: continue   # (a street that only comes in is no way to turn into)
            Y=np.array(c.P[j],float)[:,:2]; Y=Y if en==0 else Y[::-1]; u=hd(Y[min(3,len(Y)-1)]-Y[0]); x=t[0]*u[1]-t[1]*u[0]; bits|=1 if x>.35 else 4 if x<-.35 else 0
        if bits: r.real.append((float(b),bits))
ARROWS=[]
def arrowfix(r,q):   # RULE (the coordinator, 12-30): turn lanes and openings as in reality, but no arrow and no ONLY toward a street that is not there. Within 150 m before the missing mouth an arrow loses that head; one that has no other head is left out. An arrow with a real street on that side before the mouth belongs to that one
    o=[]
    for z,st,cd,*k in q:
        n=cd
        for m,bit in getattr(r,'miss',()):
            if n&bit and -3<m-st<150 and not any(st<v<m-8 and bits&bit for v,bits in r.real) and not any(abs(v-m)<=25 and bits&bit for v,bits in r.real): n&=~bit
        if n!=cd: ARROWS.append((r.name,round(st),cd,n))
        if n: o.append((z,st,n,*k))
    return o
EVEN=[]
def evenup(c,P,O,T2):   # RULE (12-31): where one two-way street goes on in another (South Tryon into North Tryon at Trade), the two middles meet: each street gives half of the step, over |step/2| x mph (squared / 60 below 45) x 1.25, at least 40 m. A step under 1 ft stays
    add={id(t):np.zeros(t.n) for t,_ in T2}; seen=set()
    for t,h in T2:
        A=t.A
        for end in(0,1):
            (i,f)=h[-1 if end else 0]; nd=c.E[i]['b' if f==bool(end) else 'a']; g=len(A.g)-4 if end else 3; T=A.B.T[g]; best=None
            for t2,h2 in T2:
                if t2 is t: continue
                for e2 in(0,1):
                    j,f2=h2[-1 if e2 else 0]
                    if c.E[j]['b' if f2==bool(e2) else 'a']!=nd: continue
                    g2=len(t2.A.g)-4 if e2 else 3; d=float(T@t2.A.B.T[g2])*(1 if e2!=end else -1)
                    if d>.93 and (best is None or d>best[0]): best=(d,t2,e2,g2)
            if best is None or frozenset((id(t),id(best[1]),nd)) in seen: continue
            _,t2,e2,g2=best; seen.add(frozenset((id(t),id(t2),nd))); q=t2.A if e2!=end else t2.B; gq=g2 if q is t2.A else t2.n-1-g2; X,Y=mids_new(A,g),mids_new(q,int(np.clip(gq,2,t2.n-3)))
            if not X or not Y: continue
            d=step(X,Y,A.B.N[g])
            if abs(d)<.3: continue
            for z,m,ge,at_end in((t,d/2,g,end),(t2,float((A.B.N[g]*-d/2)@t2.A.B.N[g2]),g2,e2)):
                mph=z.mph; D=min(max(40.,abs(m)/FT*(mph if mph>=45 else mph**2/60)*1.25*FT),z.L*.6); u=(z.L-z.g if at_end else z.g); add[id(z)]+=m*PF.ease(1-u/D)
            EVEN.append((t.name,t2.name,nd,round(d/FT,1)))
    for t,_ in T2:
        if np.abs(add[id(t)]).max()>.01: t.Y=t.Y+add[id(t)]; t.done()
SPLITS=[]
def unsplit(c,h,P,r,yR,mph):   # RULE (12-30): where a divided street begins, the map pulls both halves to one node; the street itself runs straight on. From the last place where the curb is known the half's line is led to where the two-way street's own lanes begin (or end). Returns the changed pieces or None
    P2=None; n=len(r.g); g=r.g
    for end in(0,1):
        i,f=h[-1 if end else 0]; nd=c.E[i]['b' if f==bool(end) else 'a']; j=next((k for k in NEW if not c.E[k]['oneway'] and nd in(c.E[k]['a'],c.E[k]['b'])),None)
        if j is None: continue
        o=next((o for o in NEW[j] if any(k==j and ((c.E[k]['a'] if fw else c.E[k]['b']) if end else (c.E[k]['b'] if fw else c.E[k]['a']))==nd for k,fw in o.ch)),None)
        if o is None: continue
        st=next(((x if end else y) for (k,_),x,y in zip(o.ch,o.s0,o.s0[1:]) if k==j))+(3 if end else -3); q=int(np.clip(st,2,len(o.g)-3)); M=mids_new(o,q)
        if not M: continue
        T,N=o.B.T[q],o.B.N[q]; z=M[-1]-N*o.w/2-T*3*(1 if end else -1)   # the right side of the two-way street's through lanes at the node
        k=np.flatnonzero(np.isfinite(yR)); k=k[(k>n-260)&(k<n-30)] if end else k[(k<260)&(k>30)]
        if not len(k): SPLITS.append((r.name,nd,'no curb near')); continue
        k0=int(k[-1] if end else k[0]); y=float(np.median(yR[k[-12:] if end else k[:12]]))+GUT; Z=z-N*y; e0=r.B.M[-1 if end else 0]; off=float((Z-e0)@N)
        if abs(off)<.8 or abs(off)>16: SPLITS.append((r.name,nd,'%.1f ft, left alone'%(off/FT))); continue
        # over how many metres the map's line is bent: from the end back until it runs again as at the curb
        A,TA=r.B.M[k0],r.B.T[k0]; D=abs((n-1 if end else 0)-k0); L=float(np.hypot(*(Z-A)))
        def H(u): return (2*u**3-3*u**2+1)*A+(u**3-2*u**2+u)*L*TA*(1 if end else -1)+(-2*u**3+3*u**2)*Z+(u**3-u**2)*L*T*(1 if end else -1)
        P2=P2 or {}; src=P if not isinstance(P,dict) else P
        for (p,fw),a,b in zip(h,r.s0,r.s0[1:]):
            if (b<=k0 if end else a>=k0): continue
            X=np.array(P2.get(p,P[p]),float)[:,:2]; X=X if fw else X[::-1]; K=RL.cum(X); sX=a+K*(b-a)/K[-1]
            if end: keep=X[sX<k0-1]; s_=np.r_[np.arange(max(a,k0),b-1,3.),b]; new=[H(min(1.,(v-k0)/D)) for v in s_]; X=np.r_[keep.reshape(-1,2),np.array(new)]
            else: keep=X[sX>k0+1]; s_=np.r_[a,np.arange(a+3,min(b,k0),3.)]; new=[H(min(1.,(k0-v)/D)) for v in s_]+([H(0.)] if b>k0 else [H((k0-b)/D)]); X=np.r_[np.array(new),keep.reshape(-1,2)]
            P2[p]=X if fw else X[::-1]
        SPLITS.append((r.name,nd,'the half led %.1f ft aside, over %.0f m'%(off/FT,D)))
    if P2 is None: return None
    Q=dict(P) if isinstance(P,dict) else list(P)
    for p,X in P2.items(): Q[p]=X
    return Q
def oneway(c,h,P,rd,PL,KN,CU,mph,nm,stay0):
    w=12*FT; T0=today(c,PL,P,rd,h,w); r=WRoad(c,h,P,rd,[],mph,nm,wl=300.,trace=T0,w=w); n=len(r.g); un=np.zeros(n,int); stay=np.zeros(n,bool)
    for (i,f),a,b in zip(h,r.s0,r.s0[1:]):
        k=(b-a)/max(1e-6,c.L[i])
        for u,v,ok,_ in KN.get(i,[(0,c.L[i],0,'')]): x,y=(u,v) if f else (c.L[i]-v,c.L[i]-u); un[int(a+x*k):int(math.ceil(a+y*k))]=ok
        if i in stay0: stay[int(a):int(math.ceil(b))]=True
    # stretches without proof; a crossing between two of them belongs to them
    u=[q for q in runs(un) if q[2]!=2]; m=[]
    for a,b,x in u:
        if m and m[-1][2]==x and a-m[-1][1]<60: m[-1][1]=b
        else: m.append([a,b,x])
    short=long=0
    for a,b,x in m:
        if x: continue
        if b-a<SHORTU: short+=b-a
        else:
            for (i,f),p,q in zip(h,r.s0,r.s0[1:]):
                if min(q,b)-max(p,a)>.5*(q-p): stay[int(p):int(math.ceil(q))]=True; STAY.setdefault(i,'no proof for the lane count (%s, %.0f m)'%(next((z for _,_,o,z in KN.get(i,[]) if not o),'no entry'),b-a))
    en=[c.E[h[-e][0]]['b' if h[-e][1]==bool(e) else 'a'] for e in(0,1)]; nb0,nb1=(any(v in(c.E[k]['a'],c.E[k]['b']) for k in NEW) for v in en)
    yR,yL=CU.on(r,P); Q=unsplit(c,h,P,r,yR,mph)
    if Q is not None:
        r=WRoad(c,h,Q,rd,[],mph,nm,wl=300.,trace=T0,w=w); n=len(r.g); un=np.resize(un,n); stay=np.resize(stay,n); yR,yL=CU.on(r,P)
    f=np.ones(n); info=None
    for it in range(3):
        nR,nL,nT=frac(r,'R'),frac(r,'L'),np.array(r.nT,float); full=(np.abs(nR-np.round(nR))<.03)&(np.abs(nL-np.round(nL))<.03)&~r.iJ; N=nT+nR+nL
        room=yL-yR; q=(room-GUT-GUTL)/N; ok=full&np.isfinite(q)&~stay; use=ok&(q>8.5*FT)&(q<13.5*FT)
        if use.sum()>40:
            v=np.where(use,np.clip(q,10*FT,12*FT),np.nan); g=r.g[use]; z=MF(v[use],size=61,mode='nearest'); wv=np.interp(r.g,g,z); far=np.array([np.abs(g-t).min() for t in r.g[::10]]); far=np.repeat(far,10)[:n]; d=float(np.median(z)); wv=np.where(far>400,d+(wv-d)*np.clip((800-far)/400,0,1),wv); wv=GF(wv,45.,mode='nearest')
        else: wv=np.full(n,(11. if mph<45 else 12.)*FT)
        f=wv/w; r.f=f
        # the curb's bulges are bays nobody has read: where it lies more than 5 ft farther out than along the 300 m around, it does not speak
        y=np.where(full&~stay,yR,np.nan); base=y+nR*wv; k=np.flatnonzero(np.isfinite(base)); S=[]
        if len(k)>30:
            sm=np.interp(r.g,r.g[k],MF(base[k],size=min(len(k)//2*2-1,241),mode='nearest')); good=k[np.abs(base[k]-sm[k])<1.5]; 
            p0nT=r.p0+nT; S=[(int(j),float(base[j]+GUT+p0nT[j]*wv[j]-p0nT[j]*w)) for j in good[::4]]   # the line at the right of the through lanes; p0*w: lanes that have ended at the left
        st0=[]   # where the piece stays as today, and where no curb speaks within 60 m, the lanes run on through today's places
        g=np.array([q[0] for q in S]) if S else np.array([-1e9])
        for z in T0:
            j=int(np.hypot(*(r.B.M-z).T).argmin())
            if not stay[j] and (nb0 and j<80 or nb1 and j>n-80): continue
            if stay[j] or np.abs(g-j).min()>60: y0=float((z-r.B.M[j])@r.B.N[j]); st0.append((j,y0+(r.p0[j]+nT[j])*wv[j]-(r.p0[j]+nT[j])*w if not stay[j] else y0))
        r.trace=[r.B.M[j]+r.B.N[j]*yy for j,yy in S+st0]; r.fit([],c,300.); r.f=f; r.cr=np.where(full&~stay,yR,np.nan); r.finish()
    info=dict(narrow=[],short=short); bad=[]; n0=len(NARROW)
    q=np.where(ok&np.isfinite(q),q/FT,np.nan)
    for (i,fw),a,b in zip(h,r.s0,r.s0[1:]):
        v=q[int(a):int(math.ceil(b))]; v=v[np.isfinite(v)]
        if len(v)>25 and np.median(v)<9.9 and i not in stay0: nn=float(np.median(N[int(a):int(math.ceil(b))])); bad.append(i); NARROW.append((i,nm,round(b-a),round(float(np.median(v)),1),round((10-float(np.median(v)))*nn,1))); STAY[i]='lanes of %.1f ft between the curbs'%np.median(v)
    ix={id(v) for i in bad for v in rd.piece(i)}; back=[q for q in EXT if q[0] in ix]
    if back:   # the turn lane laid back into a stretch nobody has looked at does not fit between the curbs there: it goes again, the piece does not
        for q in back: q[1][q[2]]=q[3]; EXT.remove(q)
        del NARROW[n0:]; [STAY.pop(i) for i in bad]; LOGP.append('%s: turn lane not laid back, no room between the curbs: %s'%(nm,sorted({i for i in bad}))); return oneway(c,h,P,rd,PL,KN,CU,mph,nm,stay0)
    borders(c,h,P,r,PL,mph)
    r.stayv=stay; r.un=un; r.wv=wv; r.yR,r.yL=yR,yL; r.S1=S; return r
def twoway(c,h,P,rd,PL,KN,CU,mph,nm):
    A=PF.Road(c,h,P,rd,[],mph,nm+' >',trace=None,w=12*FT); yR,yL=CU.on(A,P); B=PF.Road(c,[(i,not f) for i,f in h[::-1]],P,rd,[],mph,nm+' <',w=12*FT); n=min(len(A.g),len(B.g)); nB=(np.array(B.nT)+frac(B,'R'))[::-1][:n]; nA=(np.array(A.nT)+frac(A,'R'))[:n]; mid=np.maximum(frac(A,'L')[:n],frac(B,'L')[::-1][:n]); M=TW.Mid(rd); kind=[None]*n
    for (i,f),a_,b_ in zip(h,A.s0,A.s0[1:]):
        v=M.piece(i); v=v if f else v[::-1]
        for q in range(int(np.ceil(a_)),min(n,int(np.ceil(b_)))): kind[q]=v[min(len(v)-1,max(0,int(q-a_)))]
    kY=np.array([k=='Y' for k in kind]); mid=np.maximum(mid,np.array([k=='C' for k in kind],float)); room=yL[:n]-yR[:n]-2*GUT; ok=np.isfinite(room)&~A.iJ[:n]
    q=np.where(ok&~kY,room/(nA+nB+mid),np.nan); q=q[np.isfinite(q)&(q>8.5*FT)&(q<13.5*FT)]; w=float(np.clip(round(np.median(q)/FT*2)/2 if len(q)>30 else (11 if mph<45 else 12),10,12))*FT
    yfr=np.full(n,.33)   # a painted strip is as wide as the curbs leave it, 2 to 12 ft; 4 ft where no curb is known
    for a_,b_,v in runs(kY):
        if v: z=(room-(nA+nB)*w)[a_:b_][ok[a_:b_]]/w; yfr[a_:b_]=round(float(np.clip(np.median(z),.17,1.)),2) if len(z)>5 else .33
    pr=[A.B.M[j]+A.B.N[j]*yR[j] for j in range(0,len(A.g),4) if np.isfinite(yR[j])]; pl=[A.B.M[j]+A.B.N[j]*yL[j] for j in range(0,len(A.g),4) if np.isfinite(yL[j])]
    TW.Two.own={**TW.Two.own,nm:{**TW.Two.own.get(nm,{}),'w':w,'yfr':yfr}}; t=TW.Two(c,h,P,rd,[],mph,nm,outer=(np.array(pr).reshape(-1,2),np.array(pl).reshape(-1,2))); t.lanes=len(q); return t
def final():
    CT=os.environ.get('LAPCITY',S10+'charlotte_city.bytes'); c=St.City(CT); PL=St.Lanes(os.environ.get('CPLAN',S10+'charlotte_laneplan_read.bytes')); NM=set(filter(None,os.environ.get('CITYNAME','').split('|')))
    if not hasattr(c,'L'): c.L=[e['length'] for e in c.E]
    CH,P=RL.chains(c); rd=PF.Read(c,[f for f in(os.environ.get('STRIPS',''),'rd10/city_all.txt') if f]); PF.Road.own={}; KN=known(); CU=Curbs(os.environ.get('CURBS',CB+'curb_albemarle.tsv')); MPH={int(q['piece']):float(q['speed_mph'] or 0) for q in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t')}
    stay0={int(v) for v in os.environ.get('STAY0','').replace(',',' ').split()}; STAY.update({i:'as ordered' for i in stay0}); O,cut={},{}
    mids_today(c,PL,P,0,True,0); hand=set(PL.d38) if os.environ.get('KEEPLAID','1')=='1' else set(); stay0|=hand; STAY.update({i:'laid before' for i in hand}); STOPPED.clear()
    M=[h for h in CH if c.E[h[0][0]]['cls'] in(2,3,4) and not c.E[h[0][0]]['link'] and not c.E[h[0][0]]['roundabout'] and sum(c.L[i] for i,_ in h)>250 and (not NM or c.E[h[0][0]]['name'] in NM)]
    M.sort(key=lambda h:(c.E[h[0][0]]['oneway'],-sum(c.L[i] for i,_ in h))); NEW.clear(); EASED.clear(); SPLITS.clear()
    T2=[]; EVEN.clear()
    for h in M:
        if T2 is not None and c.E[h[0][0]]['oneway']: evenup(c,P,O,T2); T2=None   # the one-way halves ease to the two-way streets as these stand at the end
        i0=h[0][0]; e=c.E[i0]; nm='%s %d'%(e['name'],i0); mph=(lambda q:q[int(np.searchsorted(np.cumsum([l for _,l in q]),sum(l for _,l in q)/2))][0])(sorted((MPH.get(i,0) or 30.,c.L[i]) for i,_ in h))
        if all(i in stay0 for i,_ in h): continue
        if os.environ.get('VERB'): print(time.strftime('%H:%M:%S'),nm,round(sum(c.L[i] for i,_ in h)),flush=True)
        ch=settle(c,rd,KN,h)+(0 if e['oneway'] else settle(c,rd,KN,h,False)); LOGP.append('%s: %d m of lane count settled beside proven stretches'%(nm,ch))
        if e['oneway']:
            try: r=oneway(c,h,P,rd,PL,KN,CU,mph,nm,stay0)
            except Exception as x: os.environ.get("VERB") and __import__("traceback").print_exc(); STOPPED.append((nm,round(sum(c.L[i] for i,_ in h)),type(x).__name__,str(x)[:90])); STAY.update({i:'stopped' for i,_ in h}); continue
            O[nm]=r; [NEW.setdefault(i,[]).append(r) for i,_ in h if i not in STAY]; cut[nm]=[(i,a,b) for (i,_),a,b in zip(h,r.s0,r.s0[1:]) if i not in STAY]
        else:
            if any(i in stay0 for i,_ in h): STAY.update({i:'its street was laid before in part' for i,_ in h if i not in STAY}); continue
            try: t=twoway(c,h,P,rd,PL,KN,CU,mph,nm)
            except Exception as x: os.environ.get("VERB") and __import__("traceback").print_exc(); STOPPED.append((nm,round(sum(c.L[i] for i,_ in h)),type(x).__name__,str(x)[:90])); STAY.update({i:'stopped' for i,_ in h}); continue
            T2.append((t,h)); O[t.A.name]=t.A; O[t.B.name]=t.B; [NEW.setdefault(i,[]).extend([t.A,t.B]) for i,_ in h]; cut[t.A.name]=[(i,a,b) for (i,_),a,b in zip(h,t.A.s0,t.A.s0[1:])]; cut[t.B.name]=[(i,a,b) for (i,_),a,b in zip(t.B.ch,t.B.s0,t.B.s0[1:])]
        [missing(c,r_,P) for r_ in O.values() if not hasattr(r_,'miss')]; STREETS.append((nm,'one way' if e['oneway'] else 'two ways',round(sum(c.L[i] for i,_ in h)),mph))
    if T2: evenup(c,P,O,T2)
    TURNS.clear(); turnroads(c,O,P,rd,cut); MOUTHS.clear(); mouths(c,O,P,PL); LOGP.append('openings where turn roads cross the other half: %d'%openings(O))
    final.note=LOGP; final.O=O; final.P=P; final.PL=PL; final.rd=rd; return O,c,cut
final.note=LOGP
if __name__=='__main__':
    O,c,cut=final(); mi=lambda L:sum(c.L[i] for i in L)/1609.34
    for s in STREETS: print(*s)
    for nm,r in O.items():
        F=r.check() if hasattr(r,'check') else []; print(nm,'%.0f m'%r.L,'lanes',[(a,b,x) for a,b,x in PF.runs(r.nT)][:14],'width ft',(np.round(np.percentile(r.wv,[0,50,100])/FT,1) if hasattr(r,'wv') else round(r.w/FT,1)),'curb places',len(getattr(r,'S1',[])),'own checks fail',len(F),collections.Counter(q[0] for q in F) if F else '')
    print('turn roads:'); [print('  ',*q) for q in TURNS]
    print('halves led straight on:'); [print('  ',*q) for q in SPLITS]
    print('borders eased:'); [print('  ',*q) for q in EASED]
    print('stay as today:',len(STAY),'pieces, %.2f mi'%mi(STAY)); [print('  ',i,c.E[i]['name'],round(c.L[i]),v) for i,v in sorted(STAY.items()) if v!='as ordered']; print('under 10 ft:',NARROW)
