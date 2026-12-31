# prof2plan.py BASE_PLAN CITY OUT_PLAN : the profiles of the lap (lap7.py) as records and rows of the game's lane plan. One street, one smooth line: every number here comes from the profile, nothing is fitted per piece.
#   per piece: the set of all lanes that stand anywhere on it (closed lanes included), S = the middle of that set, left/right = the profile's pavement edges, every 5 m; kind 28 = where a lane of the set is not there, kind 10 = taper lengths, kind 16 = these edges and lanes rule, 31 = lane width
import sys,json,struct,csv,os,importlib; BA,CT,OUT=sys.argv[1:4]; sys.argv=['x']; lap7=importlib.import_module(os.environ.get('LAP','lap7'))
import profile as PF,numpy as np,roadline as RL,street as St
def inp(s,gl,L): h=1.27 if gl==8 else 1.88; return round(min(max(s,h),L-h),2) if L>2*h+.5 else s   # an arrow whose middle lies on the last meter of a piece would be cut at the node: it moves in by a meter at most (12-30: 22 of the 511 on this lap)
O,_,cut=lap7.final(); c=St.City(CT); l=St.Lanes(BA); R,rest=St.rules(l); OWN={0,1,2,4,5,6,7,8,9,10,11,12,13,14,15,28,29,30,31,32,33,34,35,36,37,38,39}
OW={1:5,2:6,3:7,4:8,5:21}; ROWS={}; LOG=[]; WARN=[]
def across(P,s,M):   # where the line square to the piece at its station s meets the curve M -> metres to the left
    p=St.at(P,[s])[0]; t=np.array(St.tan(P,s)); n=np.array([-t[1],t[0]]); d=M-p; u=d@t; v=d@n; near=np.abs(v)<40; k=np.flatnonzero(((u[:-1]<=0)&(u[1:]>0)|(u[:-1]>=0)&(u[1:]<0))&near[:-1])
    if not len(k): 
        w=np.where(near&np.isfinite(u),np.abs(u),1e9); j=int(w.argmin())
        if not w[j]<3: return np.nan
        for j2 in(j-1,j+1):   # the curve ends just before the square: straight on (its last place as it is stood a foot beside where the line and the piece are not parallel)
            if 0<=j2<len(u) and np.isfinite(u[j2]) and abs(u[j]-u[j2])>.05 and abs((v[j]-v[j2])/(u[j]-u[j2]))<1.5: return float(v[j]-u[j]*(v[j]-v[j2])/(u[j]-u[j2]))
        return float(v[j])
    j=k[np.abs(v[k]).argmin()]; f=-u[j]/(u[j+1]-u[j]); return float(v[j]+f*(v[j+1]-v[j]))
EXIT,SHORT=getattr(lap7,'EXIT',{}),getattr(lap7,'SHORT',{}); ONE=getattr(lap7,'ONE',{}); LOG+=lap7.final.note; TWO=list(dict.fromkeys(r.two for r in O.values() if getattr(r,'two',None)))   # ramps that leave as a lane of the road | an exit lane shorter than its own taper: the ramp's zone draws it (row 6) | one lane that joins beside the shoulder
nt=lambda r,g:[z for z in r.slots if z.kind=='T' and z.o0<=g<=z.c1]
ONLY={(14495,'R'),(10117,'R'),(13700,'R')}; ARR={}
# code 8 = the word ONLY by itself, its middle at the station (the game paints it since 12-30: CityMeshes.ReadPaint.cs)
AHEAD=2.44+1.5   # the word follows its arrow; the game lays the pair so that the word's far end stands where the arrow's would: the arrow stays at its place when the pair goes on by the word and the gap
word=lambda r,z,st: any(abs(st-v)<.6 and (k is None or k==z.k) for v,k in [(u if isinstance(u,(list,tuple)) else (u,None)) for u in tuple(getattr(r,'only',()))+tuple(map(tuple,r.own.get(r.name,{}).get('only',())))])   # arrows with ONLY behind them on the photo: own['only'] = [[station, lane k], ..]
for nm,r in O.items():   # arrows: every turn lane 18 m before its end and 37 m before that; at a stop bar the through lanes beside them too, the outer one with a right turn where no right-turn lane stands beside it
    q=[]
    for z in r.slots:
        if z.kind=='T' : continue
        for d in(18.,55.):
            if z.c0-d>z.o1+4: q.append((z,z.c0-d,1 if z.side=='L' else 4))
    for j in (q[0] for q in r.bars()):
        tl=[z for z in r.slots if z.kind!='T' and abs(z.c1-j)<30 and z.c1<=j+1]
        if not tl: continue
        T=sorted(nt(r,j-3),key=lambda z:z.k); rt=any(z.kind=='R' and -2<j-z.c1<70 for z in r.slots)
        for d in(18.,55.):
            if any(z.o1+4<j-d for z in tl): q+=[(z,j-d,getattr(r,'tmix',6) if z is T[-1] and not rt else 2) for z in T if z.o1<j-d and z.c0>j-d]
    q+=[(r.slots[0],g_,4) for g_ in getattr(r,'own_arrows',())]   # a slip roadway's own right-turn arrows, read on the photo
    if getattr(r,'photo_arrows',None) is not None:   # every arrow of this street stands where the photo has it: (station, code), in the outermost lane that may go there
        q=[]
        for g_,cd,*k_ in r.photo_arrows:   # (station, code[, lane]): the lane by its number where two turn lanes lie side by side
            Z=[z for z in r.slots if z.o0+.45*(z.o1-z.o0)-1<=g_<=z.c1+1]; L_=[z for z in Z if z.kind=='L']; R_=[z for z in Z if z.kind=='R']; T_=sorted([z for z in Z if z.kind=='T'],key=lambda z:z.k)
            if k_:
                Z=[z for z in Z if z.k==k_[0]]
                if Z: q.append((Z[0],g_,cd))
                else: WARN.append((r.ch[0][0],'arrow without its lane',g_,k_))
                continue
            z=(L_ or T_)[0] if cd in(1,3) else (R_ or T_[::-1])[0] if cd in(4,6,8) else T_[0]; q.append((z,g_,cd))
    ARR[nm]=lap7.arrowfix(r,q) if hasattr(lap7,'arrowfix') else q
def own(y,a,b):   # a line's place outside its own stretch: straight on (the profile's value there may belong to the next lane: 12 ft hooks at stop bars)
    y=np.array(y,float); n=len(y); a,b=int(max(0,a)),int(min(n,b)); k=np.arange(n); ok=np.flatnonzero(np.isfinite(y[a:b]))+a
    if len(ok)<2: return y
    p,q=ok[0],ok[-1]; w=min(3,q-p); g0,g1=(y[p+w]-y[p])/w,(y[q]-y[q-w])/w; y[:p]=y[p]+g0*(k[:p]-p); y[q+1:]=y[q]+g1*(k[q+1:]-q); return y
LN={nm:[(y,int(a),int(b),ds+(3 if col=='y' else 0),r.xy(own(y,a,b))) for y,a,b,col,ds in r.lines() if col=='w' or getattr(r,'two',None)] for nm,r in O.items()}; NLN=0
for nm in LN:   # a line that jumps sideways from one metre to the next is two lines (the yellow one where a left-turn lane begins at a side street: the Harris link at 332 m)
    q_=[]
    for y,a,b,ds,M in LN[nm]:
        d=np.hypot(*np.diff(M[a:b+1],axis=0).T) if b-a>2 else np.zeros(0); k=[a+int(j) for j in np.flatnonzero(np.nan_to_num(d)>1.9)]; e=a
        for j in k+[None]:
            z=b if j is None else j
            if z-e>1:
                M2=M
                if k: M2=M.copy(); M2[:max(0,e)]=np.nan; M2[z+1:]=np.nan
                q_.append((y,e,z,ds,M2))
            e=z+1
    LN[nm]=q_
WED=set()
for nm,r in O.items():   # where a slip roadway leaves or joins its host, square to its first metre is not square to the host: the wedge between them belongs to the host's next | last piece
    if not getattr(r,'at_host',None): continue
    h,way,nd=r.at_host; H=O[h]; i=r.ch[0][0]; P=np.array(c.P[i],float)[:,:2]; L=float(St.cum(P)[-1]); s=.06 if way=='out' else L-.06; p=St.at(P,[s])[0]; t=np.array(St.tan(P,s))
    for y,a,b,ds,M in list(LN[nm]):
        if (way=='out' and a>1) or (way=='in' and b<r.L-1.5): continue
        u=(M-p)@t; k=np.flatnonzero((u[:-1]<0)&(u[1:]>=0)); k=k[(k<25) if way=='out' else (k>r.L-25)]
        if not len(k): continue
        g0=float(k[0]+(-u[k[0]])/(u[k[0]+1]-u[k[0]])); gap=g0 if way=='out' else r.L-g0
        if not .25<gap<24: continue
        n=len(H.g); M2=np.full((n,2),np.nan); a_,b_=(nd-1.,nd+gap+.3) if way=='out' else (nd-gap-.3,nd+1.)
        for j in range(int(a_)-1,min(n,int(b_)+3)): q=j-nd if way=='out' else r.L-(nd-j); q0=min(max(q,0.),r.L); e=M[int(min(q0,len(M)-2))]; e2=M[int(min(q0,len(M)-2))+1]; M2[j]=e+(e2-e)*(q-int(min(q0,len(M)-2)))
        # ...and as long as the slip's line still runs on the host's own paving: there the game cuts the slip's paving back to the host's edge, and the line would be painted by nobody (12-30: the exit from Harris to the northeast, the channel to Cameron)
        Q=[]; m_=range(int(max(0,a)),int(min(b,60))+1) if way=='out' else range(int(b),int(max(a,r.L-60))-1,-1)
        for q in m_:
            if q>=len(M) or not np.isfinite(M[q]).all(): break
            s_,v_=H.sy(M[q])[:2]; w_=int(round(float(s_)))
            if not 0<=w_<n or not H.ER[w_]<v_<H.EL[w_]: 
                if Q and (Q[-1][0]-nd)*(1 if way=='out' else -1)>gap: break
                Q=[] if not Q else Q; continue
            Q.append((float(s_),*M[q]))
        Q=[t_ for t_ in Q if (t_[0]-nd)*(1 if way=='out' else -1)>-.5]; far=0.
        if len(Q)>4:
            Q=np.array(Q); Q=Q[Q[:,0].argsort()]; far=(Q[-1,0]-nd) if way=='out' else nd-Q[0,0]
            if gap+1.5<far<60:
                for j in range(n):
                    if way=='out' and nd+gap<j<=Q[-1,0]+1 or way=='in' and Q[0,0]-1<=j<nd-gap: M2[j]=[np.interp(j,Q[:,0],Q[:,1]),np.interp(j,Q[:,0],Q[:,2])]
                if way=='out': b_=float(Q[-1,0])
                else: a_=float(Q[0,0])
        LN[h].append((np.where(np.isfinite(M2[:,0]),0.,np.nan),nd+.01 if way=='out' else a_,b_ if way=='out' else nd-.01,ds,M2)); WED.add(id(M2)); print('WEDGE',nm,'%.1f m'%gap,'on the host as far as %.0f m'%far if far else '')
def thin(K,tol=.008,X=None):   # places that lie on the straight between their neighbors go; the game lays the line as points on the ground (PwWorld), so the straight between two of them has to hold there too (12 mm)
    if len(K)<3: return K
    d=np.abs(K[:,1]-np.interp(K[:,0],K[[0,-1],0],K[[0,-1],1]))/tol
    if X is not None: t=X[-1]-X[0]; t=t/max(1e-6,np.hypot(*t)); d=np.maximum(d,np.abs((X-X[0])@np.array([-t[1],t[0]]))/.012)
    j=int(d[1:-1].argmax())+1
    if d[j]<1: return K[[0,-1]]
    return np.r_[thin(K[:j+1],tol,None if X is None else X[:j+1]),thin(K[j:],tol,None if X is None else X[j:])[1:]]
def on_ground(P,K):   # (metre of the piece, metres to the left) -> world, as the game does it
    p=St.at(P,K[:,0]); t=np.array([St.tan(P,s) for s in K[:,0]]); return p+np.c_[-t[:,1],t[:,0]]*K[:,1:2]
def along(P,L,X):   # a curve beside a line that bends sharply (a slip roadway leaves its node from the middle of the host road): the points of the curve in their order, each with the place of the piece it stands square to -> [(s, metres to the left)], places only going up. Asked the other way round (a point of the curve for every place of the piece) the curve ran back and forth where the piece bends
    sg=np.arange(.05,L-.04,.1); p=St.at(P,sg); t=np.array([St.tan(P,s) for s in sg]); C=[]
    for q in X:
        u=((q-p)*t).sum(1); k=np.flatnonzero((u[:-1]>=0)&(u[1:]<0)|(u[:-1]<=0)&(u[1:]>0)); o=[]
        for j in k:
            f=u[j]/(u[j]-u[j+1]); s=sg[j]+.1*f; a_=St.at(P,[s])[0]; t_=np.array(St.tan(P,s)); v=float((q-a_)@np.array([-t_[1],t_[0]])); e=float(np.hypot(*(a_+np.array([-t_[1],t_[0]])*v-q)))
            if e<.03 and abs(v)<30: o.append((float(s),v))
        C.append(o)
    best=[];   # the most places in rising order, the ones that go on evenly before others
    for i_,o in enumerate(C):
        for s,v in o:
            z=(1.,None)
            for w,b_,j_,s_,_ in best[-60:]:
                if j_<i_ and s_<s-.02:
                    c_=w+1.-.02*(i_-j_-1)-.01*abs(s-s_)
                    if c_>z[0]: z=(c_,(j_,s_))
            best.append((z[0],z[1],i_,s,v))
    if not best: return []
    m=max(best,key=lambda q:q[0]); ix={(q[2],q[3]):q for q in best}; O_=[]
    while m is not None: O_.append((m[3],m[4])); m=ix[m[1]] if m[1] else None
    return O_[::-1]
def unfold(P,L,K):   # (12-30) the game lays the way between two places of a line in the piece's own measure. Where the piece bends tighter than the line lies beside it, that way turns back on itself (a zigzag in the edge line of the slip from Harris at (6478,13011)): the line is split there, and the bit between the two places becomes a line of its own, at places of the piece where the way is straight
    def way(q0,q1):
        m=max(3,int(abs(q1[0]-q0[0])/.25)+1); w=on_ground(P,np.c_[np.clip(np.linspace(q0[0],q1[0],m),0,L),np.linspace(q0[1],q1[1],m)]); return np.hypot(*np.diff(w,axis=0).T).sum(),np.hypot(*(w[-1]-w[0]))
    def roots(q):
        sg=np.arange(.05,L-.04,.05); p=St.at(P,sg); t=np.array([St.tan(P,s) for s in sg]); u=((q-p)*t).sum(1); k=np.flatnonzero((np.sign(u[:-1])!=np.sign(u[1:]))&(np.abs(u[:-1])+np.abs(u[1:])<1.5)); return [(float(sg[i]),float((q-p[i])@np.array([-t[i][1],t[i][0]]))) for i in k if abs((q-p[i])@np.array([-t[i][1],t[i][0]]))<40]
    o=[]; cur=[tuple(K[0])]
    for q0,q1 in zip(K[:-1],K[1:]):
        w,c_=way(q0,q1)
        if w>1.25*c_ and w-c_>.6:
            o.append(cur); cur=[tuple(q1)]; W0,W1=on_ground(P,np.array([q0,q1])); m=max(1,int(np.ceil(c_/1.2)))
            for i in range(m):
                A_,B_=W0+(W1-W0)*i/m,W0+(W1-W0)*(i+1)/m; best=None
                for ra in roots(A_):
                    for rb in roots(B_):
                        if abs(ra[0]-rb[0])<.02: continue
                        w_,c2=way(ra,rb); e=w_-c2+np.hypot(*(on_ground(P,np.array([ra]))[0]-A_))+np.hypot(*(on_ground(P,np.array([rb]))[0]-B_))
                        if best is None or e<best[0]: best=(e,ra,rb)
                print('FOLD',nm_[0],'%.1f to %.1f m'%(q0[0],q1[0]),'at (%.1f,%.1f)'%tuple((A_+B_)/2),'%.2f m'%c_,'bit of its own' if best and best[0]<.2 else 'left open',best and round(best[0],2))
                if best and best[0]<.2: o.append(sorted(best[1:]))
        else: cur.append(tuple(q1))
    o.append(cur); return [q for q in o if len(q)>1]
nm_=['']
def whites(nm,r,P,L,a,b,x,n=0,head=True):   # the white lines of the profile on this piece: rows of kind 36 (style, number, place, metres to the left) and one of kind 37 (the street's own metre at the piece's start, for the rhythm of the broken lines)
    global NLN; O_=[(1 if r.noy else 0,0,37,round(float(a),2),0.)] if head else []; n0=n   # 1 = the profile says there is no yellow line here (the slip from Harris had the rules' own line beside the profile's)
    for y,la,lb,ds,M in LN[nm]:
        u,v=max(a,la),min(b,lb)
        if v-u<.4: continue
        s0,s1=sorted((min(L,max(0.,x(u))),min(L,max(0.,x(v))))); j0,j1=int(max(0,u-14)),int(v+15); K=[]; st_=3.
        D_=M[max(0,int(u)):int(v)+1]; D_=D_[np.isfinite(D_).all(1)]; D_=D_[::3]; D_=np.diff(D_,axis=0) if len(D_)>2 else np.zeros((0,2))
        if len(D_)>1 and np.abs(np.degrees(np.arctan2(D_[:-1,0]*D_[1:,1]-D_[:-1,1]*D_[1:,0],(D_[:-1]*D_[1:]).sum(1)))).max()>2.: st_=.75   # a bend: no chord may turn by more than 5 degrees
        if getattr(r,'is_slip',False) or id(M) in WED:
            Z_=M[int(round(u)):int(round(v))+1]; Z_=Z_[np.isfinite(Z_).all(1)]; K=along(P,L,Z_); K=K if len(K)>1 or not id(M) in WED else []
            if len(K)>1 and u<=a+.6 and .02<K[0][0]<1.5: k_=min(1.,(K[1][1]-K[0][1])/max(.3,K[1][0]-K[0][0]),key=abs); K=[(0.,K[0][1]-k_*K[0][0])]+list(K)   # the line comes over the joint from the piece before: it begins at the joint, not a yard behind it
            if len(K)>1 and v>=b-.6 and .02<L-K[-1][0]<1.5: k_=min(1.,(K[-1][1]-K[-2][1])/max(.3,K[-1][0]-K[-2][0]),key=abs); K=list(K)+[(L,K[-1][1]+k_*(L-K[-1][0]))]
        for s in np.linspace(s0,s1,max(2,int((s1-s0)/st_)+1)) if not K else ():
            z=across(P,min(max(s,.05),L-.05),M[j0:j1])
            if np.isfinite(z): K.append((s,z))
        if len(K)<2: WARN.append((i_[0],'line without a place',round(u),round(v))); continue
        if K[-1][0]-K[0][0]<.3: continue
        nm_[0]=nm
        for K_ in unfold(P,L,thin(np.array(K),X=on_ground(P,np.array(K)))): O_+=[(ds,n,36,round(float(s),2),round(float(z),3)) for s,z in K_]; n+=1; assert n<256
    YB=[(r.sy(((p[0]+q[0])/2,(p[1]+q[1])/2))[0],[(np.array(p),np.array(q))],6) for p,q in getattr(r,'ybars',{}).get(nm,())]   # slanted yellow bars, read on the photo
    WB=[]
    for q0,q1,sp,ln in PF.Road.own.get(nm,{}).get('wbars',()) if not getattr(r,'two',None) else ():   # slanted white bars across a wide paved shoulder: from the outer edge forward to the lanes' edge line
        for q in np.arange(q0,q1-ln+.1,sp): j0_,j1_=int(round(q)),int(round(q+ln)); WB.append((float(q+ln/2),[(r.xy(r.ER+.25)[j0_],r.xy(r.lo2-.1)[j1_])],5))
    WB+=[((p_[0]+q_[0])/2,[tuple(RL.at(r.B.M+r.B.N*v,r.g,np.array([u]))[0] for u,v in(p_,q_))],5) for p_,q_ in PF.Road.own.get(nm,{}).get('wmark',())]   # single white bars read on the photo (hatching beside a right-turn slip, chevrons)
    for e,bars,sty in (([(*z,5) for z in r.chevrons()] if not getattr(r,'two',None) else [])+YB+WB):   # chevrons of a hatched strip: bars one foot wide, each a line of its own (style 5 white)
        if not a<=e<b: continue
        for p,q in bars:
            o=[]
            for z in(p,q): u=np.hypot(*(St.at(P,np.arange(0,L+.01,.1))-z).T); s=float(u.argmin()*.1); t=np.array(St.tan(P,s)); o.append((s,float((z-St.at(P,[s])[0])@np.array([-t[1],t[0]]))))
            if abs(o[1][0]-o[0][0])<.05: continue
            o.sort(); O_+=[(sty,n,36,round(s,2),round(v,3)) for s,v in o]; n+=1; assert n<256
    NLN+=n-n0; return O_
def sides(r,on,p0,p1):   # places (per station, in the road's own measure) of the lanes' sides p0 .. p1+1, from the middle outward; a lane that is not there has no width
    n=len(r.g); top=np.full(n,np.nan)
    for z,y0,y1 in r.band:
        if z in on: top=np.fmax(top,y0)
    o=[top]
    for p in range(p0,p1+1):
        v=np.full(n,np.nan)
        for z,y0,y1 in r.band:
            if z in on and z.k==p: v=np.fmin(v,y1)
        o.append(np.fmin(o[-1],v))
    return o
def side_rows(P,L,r,on,p0,p1,a,b,x,dr):   # rows of kind 38 for one direction of a piece
    R_=[]; kn=np.r_[.05,np.arange(3.,L-1.5,3.),L-.05] if L>6 else np.array([.05,L/2,L-.05]); j0,j1=int(max(0,a-20)),int(b+21)
    for j,y in enumerate(sides(r,on,p0,p1)):
        M=r.xy(y)[j0:j1]; k=np.isfinite(M).all(1); M=M[k]
        if len(M)<2: WARN.append((i_[0],'side %d without a place'%j)); return []
        v=np.array([across(P,s,M) for s in kn]); ok=np.isfinite(v)
        if ok.sum()<2: WARN.append((i_[0],'side %d without a place'%j)); return []
        R_+=[(dr,j,38,round(float(s),2),round(float(z),3)) for s,z in thin(np.c_[kn,np.interp(kn,kn[ok],v[ok])])]
    for p in range(p0+1,p1+1):   # a strip that belongs to no lane, between lane p-1 and lane p (guide island, hatched strip): rows of kind 39
        n=len(r.g); u,v=np.full(n,np.nan),np.full(n,np.nan)
        for z,y0,y1 in r.band:
            ok=np.isfinite(y0)&np.isfinite(y1)&(np.nan_to_num(y0-y1)>.6)
            if z in on and z.k==p-1: u=np.where(ok,y1,u)
            if z in on and z.k==p: v=np.where(ok,y0,v)
        w=np.nan_to_num(u-v); w[w<.15]=0; g_=[(x(k),float(w[k])) for k in range(int(max(0,a)),int(min(n,b+1))) if w[k]>0]
        if len(g_)>2: g_=sorted((min(L,max(0.,s)),z) for s,z in g_); R_+=[(dr,p-p0,39,round(float(s),2),round(float(z),3)) for s,z in thin(np.array([(g_[0][0]-.5,0.)]+g_+[(g_[-1][0]+.5,0.)]),tol=.05)]
    return R_
def yel34(r,P,L,a,b,x):   # the yellow line of a one-way road at this piece, from the profile (rows of kind 34, every 2 m; 98 = none): without them the game's own rule draws it along the pavement's left side, also between a turn road and the street it leaves (12-31)
    n=len(r.g); hi=r.hi.copy(); [hi.__setitem__(slice(max(0,int(z.c1)-2),int(z.c1)+2),hi[max(0,int(z.c1)-3)]) for z in r.slots if z.kind=='L' and z.side=='L' and z.c0==z.c1 and 5<z.c1<n-3 and hi[int(z.c1)-3]-hi[int(z.c1)+2]>1.]; Y=r.xy(hi-.05); off=r.noy|r.iJ|~np.isfinite(r.hi) if np.ndim(r.iJ) else np.zeros(n,bool)|r.noy|~np.isfinite(r.hi); off=off.copy()
    if r.gap is not None: off|=r.gap
    for u,v,*_ in tuple(getattr(r,'blank',()))+tuple(r.open): off[int(max(0,u)):int(v)+1]=True
    for u,v,*_ in r.wh: off[int(max(0,u-2)):int(v)+1]=True   # the line jumps where the turn lane ends
    J=np.unique(np.r_[int(np.ceil(a)),np.arange(int(np.ceil(a)),int(b)+1,2),int(b)]); J=J[(J>=0)&(J<n)]; o=[]; last=None
    for j in J:
        s=float(min(L,max(0.,x(j)))); z=np.nan if off[j] else across(P,min(max(s,.05),L-.05),Y[max(0,j-14):j+15]); z=float(z) if np.isfinite(z) else 98.
        if last and z<90 and last[1]<90 and abs(z-last[1])>.5: m_=sorted((s,last[0])); o+=[(0,0,34,round(m_[0]+.05,2),98.),(0,0,34,round(m_[1]-.05,2),98.)]   # it never jumps
        o.append((0,0,34,round(s,2),round(z,3))); last=(s,z)
    if len(o)>1 and o[0][3]!=o[-1][3]:
        q=sorted(o,key=lambda v:v[3]); q[0]=q[0][:3]+(0.,q[0][4]); q[-1]=q[-1][:3]+(round(L,2),q[-1][4]); return q
    return o
i_=[0]
for nm,r in O.items():
    if getattr(r,'two',None): continue
    g=r.g; EL=r.xy(r.EL); ER=r.xy(r.ER)
    assert all(f for _,f in r.ch)
    for i,a,b in cut[nm]:
        assert c.E[i]['oneway']; P=np.array(c.P[i],float)[:,:2]; L=float(St.cum(P)[-1]); k=L/(b-a)
        on=[z for z in r.slots if min(b,z.c1)-max(a,z.o0)>3. and not(z.c0==z.c1 and z.o0<a and z.c1-a<10 and z.c1<b-3)]   # (a bay that ends a few metres behind the node of its way across ends at the node)
        fr=lambda z,t:(lambda w:w*w*(3-2*w))(min(1.,max(0.,(t-z.o0)/(z.o1-z.o0)))) if z.o1>z.o0 else 1.
        q_=[z for z in on if z.kind!='T' and z.o0>a and fr(z,b)<.25 and z.c1>b+1]   # a turn lane that has opened by less than a quarter where the piece ends belongs to the next piece (the pavement's edge comes from the profile either way). With it the set of lanes had two closed ones at one side only, and today's street behind the joint moved over by half a lane (University City Boulevard 4034 | 4015, 12-30)
        if q_: print('LANE of the next piece',nm,i,[(z.kind,z.side,z.k,round(z.o0),round(z.o1),'%.0f %% open'%(100*fr(z,b))) for z in q_]); on=[z for z in on if z not in q_]
        if not on: WARN.append((i,'no lane')); continue
        p0,p1=min(z.k for z in on),max(z.k for z in on); N=p1-p0+1; 
        while N>max(OW) and any(z.kind!='T' and z.k in(p0,p1) for z in on):   # the game's one-way streets end at five lanes: the shorter outermost turn lane is drawn with its lines and its pavement, but no car is sent into it (Harris at J W Clay: two left, three through, one right)
            q_=min((z for z in on if z.kind!='T' and z.k in(p0,p1) and all(w.kind!='T' for w in on if w.k==z.k)),key=lambda z:min(b,z.c1)-max(a,z.o0),default=None)
            if q_ is None: break
            WARN.append((i,'%d lanes, without lane %d'%(N,q_.k))); on=[z for z in on if z.k!=q_.k]; p0,p1=min(z.k for z in on),max(z.k for z in on); N=p1-p0+1
        if N not in OW: WARN.append((i,'%d lanes'%N)); continue
        mid=r.xy(r.r0-(p0+N/2)*r.w); mk=0
        for p in range(p0,p1+1):
            z=[z for z in on if z.k==p]; kd={x.kind for x in z}
            if kd and 'T' not in kd: mk|=1<<(p-p0)
        i_[0]=i; rec=l.r[i]; frm=c.E[i]['prof']; to=OW[N]; fl=1|8|16|(4 if r.shR>.9 or any(max(getattr(z,'sh',(0,0)))>1.4 and z.kind=='R' for z in on) else 0); l.r[i]=bytes([frm,255 if to==frm else to,fl,N,0,0,mk,0]); m=max(1,int(L//5)); s0=(L-(m-1)*5)/2; kn=np.r_[0,s0+5*np.arange(m),L]
        A=np.array([[across(P,min(max(s,.05),L-.05),M) for M in(EL,ER,mid)] for s in kn])
        for q in range(3):
            ok=np.isfinite(A[:,q]); 
            if not ok.all(): WARN.append((i,'no place at %d of %d knots'%((~ok).sum(),len(ok)))); A[:,q]=np.interp(kn,kn[ok],A[ok,q]) if ok.any() else 0
        for z in on:   # RULE (12-31): a turn lane that ends full at an opening keeps the pavement's edge to the end of the piece; the drop stands at the joint, not in the last 5 m before it
            q=0 if z.side=='L' else 1; sg=1 if q==0 else -1
            if z.kind!='T' and z.c0==z.c1 and b-8<z.c1<b+3:
                t=(z.c1-a)*k-1.5; u=np.flatnonzero(kn<t)
                if len(u) and sg*(A[u[-1],q]-A[-1,q])>1.: A[u[-1]+1:,q]=A[u[-1],q]
        l.put(i,L,np.c_[kn,A[:,2]],np.c_[kn,A[:,0]],np.c_[kn,-A[:,1]],step=5.); rw=[(0,0,16,0.,0.)]; TO_,TC_=[],[]
        # closed lanes, per side: how many of the outer lanes are not there from where to where. A lane that begins behind another one: the rows overlap over the taper (two closed goes to one closed)
        x=lambda s:round((s-a)*k,2); tO=tC=None; openA=openB=True; J=r.iJ; inJ=lambda u,v:v-u<1.5 or J[int(max(0,u+1)):int(max(u+2,v-1))].all()
        for side,sd in((0,'L'),(1,'R')):
            byk={}; [byk.setdefault(z.k,[]).append(z) for z in on if z.side==sd]; ev=[]; m0=0
            for p,zz in byk.items():
                zz.sort(key=lambda z:z.o0); z=zz[0]
                if z.o1>a+1 and not(z.o0==z.o1 and (z.o1-a<8 or inJ(a,z.o1))): m0+=1; ev.append((z.o0,max(z.o1,z.o0+6.),1))
                for z,z2 in zip(zz,zz[1:]+[None]):
                    if z.kind=='R' and z.c0==z.c1 and z2 is None and 1<b-z.c1<8 and not inJ(z.c1,b): ev.append((b-7.,b-1.01,-1))
                    elif z.c1<b-1 and not(z.c0==z.c1 and z2 is None and (b-z.c1<8 or inJ(z.c1,b))): ev.append((z.c0,max(z.c1,z.c0+6.),-1))
                    elif z.c1>=b-1 and z.c0<b-1 and z.c1>z.c0: ev.append((z.c0,z.c1,-1))
                    if z2 is not None: ev.append((z2.o0,max(z2.o1,z2.o0+6.),1))
            ev.sort(); E=[]
            for t0,t1,d in ev:
                if E and abs(E[-1][0]-t0)<2 and abs(E[-1][1]-t1)<2 and (E[-1][2]>0)==(d>0): E[-1][2]+=d
                else: E.append([t0,t1,d])
            m=m0; st=(-1e9,0.); 
            for t0,t1,d in E+[[1e9,1e9,0]]:
                if m>0:
                    a0=0. if st[0]<-1e8 or st[1]<=a+1 else x(st[0]); a1=L if t1>1e8 or t0>=b-1 else x(t1)
                    if a1-a0<6 and L>14: a1=max(a1,6.) if a0==0. else a1; a0=min(a0,L-6.) if a1==L else a0
                    if a1-a0>=6: rw.append((m,side,28,a0,a1))
                    else: WARN.append((i,'closed stretch of %.1f m left out'%(a1-a0)))
                    if a0!=0.: q=st[1]-st[0]; TC_.append((st[0],st[1])); tC=q if tC is None else tC; (WARN.append((i,'two closing tapers %.0f %.0f'%(tC,q))) if abs(tC-q)>3 else None)
                    if a1!=L: q=t1-t0; TO_.append((t0,t1)); tO=q if tO is None else tO; (WARN.append((i,'two opening tapers %.0f %.0f'%(tO,q))) if abs(tO-q)>3 else None)
                    if a0<=1: openA=False
                    if a1>=L-1: openB=False
                m-=d; st=(t0,t1)
                if m<0: WARN.append((i,'count below none')); m=0
        # one taper length a piece: with two different ones that counts which fits the neighbor at the joint (12-30, North Tryon 11794 | 1396: the right-turn lane opened over 39 m on one side of the joint and over 27 m on the other, a step of a foot in the curb)
        es=lambda v:(lambda w:w*w*(3-2*w))(min(1.,max(0.,v)))
        if len(TO_)>1: tO=min([u1-u0 for u0,u1 in TO_],key=lambda q:round(max([abs(es((e-u1+q)/q)-es((e-u0)/(u1-u0))) for u0,u1 in TO_ for e in(a,b)]),2))
        if len(TC_)>1: tC=min([u1-u0 for u0,u1 in TC_],key=lambda q:round(max([abs(es((e-u0)/q)-es((e-u0)/(u1-u0))) for u0,u1 in TC_ for e in(a,b)]),2))
        if openA: rw.append((0,0,28,0.,0.))
        if openB: rw.append((0,0,28,L,L))
        if tO: rw.append((0,0,10,0.,round(tO,1)))
        if tC: rw.append((1,0,10,0.,round(tC,1)))
        if abs(r.w-3.6576)>.02: rw.append((0,0,31,0.,round(r.w,3)))
        ar=[]
        for z,st,gl in ARR[nm]:
            if a<=st<b and z in on: ar.append((0,z.k-p0+(16 if (i,z.kind) in ONLY and z.c0-st<30 or gl==8 or gl==4 and word(r,z,st) else 0),30,inp(x(st+(AHEAD if gl==4 and word(r,z,st) else 0.)),gl,L),float(gl%8)))
        rw+=ar or [(0,0,30,round(L/2,1),0.)]
        rw+=whites(nm,r,P,L,a,b,x); rw+=side_rows(P,L,r,on,p0,p1,a,b,x,0); rw+=yel34(r,P,L,a,b,x) if getattr(lap7,'YEL34',False) else []
        ROWS[i]=[(i,)+q for q in rw]; LOG.append((nm,i,round(L,1),N,bin(mk)[2:],' '.join('%d/%d/%d:%.0f-%.0f'%(q[2],q[0],q[1],q[3],q[4]) for q in rw),' '.join(map(str,on))))
# two-way streets (twoway.py): both directions on every piece
TWP={2:0,3:1,4:2,5:3,6:4,7:20}
for T in TWO:
    na,nb=[next(k for k,v in O.items() if v is R_) for R_ in(T.A,T.B)]; cb={i:(a,b) for i,a,b in cut[nb]}; mids=np.array([m=='C' if getattr(T,'yfr',None) is not None else m is not None for m in T.mid])
    for (i,a,b),(i2,f) in zip(cut[na],T.ch):
        assert i==i2 and not c.E[i]['oneway']; P=np.array(c.P[i],float)[:,:2]; L=float(St.cum(P)[-1]); i_[0]=i; a2,b2=cb[i]
        D=[]   # the direction a>b of the piece first
        for R_,nn,u,v,al in((T.A,na,a,b,f),(T.B,nb,a2,b2,not f)):
            on=[z for z in R_.slots if min(v,z.c1)-max(u,z.o0)>3.]; x=(lambda s,u=u,v=v:round((s-u)/(v-u)*L,2)) if al else (lambda s,u=u,v=v:round((v-s)/(v-u)*L,2)); D.append((R_,nn,u,v,x,on))
        D=D if f else D[::-1]; cen=2 if mids[int(max(0,a+1)):int(b)].any() and (T.room is not None and max(T.room[int(max(0,a+1)):int(max(a+2,b))])>0) else 0
        ks=[[z.k for z in d[5]] for d in D]
        if not ks[0] or not ks[1]: WARN.append((i,'no lane')); continue
        lo=[min(q) for q in ks]; hi=[max(q) for q in ks]; N=[h-l_+1 for l_,h in zip(lo,hi)]
        if sum(N)+(cen>0)>7:   # more than the game's streets have: the turn lanes of the middle are not lanes of their own
            cen=2
            for q in(0,1):
                T_=[z.k for z in D[q][5] if z.kind!='L']; lo[q]=min(T_); N[q]=hi[q]-lo[q]+1; D[q]=D[q][:5]+([z for z in D[q][5] if z.k>=lo[q]],)
        tot=sum(N)+(cen>0)
        if tot not in TWP: WARN.append((i,'%d lanes'%tot)); continue
        mk=[0,0]
        for q in(0,1):
            for p in range(lo[q],hi[q]+1):
                kd={z.kind for z in D[q][5] if z.k==p}
                if kd and 'T' not in kd: mk[q]|=1<<(p-lo[q])
        frm=c.E[i]['prof']; to=TWP[tot]; fl=1|8|16|(4 if D[0][0].shR>.9 else 0)|(2 if D[1][0].shR>.9 else 0); l.r[i]=bytes([frm,255 if to==frm else to,fl,N[0],N[1],(cen or 1)|16,mk[0],mk[1]]); m=max(1,int(L//5)); s0=(L-(m-1)*5)/2; kn=np.r_[0,s0+5*np.arange(m),L]
        ER=[d[0].xy(d[0].ER) for d in D]; EM=[d[0].xy(sides(d[0],d[5],lo[q],hi[q])[-1]) for q,d in enumerate(D)]; A=np.array([[across(P,min(max(s,.05),L-.05),M[np.isfinite(M).all(1)]) for M in(ER[1],ER[0],EM[1],EM[0])] for s in kn])
        if getattr(T,'keep',False):   # the pavement's edges stay as the street file's maker surveyed them
            G_=np.array(St.Lanes(BA).get(i,L)); G_=G_[np.isfinite(G_[:,1])&np.isfinite(G_[:,2])] if len(G_) else G_
        if getattr(T,'keep',False) and len(G_)>1:
            A[:,0]=np.interp(kn,G_[:,0],G_[:,1]); A[:,1]=-np.abs(np.interp(kn,G_[:,0],G_[:,2]))
        for q in range(4):
            ok=np.isfinite(A[:,q])
            if not ok.all(): WARN.append((i,'no place at %d of %d knots'%((~ok).sum(),len(ok)))); A[:,q]=np.interp(kn,kn[ok],A[ok,q]) if ok.any() else 0
        l.put(i,L,np.c_[kn,(A[:,2]+A[:,3])/2],np.c_[kn,A[:,0]],np.c_[kn,-A[:,1]],step=5.); rw=[(0,0,16,0.,0.),(0,0,28,0.,0.),(0,0,28,L,L)]
        # no row of kind 31 (lane width) here: the sides of the lanes (kind 38) say it, and on two-way pieces with both the cars drove on the left (East McCullough, 12-30)
        n=0
        for q,(R_,nn,u,v,x,on) in enumerate(D):
            ar=[(q,z.k-lo[q]+(16 if gl==8 or gl==4 and word(R_,z,st) else 0),30,inp(x(st+(AHEAD if gl==4 and word(R_,z,st) else 0.)),gl,L),float(gl%8)) for z,st,gl in ARR[nn] if u<=st<v and z in on and z.k>=lo[q]]; rw+=ar or [(q,0,30,round(L/2,1),0.)]
        for h,(R_,nn,u,v,x,on) in enumerate(((D[0] if f else D[1]),(D[1] if f else D[0]))):
            w_=whites(nn,R_,P,L,u,v,x,n,h==0); n=max([n]+[q_[1]+1 for q_ in w_ if q_[2]==36]); rw+=w_
        for q,(R_,nn,u,v,x,on) in enumerate(D): rw+=side_rows(P,L,R_,on,lo[q],hi[q],u,v,x,q)
        ROWS[i]=[(i,)+q for q in rw]; LOG.append((T.name,i,round(L,1),'%d+%d%s'%(N[0],N[1],' and a middle lane' if cen else ''),bin(mk[0])[2:],bin(mk[1])[2:],' | '.join(' '.join(map(str,d[5])) for d in D)))
for i in getattr(lap7,'BLANK',()):   # pieces that lie in a crossing over their whole length: no paint lengthwise (style 1 of kind 37 = no yellow line either)
    if i<len(l.r): ROWS[i]=[(i,)+q for q in ((1,0,37,0.,0.),(0,0,30,1.,0.),(1,0,30,1.,0.))]; LOG.append((c.E[i]['name'],i,'crossing, no paint'))
gone=[q for q in R if q[0] in ROWS and q[3] in OWN]; rows=[q for q in R if not(q[0] in ROWS and q[3] in OWN)]+[q for i in ROWS for q in ROWS[i]]
rows=[q for q in rows if not(q[0] in set(EXIT)|set(SHORT)|set(ONE)|set(getattr(lap7,'TWIN',())) and q[3]==6)]+[(i,0,0,6)+q[1] for i,q in SHORT.items()]+[(i,0,0,6)+q for i,q in ONE.items()]
for i in ONE:
    e=l.r[i]; l.r[i]=bytes([e[0],5,0])   # one lane, its own standard width
for i,(to,n,S) in getattr(lap7,'PLAIN',{}).items():   # side streets at the lap whose lanes were read wrong: so many plain lanes, their middle S metres left of the map's line
    L=St.cum(np.array(c.P[i])[:,:2])[-1]; l.setn(i,to,n,c.E[i]['prof']); l.put(i,L,S=[(0,S),(L,S)]); rows=[q for q in rows if q[0]!=i or q[3]==2]
l.t=b'TRNS'+struct.pack('<i',len(rows))+b''.join(struct.pack('<iBBBff',*q) for q in rows)+rest; l.write(OUT); z=St.Lanes(OUT); assert len(z.r)==len(l.r)
print(len(ROWS),'pieces from the profile,',len(gone),'old rows gone; of these pieces still rows of other kinds:',sorted({q[3] for q in R if q[0] in ROWS and q[3] not in OWN}))
for q in LOG: print(*q,sep=' | ')
[print('ARROW toward a street that is not there:',*q_) for q_ in getattr(lap7,'ARROWS',())]; print('white lines from the profile:',NLN); print('WARN',WARN)
