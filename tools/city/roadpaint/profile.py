# profile.py : ONE SMOOTH PROFILE PER ROADWAY (LINES_MAKE_SENSE.md). From readings (how many lanes, where a lane begins) and painted lines read from the photo comes, for a whole chain of pieces:
#   the smooth line of the street, one lane width for the street, through lanes that keep their place, turn lanes and ending lanes with proper tapers, both pavement edges at a constant distance from the outer lanes.
# Everything is measured across from B, the chain's map line without its trembling. y = metres to the left of B. A roadway drives with the chain (fwd) or against it.
import sys,os,glob,collections,csv,math,numpy as np
import roadline as RL
from scipy.interpolate import PchipInterpolator as PCH
FT=.3048
class Read:   # lanes per metre of a piece, seen in its own direction (a->b) and against it: (left turn, through, right turn) | 'J' crossing | None
    def __init__(s,c,files): s.c=c; s.R=collections.defaultdict(list); s.memo={}; [s.load(f) for f in files]
    def load(s,f):
        for l in open(f,encoding='utf-8'):
            q=l.rstrip('\n').split('|')
            if len(q)>=5 and q[0].strip().isdigit() and '?' not in q[3]: s.R[int(q[0])].append((float(q[1]),float(q[2]),q[3].strip(),q[4].strip()))
    @staticmethod
    def cnt(t,ch): z=[w for w in t if w.startswith(ch)]; return (sum(w==ch+'l' for w in z),sum(w not in(ch+'l',ch+'r') for w in z),sum(w==ch+'r' for w in z))
    def piece(s,i):
        if i in s.memo: return s.memo[i]
        L=s.c.L[i]; n=max(1,int(math.ceil(L))); F=[None]*n; B=[None]*n; ow=s.c.E[i]['oneway']
        for a,b,x,g in s.R.get(i,()):
            own=x.split('##')[0].split() if ow else x.replace('##',' ').split(); f='J' if x=='J' else s.cnt(own,'>'); k=None if ow else 'J' if x=='J' else s.cnt(own,'<')
            for m in range(max(0,int(round(a))),min(n,int(round(b)) if b<L-1.5 else n)):
                if F[m] is None and f!=(0,0,0): F[m]=f
                if B[m] is None and k and k!=(0,0,0): B[m]=k
        s.memo[i]=F,B; return F,B
def runs(v):   # list of values -> [(from,to,value)]
    o=[];a=0
    for i in range(1,len(v)+1):
        if i==len(v) or v[i]!=v[a]: o.append((a,i,v[a])); a=i
    return o
def merge(v,n):   # runs of known values shorter than n take their longer neighbor's value; repeated from the shortest up
    v=list(v)
    while True:
        r=runs(v); k=[(b-a,j) for j,(a,b,x) in enumerate(r) if b-a<n and len(r)>1]
        if not k: return v
        _,j=min(k); a,b,_=r[j]; nb=[r[q] for q in(j-1,j+1) if 0<=q<len(r)]; x=max(nb,key=lambda q:q[1]-q[0])[2]; v[a:b]=[x]*(b-a)
def ease(t): t=np.clip(t,0,1); return t*t*(3-2*t)
RD=.2
def rnd(t): t=np.clip(t,0,1); f=RD; return np.where(t<f,t*t/(2*f*(1-f)),np.where(t>1-f,1-(1-t)**2/(2*f*(1-f)),(t-f/2)/(1-f)))   # a taper with a round bend at both ends (a fifth of its length each) instead of two corners
class Slot:   # a lane: kind T through | L left turn | R right turn; k = its number from the middle of the street outward; s0..s1; opens from o0 to o1, closes from c0 to c1 (o0==o1: at once); side it opens and closes to
    def __init__(s,kind,k,o0,o1,c0,c1,side): s.kind,s.k,s.o0,s.o1,s.c0,s.c1,s.side=kind,k,o0,o1,c0,c1,side
    def w(s,g): return np.where((g<s.o0)|(g>s.c1),0.,np.minimum(1. if s.o1<=s.o0 else rnd((g-s.o0)/(s.o1-s.o0)),1. if s.c1<=s.c0 else rnd((s.c1-g)/(s.c1-s.c0))))
    def __repr__(s): return '%s%d[%d-%d..%d-%d]%s'%(s.kind,s.k,s.o0,s.o1,s.c0,s.c1,s.side)
class Road:
    """one roadway of a chain: stations g every metre along the chain, driven with rising g"""
    def __init__(s,c,ch,P,rd,lines,mph,name='',wl=300.,trace=None,w=None):   # trace = places (world, across) of the line at the right of the through lanes, read on the photo: for a ramp, which has no lane lines to fit
        s.c,s.ch,s.name=c,ch,name; s.Q,s.s0=RL.line(P,ch); s.L=s.s0[-1]; s.trace=trace; s.w1=w; s.unkink(rd); dev=0
        for w in(250.,200.,160.,120.,90.,60.,40.,25.):
            s.B=RL.Smooth(s.Q,w,1.); k=RL.cum(s.Q); m=RL.at(s.Q,k,s.B.g); dev=np.abs(((m-s.B.M)*s.B.N).sum(1)).max(); s.bw=w
            if dev<1.6: break
        s.shk={}; s.bk={}; s.dev=dev; s.g=s.B.g; n=len(s.g); s.mph=mph; raw=[None]*n
        for (i,f),a,b in zip(ch,s.s0,s.s0[1:]):
            F,Bk=rd.piece(i); v=F if f else Bk[::-1]
            for q in range(int(math.ceil(a)),min(n,int(math.ceil(b)))): raw[q]=v[min(len(v)-1,max(0,int(q-a)))]
        z=[(p,q) for p,q,x in runs([x=='J' for x in raw]) if x]
        for (_,p),(q,_) in zip(z,z[1:]):   # a few metres of street between two halves of one crossing belong to the crossing
            if q-p<20: raw[p:q]=['J']*(q-p)
        s.raw=raw; s.nostreet(P); s.known=np.array([x is not None for x in raw]); s.links(P,rd); s.J=[(a,b) for a,b,x in runs([x=='J' for x in raw]) if x]
        s.open=[]; s.gap=None; s.sets(); s.width(lines,c); s.fit(lines,c,wl)
    def unkink(s,rd):   # the map's line inside a crossing is pulled to the crossing's nodes: where it bends more than 0.6 m from the way the street takes before and behind it, the street's own way counts (to 15 m before and behind)
        n=int(s.L)+1; J=np.zeros(n,bool); s.kink=[]
        for (i,f),a,b in zip(s.ch,s.s0,s.s0[1:]):
            F,Bk=rd.piece(i); v=F if f else Bk[::-1]
            for q in range(int(math.ceil(a)),min(n,int(math.ceil(b)))): J[q]=v[min(len(v)-1,max(0,int(q-a)))]=='J'
        z=[[a,b] for a,b,x in runs(list(J)) if x]; m=[]
        for a,b in z:
            if m and a-m[-1][1]<20: m[-1][1]=b
            else: m.append([a,b])
        K=RL.cum(s.Q); g=np.arange(0,s.L+.01,2.); g[-1]=min(g[-1],s.L); X=RL.at(s.Q,K,g); hd=lambda u,v:(lambda d:d/np.hypot(*d))(RL.at(s.Q,K,np.array([v]))[0]-RL.at(s.Q,K,np.array([u]))[0])
        for a,b in m:
            p,q=a-15.,b+15.
            if p<60 and q>s.L-60: continue
            k=(g>max(0,p))&(g<min(s.L,q)); 
            if q>s.L-60: A=RL.at(s.Q,K,np.array([p]))[0]; Y=A+hd(p-60,p)*(g[k]-p)[:,None]; k[-1]=True; k&=g>p; Y=A+hd(p-60,p)*(g[k]-p)[:,None]
            elif p<60: B=RL.at(s.Q,K,np.array([q]))[0]; k[0]=True; k&=g<q; Y=B+hd(q,q+60)*(g[k]-q)[:,None]
            else: A,B=RL.at(s.Q,K,np.array([p,q])); d=q-p; u=((g[k]-p)/d)[:,None]; h0,h1=hd(p-45,p)*d,hd(q,q+45)*d; Y=(2*u**3-3*u**2+1)*A+(u**3-2*u**2+u)*h0+(-2*u**3+3*u**2)*B+(u**3-u**2)*h1
            e=float(np.hypot(*(Y-X[k]).T).max())
            if .6<e<(12 if p<60 or q>s.L-60 else 6): X[k]=Y; s.kink.append((a,b,round(e,1)))
        if s.kink: s.Q0=s.Q; s.Q=X; k=RL.cum(X)[-1]/s.L; s.s0=np.array(s.s0)*k; s.L=float(s.s0[-1])
    def nostreet(s,P):   # a crossing read on the photo where our map has no other street: the through lanes run past it, the turn lanes that lead to it stay and end there
        own={i for i,_ in s.ch}; nd=[(a,s.c.E[i]['a' if f else 'b']) for (i,f),a in zip(s.ch,s.s0)]+[(s.s0[-1],s.c.E[s.ch[-1][0]]['b' if s.ch[-1][1] else 'a'])]; at={}; s.none=[]
        for e in s.c.E:
            if e['i'] not in own: at.setdefault(e['a'],[]).append(e['i']); at.setdefault(e['b'],[]).append(e['i'])
        for a,b in [(a,b) for a,b,x in runs([x=='J' for x in s.raw]) if x]:
            if any(a-15<=q<=b+15 and at.get(n) for q,n in nd) or a<20 or b>s.L-20: continue
            m_=RL.at(s.Q,RL.cum(s.Q),np.array([(a+b)/2.]))[0]
            if any(np.hypot(*(m_-np.asarray(p)))<30 for p in s.street): continue   # the build's street file has a street there
            t=next((s.raw[q] for q in range(a-1,-1,-1) if s.raw[q] not in(None,'J')),None)
            if t is None: continue
            s.none.append((a,b))   # RULE (12-30): a turn lane stays when the photo shows it, with or without a street in our map. Until then the lanes before such an opening were deleted, 300 m back
            s.raw[a:b]=[(0,t[1],0)]*(b-a)
    def links(s,P,rd):   # other one-way pieces that leave this roadway or run into it: bays through the median, exits, entries -> (station of the node, 'out'|'in', 'L'|'R', piece, station where they stand clear, station where a bay ends)
        nd={}; s.lk=[]; own={i for i,_ in s.ch}
        for (i,f),a,b in zip(s.ch,s.s0,s.s0[1:]): e=s.c.E[i]; nd[e['a'] if f else e['b']]=a; nd[e['b'] if f else e['a']]=b
        for e in s.c.E:
            i=e['i']
            if i in own or not e['oneway'] or len(s.c.P[i])<2: continue
            for n,d in((e['a'],'out'),(e['b'],'in')):
                if n not in nd: continue
                Q=P[i] if d=='out' else P[i][::-1]; cu=RL.cum(Q); x=np.arange(0,min(cu[-1],220),2.); p=RL.at(Q,cu,x); st=[];q=nd[n]
                for z in p: a,b=max(0,int(q)-60),min(len(s.g),int(q)+61); j=a+np.hypot(*(s.B.M[a:b]-z).T).argmin(); st.append((s.g[j],(z-s.B.M[j])@s.B.N[j])); q=s.g[j]
                st=np.array(st); v=(p[min(8,len(p)-1)]-p[0]); j=min(len(s.g)-1,int(nd[n])); T=s.B.T[j]*(1 if d=='out' else -1); h=v@T/max(1e-6,np.hypot(*v))
                if h<.75: continue
                y=st[:,1]-st[0,1]; sd='L' if y[min(20,len(y)-1)]>0 else 'R'; far=np.flatnonzero(np.abs(y)>5.5); F,_=rd.piece(i); je=next((m for m,z in enumerate(F) if z=='J' and m>15),None) if d=='out' else None
                s.lk.append((round(float(nd[n]),1),d,sd,i,float(st[far[0],0]) if len(far) else None,float(np.interp(je,x,st[:,0])) if je is not None else None,bool(e['name'])))
    def sets(s):   # cleaned counts per metre: nT through, nL and nR turn lanes; 0 turn lanes inside a crossing
        n=len(s.g); T=[None if x in(None,'J') else x[1] or None for x in s.raw]; f=[i for i,x in enumerate(T) if x]
        if not f: raise ValueError('no reading on '+s.name)
        last=T[f[0]]; v=[]
        for i in range(n): last=T[i] or last; v.append(last)   # gaps (crossings, unread) take the number before them up to their far end
        s.nT=merge(v,30); s.chg=[(b,x,y) for (a,b,x),(a2,b2,y) in zip(runs(s.nT),runs(s.nT)[1:])]; s.nX={}
        s.iJ=np.array([x=='J' for x in s.raw])
        for kd,col in(('L',0),('R',2)):
            t=np.array([0 if x is None or x=='J' else x[col] for x in s.raw])
            t=np.array([0 if x in(None,'J') else max(0,x[col]+(x[1]-m if kd=='R' else 0)) for x,m in zip(s.raw,s.nT)])   # a lane read as through on a short stretch only counts as a lane of the right side there
            for k in range(1,1+(max(t) if len(t) else 0)):   # gaps under 25 m without a crossing in them are none; under 8 m is no lane
                r=[(a,b) for a,b,x in runs(list(t>=k)) if x]
                for (a,b),(a2,b2) in zip(r,r[1:]):
                    if a2-b<40 and not s.iJ[b:a2].any() and not any(p<a2 and q>b for p,q in s.none): t[b:a2]=np.maximum(t[b:a2],k)
                for a,b in [(a,b) for a,b,x in runs(list(t>=k)) if x]:
                    if b-a<8: t[a:b]=np.minimum(t[a:b],k-1)
            s.nX[kd]=t
    def samples(s,lines,c):   # painted lines read from the photo -> (station, y of the line, number of the line from the left, set there, weight)
        O=[]; po={i:(a,f) for (i,f),a in zip(s.ch,s.s0)}
        for r in lines:
            i=int(r['edge'])
            if i not in po or (r['direction']=='ab')!=po[i][1]: continue
            a,f=po[i]; x=float(r['s_from_a_m']); st=a+(x if f else c.L[i]-x); q=min(len(s.g)-1,max(0,int(round(st)))); rs=s.raw[q]
            if rs in(None,'J'): continue
            y=[float(z) for z in r['lines_between_lanes_m'].replace('-','-').split()] if r['lines_between_lanes_m'].strip() not in('','-') else []
            if len(y)!=sum(rs)-1 or not y: continue
            P=np.array(c.P[i],float)[:,:2]; cu=RL.cum(P); p=RL.at(P,cu,np.array([x]))[0]; p2=RL.at(P,cu,np.array([max(0,x-1),min(cu[-1],x+1)])); t=p2[1]-p2[0]; t/=np.hypot(*t); nn=np.array([-t[1],t[0]]); pts=[p+nn*z for z in y]; yy=s.B.off(pts,[st]*len(pts)); yy=np.array(yy) if True else yy
            if not f: yy=yy   # y is left of the chain in any case
            yy=np.sort(yy)[::-1]; O.append((st,yy,rs,1. if r['sure']=='1' else s.unsure))
        return O
    wown={}   # {road: lane width in metres} where the photo has wider lanes than 12 ft (the short street between two circles)
    def width(s,lines,c):
        s.smp=s.samples(lines,c); d=[(a-b,w) for st,y,rs,w in s.smp for j,(a,b) in enumerate(zip(y,y[1:])) if rs[0]<=j+1<rs[0]+rs[1] ]; s.wm=float(np.median([x for x,w in d])) if d else None
        s.w=float(np.clip(round((s.wm or 3.5)/FT*2)/2*FT,10*FT,12*FT)) if s.w1 is None else s.w1; s.wt=s.w
    def fit(s,lines,c,wl):
        # r = left edge of the leftmost through lane. k = through lanes already ended on the left (r jumps right by one lane there)
        if s.own.get(s.name,{}).get('slots'):   # the whole street read on the photo by eye: every lane with its beginning and end, and the left line of lane 0
            s.side=[('R',0.,0) for _ in s.chg]; s.r0=np.zeros(len(s.g)); s.res=np.array([0.]); s.byphoto(); s.finish(); return
        S=[]
        for st,y,rs,w in s.smp:
            nL=rs[0]; e=[y[j]+(j+1-nL)*s.w for j in range(len(y)) if nL-1<=j<=nL+rs[1]-1]
            if e: S.append((st,float(np.median(e)),w))
        F=np.array([q[0] for q in s.cur if q[2]>.2]); S=[q for q in S if q[2]>=1. or not len(F) or np.abs(F-q[0]).min()>12]   # an unsure line does not speak where both curbs do
        S+=[tuple(q) for q in s.cur]
        for z in np.array(s.pts.get(s.name,np.zeros((0,2))),float): j=int(np.hypot(*(s.B.M-z).T).argmin()); S.append((float(j),float((z-s.B.M[j])@s.B.N[j]+s.nT[j]*s.w),1.))   # single places of the line at the right of the through lanes, read by eye where no line reading exists
        s_=s.own.get(s.name,{}); S=[q for q in S if not any(a<=q[0]<=b for a,b in s_.get('drop',()))]; S+=[(float(a),float(y+(s.nT[int(a)] if e=='r' else 0)*s.w),1.) for a,y,e in s_.get('at',())]; S+=[(u,v+k*s.w,1.) for n,x_,z_,k in s.pw if n==s.name for u,v in [s.sy((x_,z_))]]; S+=[(float(j),float((z-s.B.M[j])@s.B.N[j]+k*s.w),1.) for i,x,v,k in s_.get('pl',()) for z in [s.wpt(i,x,v)] for j in [int(np.hypot(*(s.B.M-z).T).argmin())]]   # own['pl'] = (piece, metres from its end a, metres to its left, how many lanes the line lies right of the through lanes' left edge); own['at'] = (station, y, 'r' right | 'l' left edge of the through lanes), read by eye
        if s.trace is not None:   # the line at the right of the through lanes, straight from the photo
            Z=np.array(s.trace,float); st=[float(s.g[np.hypot(*(s.B.M-z).T).argmin()]) for z in Z]; S=[(a,float(y+s.nT[int(a)]*s.w),1.) for a,y,z in zip(st,s.B.off(Z,st),Z)]
        S.sort(); s.S=S; st=np.array([x[0] for x in S]); y=np.array([x[1] for x in S]); w=np.array([x[2] for x in S]); s.side=[]
        off=np.zeros(len(S))
        # on which side does each lane begin or end? all answers together: the ones with which one calm line goes through all lines of the photo
        import itertools
        def calm(o):
            q=y+o; g2=np.arange(0,s.L+20,20.); k=np.clip(np.round(st/20.).astype(int),0,len(g2)-1); R_=None; rb=1/np.maximum(.3,np.ones(len(q)))
            for it in range(5):
                W_=np.full(len(g2),1e-4); Y_=np.zeros(len(g2)); np.add.at(W_,k,w*rb); np.add.at(Y_,k,w*rb*q); Y_+=1e-4*np.interp(g2,st,q); R_=RL.smooth(Y_/W_,20.,240.,w=W_); e_=q-R_[k]; rb=1/np.maximum(.3,np.abs(e_))
            return float((w*np.minimum(np.abs(e_),2.)).sum())+40.*float(np.abs(np.diff(R_,2)).sum())
        def ways_(b,x,z): return [m for m in ([0,x-z] if abs(x-z)==1 else [int(np.sign(x-z))*v for v in range(abs(x-z)+1)])]
        opt=[ways_(*q) for q in s.chg]; fs={**getattr(s,'force',{}).get(s.name,{}),**{float(q):m for q,m in s.own.get(s.name,{}).get('force',())}}; opt=[[next((m for q,m in fs.items() if abs(q-b)<12),None)] if any(abs(q-b)<12 for q in fs) else v for v,(b,x,z) in zip(opt,s.chg)]
        jmp=lambda ms:sum(((st>b)*m*s.w for m,(b,x,z) in zip(ms,s.chg)),np.zeros(len(S)))
        if s.chg and len(S)>5:
            best=[]; blk=[]   # up to 7 changes at once, longer chains in overlapping steps
            cur_=[v[0] for v in opt]
            for a_ in range(0,len(opt),4):
                I_=range(a_,min(len(opt),a_+7)); T_=[]
                for cb in itertools.product(*[opt[q] for q in I_]): ms=list(cur_); [ms.__setitem__(q,m) for q,m in zip(I_,cb)]; T_.append((calm(jmp(ms)),ms))
                cost,cur_=min(T_,key=lambda t:t[0]); T_.sort(key=lambda t:t[0]); best.append((round(T_[0][0],1),round(T_[1][0],1) if len(T_)>1 else None))
            s.side=[('L' if m else 'R',0.,m) for m in cur_]; s.cost=best; off=jmp(cur_)
        else: s.side=[('R',0.,0) for _ in s.chg]
        y=y+off; n=len(s.g); h=1; gg=s.g[::2]; m=len(gg); wl_=wl
        if len(S)<2: s.r0=np.full(n,(s.w*s.nT[0]/2)); s.res=np.array([9.]); s.finish(); return
        rob=np.ones(len(S)); pr=np.interp(gg,st,np.array([np.median(y[max(0,i-3):i+4]) for i in range(len(y))]))
        ix=np.clip(np.round(st/(gg[1]-gg[0])).astype(int),0,m-1)
        for it in range(12):
            W=np.full(m,2e-3); Y=pr*2e-3; np.add.at(W,ix,w*rob); np.add.at(Y,ix,w*rob*y); R=RL.smooth((Y/W),gg[1]-gg[0],wl_*(np.mean(W))**(1/6.),w=W); e=y-R[ix]; rob=np.where(np.abs(e)<1.2,(1-(e/1.2)**2)**2,0.) if it>1 else 1/np.maximum(.3,np.abs(e))
        s.res=e; s.r0=np.interp(s.g,gg,R)
        if s.bend: s.bends(st,y,w)
        s.byphoto(); s.finish()
    bend=False   # a lap switches it on (lap485.py): the University City lap was accepted without it
    def bends(s,st,y,w):   # RULE (12-30): the map's own line has bends the street does not have. Seen from it the street then steps aside by 4 to 8 ft within 200 ft; the calm fit cannot follow, throws the readings there out as wrong and runs beside the lanes (Wilkinson Boulevard west of the bridges, 5 ft over 700 ft). Where four and more line readings within 35 m to both sides agree with one another to 0.25 m, they are right and the fit is not
        from scipy.ndimage import gaussian_filter1d as GF
        k=(w>=1.)|np.isclose(w,s.unsure); st,e,w=st[k],(y-np.interp(st,s.g,s.r0))[k],w[k]; G=np.arange(0,s.L+.01,4.); C=np.full(len(G),np.nan); H=35.; s.far_=[]
        for q,x in enumerate(G):
            m=np.abs(st-x)<H
            if m.sum()<4 or np.ptp(st[m])<25: continue
            t=(st[m]-x)/H; v=e[m]; b0=np.where(w[m]>=1.,1.,.5)*(1-np.abs(t)**3)**3+1e-6; b=b0
            for _ in range(5): sw=b.sum(); tm,vm=(b*t).sum()/sw,(b*v).sum()/sw; sl=(b*(t-tm)*(v-vm)).sum()/max(1e-9,(b*(t-tm)**2).sum()); c=vm-sl*tm; r=np.abs(v-c-sl*t); b=b0/np.maximum(.1,r)
            if np.median(r)<.25 and x>=st[m][0]-8 and x<=st[m][-1]+8:
                if abs(c)<.65*s.w: C[q]=c
                else: s.far_.append((int(x),round(float(c),1)))   # more than half a lane: a wrong count or side, never moved, printed
        k=np.isfinite(C)
        if k.sum()<3: return
        c=np.interp(G,G[k],C[k])
        for a,b_ in zip(np.flatnonzero(k),np.flatnonzero(k)[1:]):   # nothing read for more than 150 m: the calm fit rules in between
            if G[b_]-G[a]>150: z=(G>G[a])&(G<G[b_]); c[z]=C[a]*(1-ease((G[z]-G[a])/50.))+C[b_]*(1-ease((G[b_]-G[z])/50.))
        c=GF(c,3.,mode='nearest'); d=np.interp(s.g,G,c); s.r0=s.r0+d; s.bent=[(a,b_,round(float(d[a:b_][np.abs(d[a:b_]).argmax()]),2)) for a,b_,x in runs(list(np.abs(d)>.3)) if x]; s.res=e-np.interp(st,s.g,d)
    def byphoto(s):   # own['line'] = [[[station, y], ..], ..]: the left line of the through lanes read on the photo from one end of a stretch to the other. Where the map's own line has a bend at another place than the street, the calm fit beside it made a bow of 4 to 8 ft that the street does not have (University City Boulevard before Tryon and before Suther). Over a crossing the way of the street goes on: a cubic from the direction before to the direction behind
        from scipy.interpolate import PchipInterpolator as PC; from scipy.ndimage import gaussian_filter1d as GF
        for L in s.own.get(s.name,{}).get('line',()):
            st,y=map(np.array,zip(*[(float(a),float(b)) for a,b in L])); st=np.minimum(st,len(s.g)-1.); X=np.array([s.B.M[int(round(a))]+s.B.N[int(round(a))]*b for a,b in zip(st,y)]); A=[]
            for q in range(len(st)-1):
                if st[q+1]-st[q]<45 or q<2 or q>len(st)-4: continue
                h=float(np.hypot(*(X[q+1]-X[q]))); d=lambda u,v:(X[v]-X[u])/np.hypot(*(X[v]-X[u])); m0,m1=d(q-2,q)*h,d(q+1,q+3)*h
                for u in np.arange(.1,.95,.1): A.append(s.sy((2*u**3-3*u**2+1)*X[q]+(u**3-2*u**2+u)*m0+(-2*u**3+3*u**2)*X[q+1]+(u**3-u**2)*m1))
            Z=np.array(sorted(set([(a,b) for a,b in zip(st,y)]+A))); Z=Z[np.r_[True,np.diff(Z[:,0])>.5]]; a,b=Z[0,0],Z[-1,0]; v=GF(PC(Z[:,0],Z[:,1])(np.clip(s.g,a,b)),7.); w=(ease((s.g-a)/30.) if a>1 else 1.)*(ease((b-s.g)/30.) if b<len(s.g)-2 else 1.); s.r0=s.r0*(1-w)+v*w
    def finish(s):
        # every lane has a place p across, counted from the line r0 to the right. Used are p0-nL .. p0+nT+nR-1; the through lanes p0 .. p0+nT-1. p0 grows when a through lane ends on the left
        sl=s.own.get(s.name,{}).get('slots')
        if sl:   # own['slots'] = [[kind T|L|R, k, opens from, open at, full until, gone at, side], ..]: k counts from the line r0 to the right, lanes left of it are -1, -2
            g=s.g; n=len(g); mph=s.mph or 35.; s.TLd=s.w*mph if mph>=45 else s.w*mph**2/60; s.open=[]; s.slots=[]; s.notes=[]
            for kd,k,o0,o1,c0,c1,*sd in sl:
                z=Slot(kd,int(k),float(o0),min(float(o1),s.L),min(float(c0),s.L),min(float(c1),s.L),sd[0] if sd else ('L' if kd=='L' or k<0 else 'R')); z.eye=z.eyc=True; z.sh=(.45,.45); s.slots.append(z)
                if z.kind=='L' and z.c1<s.L-2 and not any(abs(z.c1-j0)<6 for j0,j1 in s.J): s.open.append((z.c1,z.c1+16.))
            T=[z for z in s.slots if z.kind=='T']; on=np.array([[(z.o0<=t)&((t<=z.c1)|(z.c1>=s.L-1.)) for t in g] for z in T]); K=np.array([z.k for z in T])[:,None]
            s.p0=np.where(on,K,99).min(0); s.nT=(np.where(on,K,-99).max(0)-s.p0+1).astype(int); assert (s.p0<99).all(),(s.name,'stretch without a through lane',int(np.flatnonzero(s.p0==99)[0]))
            for kd in 'LR': s.nX[kd]=np.array([len({z.k for z in s.slots if z.kind==kd and z.o0<=t<=z.c1}) for t in g])*~s.iJ
            s.bands(); return
        s.open=[]; g=s.g; n=len(g); mph=s.mph or 35.; TLd=(s.w*mph if mph>=45 else s.w*mph**2/60); p0=np.zeros(n,int); s.TLd=TLd
        for (b,x,z),(sd,_,m_) in zip(s.chg,s.side): p0[b:]+=m_
        nT=np.array(s.nT); nL,nR=s.nX['L'],s.nX['R']; A=p0-nL; Z=p0+nT+nR; s.p0=p0; s.slots=[]; Js=s.J; notes=[]
        thr=lambda p,q: p0[q]<=p<p0[q]+nT[q]
        for p in range(int(A.min()),int(Z.max())):
            on=(A<=p)&(p<Z)&~s.iJ
            R=[(a,b) for a,b,x in runs(list(on)) if x]; m=[]
            for a,b in R:   # over a crossing a lane goes on when it is there before and behind it
                if m and s.iJ[m[-1][1]:a].all(): m[-1]=(m[-1][0],b)
                else: m.append((a,b))
            for a,b in m:
                sd='L' if p<p0[min(n-1,(a+b)//2)] else 'R' if p>=p0[a]+nT[a] or p>=p0[b-1]+nT[b-1] or p>=p0[max(0,a-1)]+nT[max(0,a-1)] or p>=p0[min(n-1,b)]+nT[min(n-1,b)] else 'L'
                pj=[j1 for j0,j1 in Js if j1<=a+3]; nj=[j0 for j0,j1 in Js if j0>=b-3]; T8=8*s.w
                # begins
                en=[q for q in s.lk if q[1]=='in' and q[2]==sd and q[4] is not None and -60<q[0]-a<60]
                if a<=1 or s.iJ[:a].all(): o0=o1=0.
                elif sd=='R' and pj and a-pj[-1]<14 and [q for q in s.lk if q[1]=='in' and q[2]=='R' and pj[-1]-5<q[0]<pj[-1]+45]: o0=o1=float([q for q in s.lk if q[1]=='in' and q[2]=='R' and pj[-1]-5<q[0]<pj[-1]+45][0][0])   # a right-turn roadway that joins as this lane: the lane begins at its node
                elif pj and a-pj[-1]<14: o0=o1=float(pj[-1])
                elif en and not (pj and pj[-1]>a-60): o0=o1=float(en[0][0])   # the ramp's lane is one of the road from its node on
                else:
                    if sd=='R' and (s.mph or 0)>=45 and not thr(p,a): T8=max(T8,min(15*s.w,.4*(b-a)))   # a right-turn lane at 45 mph and more opens over 15 of its widths
                    o0=max(a-T8/2,pj[-1] if pj else 0.); o1=o0+T8
                # ends
                e=float(b); tn=not thr(p,b-1); bay=[q for q in s.lk if q[1]=='out' and q[2]==sd=='L' and q[5] and a-25<q[0]<b+8]; ex=[q for q in s.lk if q[1]=='out' and q[2]==sd=='R' and q[4] and (b-90 if not tn else a-25)<q[0]<b+60]
                if b>=n-1 or (s.iJ[b:].all() and not tn): c0=c1=s.L
                elif tn and [q for q in ex if q[0]>b-75 and (not nj or b<nj[0]-6)]: c0=c1=e   # it leaves as a right-turn roadway before the stop bar
                elif nj and nj[0]-b<25 and tn: c0=c1=float(nj[0])
                elif bay: c0=c1=max(e,bay[-1][5]); s.open.append((c1,c1+16.))
                elif ex: c0=c1=max(e,ex[-1][4])
                elif tn: c0=c1=e; (s.open.append((e,e+16.)) if sd=='L' else None)
                else:   # a through lane ends: lane width x mph
                    cr=nj and nj[0]-b<14; c0=[j1 for j0,j1 in Js if j0==nj[0]][0] if cr else max(b-30.,pj[-1] if pj else 0.); lim=min([j0 for j0,j1 in Js if j0>c0+1]+[s.L]); c1=min(c0+TLd,lim)
                    if c1-c0<.6*TLd: notes.append('through lane ends in %.0f m at %d instead of %.0f m'%(c1-c0,b,TLd))
                if c0<o1: o1=max(o0,min(o1,c0-1))
                if tn and c0-o1<10 and b<n-1 and not ex and not bay and not any(abs(c0-j0)<1 for j0,j1 in Js): notes.append('lane of %d m at %d left out'%(b-a,a)); continue
                s.slots.append(Slot('T' if (p0[a:b]<=p).mean()>.5 and (p<p0[a:b]+nT[a:b]).mean()>.5 else sd,p,o0,o1,c0,c1,sd)); s.slots[-1].sh=s.shk.get((p,round(o0)),(.45,.45))
        for kd,at_,o0,o1 in s.own.get(s.name,{}).get('open',()):   # the photo shows a longer opening than the rule: (kind, station, from, to)
            for z in s.slots:
                if z.side+z.kind==kd and (z.o1>z.o0 or z.o0>5) and abs((z.o0+z.o1)/2-at_)<25: z.o0,z.o1=float(o0),float(o1); z.eye=True
        for kd,at_,c0,c1 in s.own.get(s.name,{}).get('close',()):   # where a lane ends the photo's two points count (kind, station, the lane is full until, it is gone from); lane width x speed only where the photo does not show the end
            for z in s.slots:
                if z.side+z.kind==kd and abs((z.c0+z.c1)/2-at_)<120: z.c0,z.c1=float(c0),float(c1); z.eyc=True
        for z in s.slots:
            if z.kind=='T' and z.c1>z.c0 and z.c1<s.L-1 and not hasattr(z,'eyc'): notes.append('END OF A LANE by the rule, not read on the photo: %s, full until %d, gone at %d'%(z.side,z.c0,z.c1))
        for z in s.slots:   # two lanes of one side that begin together open together, one taper for both
            for x in s.slots:
                if x is not z and x.side==z.side and not hasattr(z,'eye') and not hasattr(x,'eye') and abs(x.k-z.k)==1 and z.o1>z.o0 and x.o1>x.o0 and 0<=x.o0-z.o0<T8*.9: a,b=min(z.o0,x.o0),max(z.o1,x.o1); z.o0=x.o0=a; z.o1=x.o1=b
        s.notes=notes; s.bands()
    def wpt(s,i,x,v):   # a place read beside a piece of the map (metres from its end a, metres to the left of it) -> world
        P=np.array(s.c.P[i],float)[:,:2]; cu=RL.cum(P); p=RL.at(P,cu,np.array([x]))[0]; t=RL.at(P,cu,np.array([max(0,x-1),min(cu[-1],x+1)])); t=t[1]-t[0]; t/=np.hypot(*t); return p+np.array([-t[1],t[0]])*v
    sep=(); sepw=3.05   # sep = [road, a place in the lane, k, places of the line, place of the last chevron, chevrons' distance]; a turn lane behind a guide island is 10 ft wide
    def sy(s,p): j=int(np.hypot(*(s.B.M-np.asarray(p,float)).T).argmin()); return float(j+(np.asarray(p,float)-s.B.M[j])@s.B.T[j]),float((np.asarray(p,float)-s.B.M[j])@s.B.N[j])
    def seps(s):
        if getattr(s,'_sp',None) is None:
            s._sp=[]
            for n,a,k,pts,e,sp in s.sep:
                if n==s.name: Z=np.array(sorted(s.sy(p) for p in pts)); s._sp.append((s.sy(a[0])[0],k,Z[:,0],Z[:,1],s.sy(e)[0] if e else None,sp))
        return s._sp
    def chevrons(s):   # in a hatched strip between a turn lane and the through lanes: two bars from the middle to both lines, one foot wide -> [[world, world], ..], station
        O=[]
        for a_,k_,st,y,e,sp in s.seps():
            z=next((z for z in s.slots if z.kind=='L' and z.k==k_ and z.o0-30<a_<z.c0+30),None)
            if e is None or z is None: continue
            bf=s.buff(z); b=s.r0-(k_+1)*s.w
            for q in getattr(s,'noses',{}).get(s.name,()):   # the first bar ends before the nose of the raised island behind the hatching
                if abs(q-e)<4: e=min(e,q-bf[int(round(q))]/2-.3)
            while e>st[0]:
                j=int(round(e)); h=bf[j]
                if h>1.3: j2=min(len(s.g)-1,int(round(e+h/2))); M=lambda f,v:RL.at(s.xy(v),s.g,np.array([f]))[0]; mid=M(e,b+bf/2); O.append((e,[[mid,M(e+h/2,b)],[mid,M(e+h/2,b+bf)]]))
                e-=sp
        return O
    def buff(s,z):   # painted or raised strip between the through lanes and a left-turn lane: grows from the lane's opening to the stop bar
        for a_,k_,q in s.own.get(s.name,{}).get('lbuf',()):   # own['lbuf'] = [[a station in the lane, k, [[station, metres], ..]], ..]: the strip as read on the photo
            if z.kind=='L' and z.k==k_ and z.o0-5<a_<z.c0+5:
                from scipy.interpolate import PchipInterpolator as PC; a__,b__=map(np.array,zip(*q)); return np.where(s.g<a__[0],0.,PC(a__,b__)(np.clip(s.g,a__[0],a__[-1])))
        for a_,k_,st,y,_,_ in s.seps():   # places read on the photo of the line at the right of the innermost left-turn lane: it parts from the through lanes there, for a guide island or a hatched strip
            if z.kind=='L' and z.o0-30<a_<z.c0+30:
                d=np.maximum(0,y-np.interp(st,s.g,s.r0-(k_+1)*s.w)); d[0]=0.
                from scipy.interpolate import PchipInterpolator as PC; return np.where(s.g<=st[0],0.,PC(st,d)(np.clip(s.g,st[0],st[-1])))
        v=s.bk.get((z.k,round(z.o0))) if z.kind=='L' else None
        if v is None: v=next((s.bk[k] for k in s.bk if k[1]==round(z.o0)),None) if z.kind=='L' else None
        return 0. if v is None else np.interp(s.g,[z.o0,z.o1,max(z.o1+1,z.c0)],[0.,v[0],v[1]])
    def rbuf(s,z):   # painted strip between the through lanes and a right-turn lane: own['rbuf'] = [[a station in the lane, k, [[station, metres], ..]], ..]
        for a_,k_,q,*_ in s.own.get(s.name,{}).get('rbuf',()):   # a fourth entry [from, to] = where the strip's outer line is painted, when that is not its whole length
            if z.side=='R' and z.kind=='R' and z.k==k_ and z.o0-5<a_<z.c0+5: return np.interp(s.g,[a for a,_ in q],[v for _,v in q])
        return 0.
    def rshift(s,z):   # how far a right-turn lane stands off by such strips: its own and those of the turn lanes inside it
        return np.asarray(s.rbuf(z))+sum((np.asarray(s.rbuf(x)) for x in s.slots if x.side=='R' and x.kind=='R' and z.kind=='R' and x.k<z.k and min(x.c0,z.c0)-max(x.o0,z.o0)>20),0.)
    def bands(s):   # places of all lanes and of both edges, from the slots: again after a slot was changed
        s._mo=None; g=s.g; n=len(g); p0=s.p0; nT=np.array(s.nT); lo=np.full(n,np.nan); hi=np.full(n,np.nan); s.band=[]
        sh={}
        for z in sorted(s.slots,key=lambda z:(z.side!='L',-z.k if z.side=='L' else z.k)):   # from the through lanes outward: a lane stands on the outer edge of the one inside it while that one opens or closes
            v=z.w(g); on=(g>=z.o0)&(g<=z.c1)&(v>0); dn=np.zeros(n)
            for x in s.slots:
                if x.side==z.side and x.k==(z.k+1 if z.side=='L' else z.k-1) and id(x) in sh: vx=x.w(g); ox=(g>=x.o0)&(g<=x.c1)&(vx>0); dn=np.where(ox,np.maximum(dn,sh[id(x)]+(1-vx)*s.w),dn)
            sh[id(z)]=dn; a=s.r0-z.k*s.w; b=a-s.w
            if z.side=='L': b=b-dn+s.buff(z); lw=s.sepw if any(z.k==k_ and z.o0-30<a_<z.c0+30 for a_,k_,*_ in s.seps()) else s.w; y0=np.where(on,b+v*lw,np.nan); y1=np.where(on,b,np.nan)
            else: a=a+dn-s.rshift(z); y0=np.where(on,a,np.nan); y1=np.where(on,a-v*s.w,np.nan)
            s.band.append([z,y0,y1]); hi=np.fmax(hi,y0); lo=np.fmin(lo,y1)
        s.band.sort(key=lambda b:(b[0].k,b[0].o0))
        s.hi,s.lo=hi,lo; s.gl=s.gr=.45; s.EL=hi+s.gl; full=lambda z:np.clip(z.w(g),0,1); loT=np.full(n,np.nan); [loT.__setitem__(slice(None),np.fmin(loT,b[2])) for b in s.band if b[0].kind=='T']; shv=lambda z:np.interp(g,[z.o1,max(z.o1+1,z.c0)],z.sh) if hasattr(z,'sh') else s.gr; loR=np.full(n,np.nan); [loR.__setitem__(slice(None),np.fmin(loR,b[2]-(min(s.shR,.45)+(shv(b[0])-min(s.shR,.45))*full(b[0]) if b[0].kind=='R' else shv(b[0])))) for b in s.band]; s.ER=np.fmin(loR,loT-s.sh_()); s.EL=s.EL+s.xl; s.ER=s.ER+s.xr; s.lo2=lo; s.tk=lambda p,q:p0[q]<=p<p0[q]+nT[q]; s.T=[]; s.outermost(); s.photo_curbs(); s.EL=np.fmax(s.EL,s.hi+.3); s.ER=np.fmin(s.ER,s.lo2)   # no line off the pavement: where a road ends in the middle of a street its edges run over to the neighbor's, but never inside the lines (Harris Boulevard 1,725 to 1,962 m)
    yel=(); rgt=()   # lines read on the photo from a table of their own (slip roadways): as own['yel'] and own['rgt']
    def seen(s,key,more=None):   # own['yel'] | own['rgt'] = [[[station, y], ..], ..]: the left (yellow) line of the outermost lane and the right line of the outermost lane as they run on the photo: where a turn lane opens slower or faster than the rule, or a lane is wider. Runs over to the computed line within 10 m at an end that is not the road's own -> (y, weight)
        from scipy.interpolate import PchipInterpolator as PC; from scipy.ndimage import gaussian_filter1d as GF
        n=len(s.g); V=np.zeros(n); W=np.zeros(n)
        for L in list(s.own.get(s.name,{}).get(key,()))+list(getattr(s,key) if more is None else more):
            st,y=map(np.array,zip(*sorted((float(a),float(b)) for a,b in L))); v=GF(PC(st,y)(np.clip(s.g,st[0],st[-1])),2.5,mode='nearest'); a,b=st[0],st[-1]; w=np.where((s.g<a)|(s.g>b),0.,(ease((s.g-a+1.)/10.) if a>1 else 1.)*(ease((b+1.-s.g)/10.) if b<n-2 else 1.)); V=np.where(w>0,v,V); W=np.maximum(W,w)
        return V,W
    def photo_curbs(s):   # own['cL'] | own['cR'] = [[[station, y], ..], ..]: the left and the right curb (or pavement's edge) as they lie on the photo
        for key in('cL','cR'):
            V,W=s.seen(key,())
            if W.any(): E=s.EL if key=='cL' else s.ER; E=np.where(np.isfinite(E),E,V); E=E*(1-W)+V*W; s.EL,s.ER=(E,s.ER) if key=='cL' else (s.EL,E)
    def outermost(s):   # after bands(): the read lines take the place of the computed ones, the pavement's edge keeps its distance from them
        for key,sd in(('yel','L'),('rgt','R')):
            V,W=s.seen(key)
            for z in s.slots:   # behind the node where a lane leaves as a slip roadway the reading is the slip roadway's
                if sd=='R' and z.side=='R' and z.kind=='R' and z.c0==z.c1: W[(s.g>z.c1)&(s.g<z.c1+45)]=0
            if not W.any(): continue
            old=s.hi if sd=='L' else s.lo; d=np.where(W>0,(V-old)*W,0.); d=np.where(np.isfinite(d),d,0.); new_=old+d
            for b in s.band:   # the lane that stands outermost goes with its line; a through lane at the left keeps its own left line (a wide lane before its turn lane is marked)
                q=1 if sd=='L' else 2
                if sd=='L' and b[0].kind!='L' and not len(s.yel): continue   # (a slip roadway is one lane, both its lines are read)
                k=np.isfinite(b[q])&(np.abs(b[q]-old)<1e-6)&(W>0); b[q]=np.where(k,new_,b[q])
            if sd=='L': s.hi=new_; s.EL=s.EL+d
            else: s.lo=new_; s.lo2=new_; s.ER=s.ER+d
        for sd in 'LR':   # off['road'] = {'L' | 'R': [[[station, metres], ..], ..]}: how far the outer line of the turn lane at that side stands off its place, + = away from the lane: read on pictures in which this line is laid straight (bays.py). Only where such a lane is there
            q=s.off.get(s.name,{}).get(sd,()); d=np.zeros(len(s.g))
            if not q: continue
            on=np.zeros(len(s.g),bool); [on.__setitem__((s.g>=z.o0)&(s.g<=z.c1),True) for z in s.slots if z.kind==sd]
            for L in q: st,y=map(np.array,zip(*L)); d=np.where((s.g>=st[0])&(s.g<=st[-1])&on,PCH(st,y)(np.clip(s.g,st[0],st[-1])),d)
            old=s.hi if sd=='L' else s.lo; new_=old+(d if sd=='L' else -d)
            for b in s.band:
                i_=1 if sd=='L' else 2
                if b[0].kind==sd: k=np.isfinite(b[i_])&(np.abs(b[i_]-old)<1e-6); b[i_]=np.where(k,new_,b[i_])
            if sd=='L': s.hi=new_; s.EL=s.EL+d
            else: s.lo=new_; s.lo2=new_; s.ER=s.ER-d
    off={}; cur=(); own={}; unsure=.3; pts={}; force={}   # force = {road: {station: lanes that end (+) or begin (-) at the left}} where the photo says so and the lines do not
    def curbs(s,outer,med):   # curb points -> places of the line r0, where no turn lane stands at that side; only those within 1.5 m of the first fit
        O=[]; C=[]
        for P,sd in((outer,'R'),(med,'L')):
            for z in np.asarray(P,float):
                j=int(np.hypot(*(s.B.M-z).T).argmin())
                if s.iJ[j] or not 2<j<len(s.g)-3 or s.nX[sd][max(0,j-35):j+35].any() or any(z2.kind==sd and z2.w(s.g[j:j+1])[0]>0 for z2 in s.slots) or s.nT[max(0,j-5)]!=s.nT[min(len(s.g)-1,j+5)]: continue
                y=float((z-s.B.M[j])@s.B.N[j]); y=y+(s.p0[j]+s.nT[j])*s.w+(max(s.shR,s.shm or 0) if sd=='R' else 0) if sd=='R' else y-.45+s.p0[j]*s.w
                C.append((float(j),y-s.p0[j]*s.w,sd,abs(y-s.r0[j])<1.5))
        # near the first fit a curb counts a little. Where no sure line stands within 50 m both curbs together know better than an unsure line: left and right curb give one place, 1.3 m apart at most, and it counts as much as a line
        sure=np.array([q[0] for q in getattr(s,'S',[]) if q[2]>=1.]); lone=lambda j:not len(sure) or np.abs(sure-j).min()>50; F=s.cfree=[]
        for j,y,sd,near in C:
            if lone(j):
                o=[q[1] for q in C if q[2]!=sd and abs(q[0]-j)<30]; m=[q[1] for q in C if q[2]==sd and abs(q[0]-j)<15]
                if len(o)>2 and abs(np.median(o)-y)<1.3 and abs(np.median(m)-y)<.6: O.append((j,y,.5)); F.append(j); continue
            if near: O.append((j,y,.12))
        s.cur=O
    def sh_(s):   # the shoulder at every station: one width for the street, or the places read on the photo where it changes (own['sh'] = [[station, metres], ..])
        q=s.own.get(s.name,{}).get('sh'); return np.interp(s.g,[a for a,_ in q],[v for _,v in q]) if q else np.full(len(s.g),float(s.shR))
    shR=.45   # the paved shoulder or bicycle lane beside the outer through lane: one width for the street, from the county's curb
    def shoulder(s,pts):   # outer curb points (world): where the outermost lane is a through lane the median distance to it is the street's shoulder; under 3 ft it is only the gutter; steps of 1 ft, at most 8 ft
        d=[]
        for z in np.asarray(pts,float):
            j=int(np.hypot(*(s.B.M-z).T).argmin())
            if s.iJ[j] or s.nX['R'][max(0,j-25):j+25].any() or any(z2.kind=='R' and z2.w(s.g[j:j+1])[0]>0 for z2 in s.slots): continue
            d.append(float(s.r0[j]-(s.p0[j]+s.nT[j])*s.w-(z-s.B.M[j])@s.B.N[j]))
        s.shm=float(np.median(d)) if len(d)>4 else None; v=round((s.shm or 0)/FT)*FT; s.shR=min(v,8*FT) if v>=.9 else .45; s.finish(); return s.shm
    def width_by_curbs(s,outer,med):   # what the county's curbs know better than the lines: (1) how wide the pavement is beside a right-turn lane (a bicycle lane or a hatched strip lies there too): whole feet, one number per lane; (2) both curbs of a stretch lie the same way beside the edges, 1.2 m and more: the whole road moves over there, once, over W x S (S2/60), and back from the stop bar on
        D={'L':[],'R':[]}
        for P,sd in((med,'L'),(outer,'R')):
            for z in np.asarray(P,float):
                j=int(np.hypot(*(s.B.M-z).T).argmin())
                if 2<j<len(s.g)-3 and not s.iJ[j]: D[sd].append((j,float((z-s.B.M[j])@s.B.N[j])))
        for z in s.slots:
            if z.kind!='R': continue
            rb_=np.zeros(len(s.g))+s.rshift(z); d=np.array([(j,float(s.r0[j]-(z.k+1)*s.w-rb_[j]-y)) for j,y in D['R'] if z.o1<=j<=z.c0]); v=(0.,0.); L=z.c0-z.o1
            if len(d)>=3: m=round(float(np.median(d[:,1]))/FT)*FT; v=(m,m)
            if len(d)>=8 and L>60:   # it widens or narrows steadily toward the stop bar: a straight edge from one width to the other
                h=(z.o1+z.c0)/2; q=[np.median(d[k,1]) if k.sum()>=4 else m for k in(d[:,0]<z.o1+L*.35,d[:,0]>z.c0-L*.35)]; v=tuple(round(float(x)/FT)*FT for x in q) if abs(q[0]-q[1])>.6 else v
            s.shk[z.k,round(z.o0)]=tuple(min(max(x,.45),10*FT) for x in v)
        iL=[z for z in s.slots if z.kind=='L']
        for z in iL:   # the median's curb stands farther out than the turn lanes are wide: the strip between
            if any(x.k<z.k and x.o0<=z.c0 and x.c1>=z.c0 for x in iL): continue   # only the lane at the median
            m_=max(1,int(s.p0[min(len(s.g)-1,int(z.c0-2))])-z.k); d=np.array([(j,float(y-(s.r0[j]+m_*s.w+.45))) for j,y in D['L'] if z.o1<=j<=z.c0+2]); L=z.c0-z.o1
            if len(d)<4: continue
            h=(z.o1+z.c0)/2; q=[np.median(d[k,1]) if k.sum()>=3 else np.median(d[:,1]) for k in(d[:,0]<z.o1+L*.35,d[:,0]>z.c0-L*.35)]; v=tuple(max(0.,round(float(x)/FT)*FT) for x in q)
            s.bklog=getattr(s,'bklog',[])+[(z.k,round(z.o0),m_,len(d),[round(float(x),1) for x in q],[(int(a),round(float(b_),1)) for a,b_ in d[::max(1,len(d)//6)]])]
            if max(v)>=.9 and max(v)<5.: s.bk[min(iL,key=lambda x:(abs(x.o0-z.o0)>30,-x.k)).k,round(z.o0)]=v
        for a_,k_,v0,v1 in s.own.get(s.name,{}).get('buffer',()): s.bk[k_,a_]=(v0,v1)
        s.finish(); run=[]
        for g in range(6,len(s.g)-6,6):
            w=[]
            for sd,E in(('L',s.EL),('R',s.ER)): v=[y-E[j] for j,y in D[sd] if abs(j-g)<14]; w.append(float(np.median(v)) if len(v)>=3 else 0.)
            run.append((g,float(np.mean(w)) if w[0]*w[1]>0 and min(map(abs,w))>=1.25 and max(map(abs,w))>=1.5 and abs(w[0]-w[1])<1.6 else 0.))
        s.mv=[]
        for a,b,x in runs([v!=0 for g,v in run]):
            if not x or b-a<4: continue
            ga,gb=run[a][0],run[b-1][0]; d=float(np.percentile([abs(v) for g,v in run[a:b]],70))*np.sign(run[a][1]); d=round(d*2)/2; m=s.mph or 35.; T=abs(d)*(m if m>=45 else m*m/60); nj=[j0 for j0,j1 in s.J if j0>=gb-4]; e1=nj[0] if nj and nj[0]-gb<30 else gb; mid=(ga+min(gb,ga+12))/2; o0=min(mid-T/2,e1-T); s.r0=s.r0+d*ease((s.g-o0)/T)*(1-ease((s.g-e1)/T)); s.mv.append((round(o0),round(o0+T),round(e1),round(e1+T),d))
        if s.mv: s.finish()
        return s.mv
    xl=xr=0.
    def join(s,c,end,ways,today):   # where the profile ends in the middle of a street the next piece stays as it is today: over the last W x S (S2/60) metres lanes and both edges run over to today's places. At a crossing up to 0.6 m are left to the crossing. Returns (metres sideways lanes, left edge, right edge, over how many metres)
        import isl,street as St
        g=3 if not end else len(s.g)-4; sg=1 if end else -1; i0=s.ch[-1 if end else 0][0]; n=c.E[i0]['b' if s.ch[-1 if end else 0][1]==bool(end) else 'a']; own={i for i,_ in s.ch}; p=s.B.M[g]+s.B.T[g]*sg*5; t,nn=s.B.T[g],s.B.N[g]; W=[]; hw=None
        for ty,k,_,P in isl.ways(ways):
            if ty!='L' or k[0] in own or n not in(c.E[k[0]]['a'],c.E[k[0]]['b']) or c.E[k[0]]['name']!=c.E[i0]['name']: continue
            P=np.array(P,float)[:,:2]; u=(P-p)@t; v=(P-p)@nn
            for j in np.flatnonzero((u[:-1]<=0)&(u[1:]>0)):
                y=v[j]+(v[j+1]-v[j])*(-u[j])/(u[j+1]-u[j])
                if abs(y)<16: W.append((float(y),k[0]))
        if not W: return None
        W=sorted(set((round(y,2),k) for y,k in W),reverse=True); nx=W[0][1]; T=[float((x[g]+y[g])/2) for z,x,y in s.band if np.isfinite(x[g]) and z.kind=='T']; w=[y for y,k in W if k==nx]
        d=min((np.mean(w[j:j+len(T)])-np.mean(T) for j in range(max(1,len(w)-len(T)+1))),key=abs) if len(w)>=len(T) else np.mean(w)-np.mean(T)
        F=today+'charlotte_laneplan_read.bytes'; l=St.Lanes(F); P=np.array(c.P[nx],float)[:,:2]; L=float(RL.cum(P)[-1]); at0=c.E[nx]['a']==n; mid=float((RL.at(P,RL.cum(P),np.array([3. if at0 else L-3.]))[0]-p)@nn); K=l.get(nx,L) if l.r[nx][2]&1 else None; h=c.E[nx]['width']/2
        if K is not None and len(K): q=K[0 if at0 else -1]; eL,eR=mid+q[1],mid-q[2]
        else: eL,eR=mid+h,mid-h
        h=s.w/2+.3; eL=min(max(eL,max(w)+h),max(w)+h+.6); eR=max(min(eR,min(w)-h),min(w)-h-max(.3,float(s.sh_()[g])))
        J=s.iJ[max(0,g-25):g+25].any(); mph=s.mph or 35.; f=lambda m:abs(m)*(mph if mph>=45 else mph**2/60)*1.25
        if J: return ('crossing',round(float(d),2),nx)
        xl,xr=eL-(s.EL[g]+d),eR-(s.ER[g]+d); D=max(40.,f(d),f(d+xl),f(d+xr)); far=max([j1 for j0,j1 in s.J if j1<s.L-20]+[0.]) if end else min([j0 for j0,j1 in s.J if j0>20]+[s.L]); D=min(D,(s.L-far) if end else far)
        e=ease((s.g-(s.L-D))/D) if end else ease((D-s.g)/D); s.r0=s.r0+d*e; s.xl=s.xl+xl*e; s.xr=s.xr+xr*e; s.finish(); return (round(float(d),2),round(float(d+xl),2),round(float(d+xr),2),round(D),nx,round(f(d)))
    SOLID=50.; sig=None; edge=False; noy=False; eoff=(); wh=()   # edge = the photo has a white edge line also without a shoulder | wh = stretches where the line at the left is white: (from, to, 0 solid 2 dots)
    def arrows(s):   # turn lanes: 15 m before their end and 45 m before that, where the lane has its full width: (station, y middle, 'L'|'R')
        O=[]
        for z in s.slots:
            q=int(max(0,min(len(s.g)-1,z.c0-3)))
            if s.p0[q]<=z.k<s.p0[q]+s.nT[q]: continue
            for d in(15.,60.):
                t=z.c0-d
                if t>z.o1+4: O.append((t,float(s.r0[int(t)]-(z.k+.5)*s.w),z.side))
        return O
    def bars(s):   # stop bars: across all lanes at the beginning of a crossing with a signal
        sg=[]
        for (i,f),a,b in zip(s.ch,s.s0,s.s0[1:]):
            e=s.c.E[i]
            for n,st in((e['a'],a if f else b),(e['b'],b if f else a)):
                if s.sig and n in s.sig: sg.append(st)
        return [(j0,s.EL[int(max(0,j0-2))],s.ER[int(max(0,j0-2))]) for j0,j1 in s.J if j0>5 and any(j0-12<z<j1+12 for z in sg)]
    def xy(s,y,a=0,b=None):   # places y (per station) -> world
        k=slice(a,b); return s.B.M[k]+s.B.N[k]*np.asarray(y)[k][:,None]
    def lines(s):   # everything that is painted lengthwise: (place y per station, stations from, to, color w|y, 0 solid 1 broken 2 dots)
        g=s.g; O=[]; J=np.zeros(len(g),bool)
        for a,b in s.J: J[int(a):int(b)+1]=True
        inner=True; pm=None; LA={int(a): v for a,v in s.own.get(s.name,{}).get('lineat',())}   # own['lineat'] = [[k, [[from, to], ..]], ..]: the line between lane k and lane k+1 is painted only there
        def add(y,k,col,ds,free=J):
            k=k&~free&np.isfinite(y)
            if inner:
                if pm is not None: k=k&pm
                for a,b in s.own.get(s.name,{}).get('noline',()): k=k&~((g>=a)&(g<b))   # own['noline'] = stretches without any line between lanes on the photo
            k=np.asarray(k,bool)
            if not k.any(): return
            d_=np.flatnonzero(np.diff(np.r_[0,k.astype(np.int8),0]))   # the stretches where k is true
            for a,b in zip(d_[::2].tolist(),d_[1::2].tolist()):
                if b-a>1: O.append((y,a,b,col,ds))
        B=collections.defaultdict(list); [B[b[0].k].append(b) for b in s.band]; n=len(g); q=np.arange(n)
        PT={int(k):v for k,v in s.own.get(s.name,{}).get('paint',())}   # own['paint'] = [[k, [[from, to, 0 solid | 1 broken | 2 dots], ..]], ..]: the line between lane k and lane k+1 exactly as painted on the photo; beside a strip both its lines
        for p in sorted(B):
            if p in PT:
                y=np.full(n,np.nan); y2=np.full(n,np.nan)
                for z,ya,yb in B[p]:
                    for z2,ya2,yb2 in B.get(p+1,()):
                        o_=np.isfinite(yb)&np.isfinite(ya2); d_=o_&(np.abs(yb-ya2)>.05); L_=z.side=='L'; y=np.where(o_,ya2 if L_ else yb,y); y2=np.where(d_,yb if L_ else ya2,y2)
                pm=None
                for a,b,ds,*bo in PT[p]: add(y,(g>=a)&(g<b),'w',int(ds)); (add(y2,(g>=a)&(g<b),'w',int(ds)) if int(ds)==0 or bo and bo[0] else None)   # a fourth entry 1: both lines of the strip in this style (a bicycle lane that right-turning cars cross)
                continue
            for z,ya,yb in B[p]:
                pm=np.array([any(a<=t<b for a,b in LA[p]) for t in g]) if p in LA else None
                for z2,ya2,yb2 in B.get(p+1,()):   # the line between lane p and lane p+1
                    rb=s.rbuf(z2); rd=np.zeros(n,bool); [rd.__setitem__((g>=a_)&(g<b_),True) for a_,b_ in s.own.get(s.name,{}).get('stripdots',())]; rd=rd&(np.asarray(rb)>.04)&(z2.w(g)>.02) if np.ndim(rb) and z2.kind=='R' else rd&False; pw_=next((q_[3] for q_ in s.own.get(s.name,{}).get('rbuf',()) if len(q_)>3 and z2.kind=='R' and z2.k==q_[1] and z2.o0-5<q_[0]<z2.c0+5),(-1,1e9)); (add(ya2,(np.asarray(rb)>.04)&(z2.w(g)>.5)&(g>=pw_[0])&(g<pw_[1])&~rd,'w',0) if np.ndim(rb) else None); (add(yb,rd,'w',2),add(ya2,rd,'w',2)) if rd.any() else None   # own['stripdots'] = where turning cars cross the bicycle lane: both its lines are dots
                    v1,v2=z.w(g),z2.w(g); v=np.minimum(v1,v2); bf=s.buff(z)-(s.buff(z2) if z2.kind=='L' else 0.) if z.kind=='L' else 0.; sp=(np.asarray(bf)>.04)&(v1>.5)&(v2>.25) if np.ndim(bf) else ((np.asarray(rb)>.04)&(v2>.5) if np.ndim(rb) else np.zeros(n,bool)); (add(yb,sp,'w',0) if np.ndim(bf) else None); y=ya2 if z.side=='L' and not np.ndim(rb) else yb; y=np.where(rd,np.nan,y) if rd.any() else y; op=np.array([any(x.o1>x.o0 and x.o0<=t<x.o1 for x in(z,z2)) for t in g])&~sp; th1=(s.p0<=p)&(p<s.p0+s.nT); th2=(s.p0<=p+1)&(p+1<s.p0+s.nT)
                    stop=min([z0.c1 for z0,t in((z,th1),(z2,th2)) if not t[int(max(0,min(n-1,z0.c1-3)))]]+[1e9]) ; turn=~(th1&th2); so_=next((m_ for st_,m_ in s.own.get(s.name,{}).get('solid',()) if abs(st_-stop)<8 and z.kind==z2.kind),s.SOLID); near=turn&((g>stop-so_)|sp)&(not z.kind==z2.kind=='T')&(g<=stop+.5)&(not any(getattr(x,'dots',False) for x in(z,z2)))
                    mg=(v<=.98)&~op&~sp; add(y,(v>.98)&~op&~near&~turn,'w',1); add(y,(v>.25)&mg,'w',2); add(y,((v>.98)|sp)&near&~op,'w',0); far=(g<stop-s.SOLID-45.)&(stop-s.SOLID-45.-max([x.o1 for x in(z,z2)])>60.); far=far|(z.kind==z2.kind!='T');   # between two turn lanes of one side runs a lane line (long dashes), the short dots stand between turn and through (photo: University City Boulevard 1,870 to 1,910 m)
                    add(y,(v>.98)&turn&~near&~op&~far,'w',2); add(y,(v>.98)&turn&~near&~op&far,'w',1); add(y,(v>(.6 if z.o1>z.o0 and z2.o1>z2.o0 and abs(z.o0-z2.o0)<1 else .1))&op,'w',2)
        inner=False
        N=J.copy(); N|=s.gap if s.gap is not None else False; [N.__setitem__(slice(int(max(0,a)),int(b)+1),True) for a,b in tuple(s.open)+tuple(getattr(s,'blank',()))+tuple(s.own.get(s.name,{}).get('noyel',()))]; [(add(s.hi-.05,(g>=a)&(g<b),'w',d),N.__setitem__(slice(int(a),int(b)),True)) for a,b,d in s.wh]; N|=s.noy; add(s.hi-.05,np.isfinite(s.hi),'y',0,N) if not getattr(s,'two',None) else [O.append((y,a_,b_,'y',d_)) for R_,y,a_,b_,d_ in s.two.yellow() if R_ is s]
        E=J.copy(); [E.__setitem__(slice(int(max(0,np.ceil(z.c1)-1)),int(max(np.ceil(z.c1),z.c1+getattr(z,'eo',0 if s.slip(z.c1) else 15)))),True) for z in s.slots if z.side=='R' and z.kind=='R' and z.c0==z.c1]; [E.__setitem__(slice(int(max(0,z.o0-getattr(z,'tip',12))),int(z.o0)+1),True) for z in s.slots if z.side=='R' and z.o0==z.o1 and z.o0>20 and not J[int(max(0,z.o0-6)):int(z.o0)+1].any()]; [E.__setitem__(slice(int(a),int(b)),True) for a,b in tuple(s.eoff)+tuple(s.own.get(s.name,{}).get('noedge',()))]   # own['noedge'] = stretches with no edge line at the curb on the photo | open at the mouth a right turn lane ends at
        for a,b in s.mouths(): E[int(max(0,a)):int(max(0,b))+1]=True
        ed_=s.own.get(s.name,{}).get('edgedots',()); [E.__setitem__(slice(int(a),int(b)),True) for a,b in ed_]; [add(s.lo2+.05,(g>=a)&(g<b)&~J,'w',2) for a,b in ed_]   # own['edgedots'] = across the mouth of a side street the photo has the edge line as short dots (North Tryon beside the bicycle lane, 12-30)
        if s.shR>.9 or s.edge: add(s.lo2+.05,np.isfinite(s.lo2),'w',0,E)   # the white edge line where a shoulder lies beside the lanes
        cut=s.own.get(s.name,{}).get('cut',())   # own['cut'] = stretches without any line on the photo, the yellow one included (the opening of a side street the map has not)
        if cut:
            C=np.zeros(n,bool); [C.__setitem__((g>=a)&(g<b),True) for a,b in cut]; P_=[]
            for y,a,b,col,ds in O:
                k=np.zeros(n,bool); k[int(max(0,a)):int(b)]=True; P_+=[(y,u,v,col,ds) for u,v,x in runs(list(k&~C)) if x and v-u>1]
            O=P_
        for pts,col,ds in s.own.get(s.name,{}).get('extra',()):   # the same, given as [station, metres to the left]
            st_,y_=map(np.array,zip(*pts)); y=np.where((g>=st_[0])&(g<=st_[-1]),PCH(st_,y_)(np.clip(g,st_[0],st_[-1])),np.nan); O.append((y,int(st_[0]),int(st_[-1]),col,ds))
        for pts,col,ds in s.extra.get(s.name,()):   # single lines read on the photo (a curve that leads a turn lane through the opening)
            z=np.array(sorted(s.sy(p) for p in pts)); y=np.where((g>=z[0,0])&(g<=z[-1,0]),np.interp(g,z[:,0],z[:,1]),np.nan); O.append((y,int(z[0,0]),int(z[-1,0]),col,ds))
        U=[]   # two lanes of one number behind each other gave the line beside them twice: one stroke is enough
        for o in O:
            if not any(o[1]==q[1] and o[2]==q[2] and o[3]==q[3] and o[4]==q[4] and np.allclose(np.asarray(o[0],float)[int(max(0,o[1])):int(o[2])],np.asarray(q[0],float)[int(max(0,o[1])):int(o[2])],atol=.02,equal_nan=True) for q in U): U.append(o)
        O=U
        return O
    street=()   # places of crossings that the build's street file has and the map of the readings has not
    extra={}; pw=()   # pw = [road, x, z, k]: places read on the photo of the line k lanes to the right of the through lanes' left edge
    def slip(s,at):   # a right turn lane that ends here goes on as a ramp or a slip lane of its own: nobody crosses the line beside it, it runs through
        nd={}
        for (i,f),a,b in zip(s.ch,s.s0,s.s0[1:]): e=s.c.E[i]; nd[e['a'] if f else e['b']]=a; nd[e['b'] if f else e['a']]=b
        own={i for i,_ in s.ch}; best=None
        for e in s.c.E:
            if e['i'] in own or len(s.c.P[e['i']])<2 or e['a'] not in nd or not -60<nd[e['a']]-at<32: continue
            P=np.array(s.c.P[e['i']],float)[:,:2]; K=RL.cum(P); h=RL.at(P,K,np.array([min(12.,K[-1])]))[0]-P[0]; h=h/max(1e-6,np.hypot(*h)); j=int(min(len(s.g)-1,max(0,nd[e['a']]))); d,v=float(h@s.B.T[j]),float(h@s.B.N[j])
            if v<.02 and (d>.8 or (e['link'] and d>.5)) and e['oneway'] and (best is None or abs(nd[e['a']]-at)<best[0]): best=(abs(nd[e['a']]-at),e['i'])
        return best
    def mouths(s):   # stretches of the right edge line where another street or ramp of the map meets the road without a lane of its own there: no line across its mouth
        if getattr(s,'_mo',None) is not None: return s._mo
        own={i for i,_ in s.ch}; nd={}; O=[]
        for (i,f),a,b in zip(s.ch,s.s0,s.s0[1:]): e=s.c.E[i]; nd[e['a'] if f else e['b']]=a; nd[e['b'] if f else e['a']]=b
        for e in s.c.E:
            i=e['i']
            if i in own or len(s.c.P[i])<2: continue
            for n in(e['a'],e['b']):
                if n not in nd or not 3<nd[n]<s.L-3: continue
                q=nd[n]; j=int(q)
                if any(z.kind=='R' and ((z.c0==z.c1 and -70<q-z.c1<25) or (z.o0==z.o1 and -25<q-z.o0<70)) for z in s.slots): continue
                Q=np.array(s.c.P[i],float)[:,:2]; Q=Q if n==e['a'] else Q[::-1]; K=RL.cum(Q); p=RL.at(Q,K,np.arange(0,min(K[-1],90)+.01,1.)); st=[]; u=q
                for z in p: a,b=max(0,int(u)-6),min(len(s.g),int(u)+7); k=a+int(np.hypot(*(s.B.M[a:b]-z).T).argmin()); st.append((float(s.g[k]),float((z-s.B.M[k])@s.B.N[k]))); u=s.g[k]
                st=np.array(st); jj=np.clip(st[:,0].astype(int),0,len(s.g)-1); d=st[:,1]-s.lo2[jj]; k=np.flatnonzero((d[:-1]>0)&(d[1:]<=0))
                if not len(k) or not np.isfinite(d[k[0]]): continue
                k=int(k[0]); m=min(len(st)-1,k+4); v=st[m]-st[max(0,k-1)]; sn=abs(v[1])/max(1e-6,np.hypot(*v)); h=min(e['width']/2 or 2.,2.2 if e['link'] or sn<.6 else 9.); c_=st[k,0]; w=min(40.,h/max(.05,sn))+(4. if sn>.6 else 0.); O.append((c_-w,c_+w))
        s._mo=O; return O
    def check(s,every=3):   # no full lane of pavement without a line, no line off the pavement, no two lines closer than 7 ft: (station, what, metres)
        L=s.lines(); O=[]; J=np.zeros(len(s.g),bool)
        for a,b in s.J+s.open+[(z.c1-1,z.c1+15) for z in s.slots if z.side=='R' and z.kind=='R' and z.c0==z.c1]+[(max(0,z.o0-getattr(z,'tip',12)-1),z.o0+1) for z in s.slots if z.side=='R' and z.o0==z.o1 and z.o0>20]: J[int(a):int(b)+1]=True   # crossings, openings, the mouth of a roadway that leaves or joins
        for q in range(0,len(s.g),every):
            if J[q] or not np.isfinite(s.hi[q]): continue
            y=sorted([float(v[q]) for v,a,b,_,_ in L if a<=q<b],reverse=True); e=[float(s.EL[q])]+[v for v in y if v<s.EL[q]-.6 and v>s.ER[q]+.3]+[float(s.ER[q])]; d=[a-b for a,b in zip(e,e[1:])]
            if max(d)>1.33*s.w+.45 or (s.shR<=.9 and d[-1]>1.33*s.w+.45): O.append((q,'pavement without a line',max(d)))
            if any(v>s.EL[q] or v<s.ER[q] for v in y): O.append((q,'line off the pavement',0.))
            if len(d)>2 and min(d[1:-1])<7*FT and not any(z.kind=='L' and z.o0<=q<=z.c0 and np.ndim(s.buff(z)) for z in s.slots) and not any(np.ndim(s.rbuf(z)) and z.o0<=q<=z.c0 and s.rbuf(z)[q]>.04 for z in s.slots) and not any(z.w(s.g[q:q+1])[0]<.98 and z.w(s.g[q:q+1])[0]>0 for z in s.slots): O.append((q,'lines closer than 7 ft',min(d[1:-1])))
        return O
    def report(s):
        e=np.abs(s.res); return (' | '.join(s.notes)+'\n   ' if s.notes else '')+'%s: %.0f m, smooth line keeps bends over %.0f m (map line %.1f m beside it at most), lanes %.1f ft (photo %.1f ft), %d painted places used, from the fitted line %.2f m in the middle, %.2f m at 9 of 10; through lanes %s; sides %s; turn lanes %s'%(s.name,s.L,s.bw,s.dev,s.w/FT,(s.wm or 0)/FT,len(s.S),np.median(e),np.percentile(e,90),[(a,b,x) for a,b,x in runs(s.nT)],s.side,s.slots)
def table(files):
    O=[]
    for f in [f for f in files if os.path.exists(f)]: O+=list(csv.DictReader(open(f,encoding='utf-8'),delimiter='\t'))
    return O

def median(A,B):   # what lies between two halves of a street, along A: (s, y at A's edge, y at B's edge, open?) every metre, and the pieces of median as polygons (world)
    from shapely.geometry import Polygon
    def pr(P):
        d2=((P[:,None]-A.B.M[None,::4])**2).sum(2); j=d2.argmin(1)*4; e=P-A.B.M[j]; return np.c_[A.g[j]+(e*A.B.T[j]).sum(1),(e*A.B.N[j]).sum(1)]
    q=pr(B.xy(B.EL)); k=np.isfinite(q).all(1); g=A.g; m=pr(B.B.M); o=np.argsort(q[k][:,0]); yb=np.interp(g,q[k][o,0],q[k][o,1],left=np.nan,right=np.nan); op=np.zeros(len(g),bool)
    for a,b in A.J+A.open: op[int(max(0,a)):int(b)+1]=True
    for a,b in B.J+B.open:
        z=pr(B.B.M[[int(min(len(B.g)-1,max(0,a))),int(min(len(B.g)-1,b))]])[:,0]; op[int(max(0,z.min())):int(max(0,z.max()))+1]=True
    gap=yb-A.EL; P=[]; no=[]; fl=np.zeros(len(g),bool); [fl.__setitem__(slice(int(a),int(b)),True) for a,b in getattr(A,'flat',())]   # flat = no median of its own there: painted, or the ground between two roads
    for a,b,x in runs(list(~op&~fl&(gap>.6))):
        if not x: continue
        if b-a<12: no.append((a,b)); op[a:b]=True; continue
        s=np.arange(a,b); y0=A.EL[a:b]+.0; y1=yb[a:b]; L=np.r_[np.c_[s,y0],np.c_[s,y1][::-1]]; pg=Polygon(L).buffer(0); r0,r1=.48*np.median(gap[a+1:a+9]),.48*np.median(gap[b-9:b-1])
        def cap(pg,e,r,d):   # round nose: what of the end is not reached by a disk of radius r goes
            from shapely.geometry import box
            r=float(np.clip(r,.2,3.)); bx=box(e-1e-3 if d>0 else e-3*r,-500,e+3*r if d>0 else e+1e-3,500); return pg.difference(bx).union(pg.intersection(bx.buffer(3*r)).buffer(-r*.98).buffer(r*.98).intersection(bx))
        if a>2 and np.isfinite(yb[max(0,a-3)]): pg=cap(pg,a,r0,1)   # (where the profile ends the median runs on)
        if b<len(g)-3 and np.isfinite(yb[min(len(g)-1,b+2)]): pg=cap(pg,b-1,r1,-1)
        for u in(pg.geoms if hasattr(pg,'geoms') else [pg]):
            if u.area<4: continue
            c=np.array(u.exterior.coords); i=np.clip(c[:,0],0,A.L); w=np.c_[tuple(np.interp(i,g,A.B.M[:,q]) for q in(0,1))]+np.c_[tuple(np.interp(i,g,A.B.N[:,q]) for q in(0,1))]*c[:,1:]; P.append((w,float(np.median(gap[a:b]))))
    A.gap=op.copy(); z=pr(B.B.M)[:,0]; o=(z>0)&(z<A.L-1); B.gap=np.zeros(len(B.g),bool); B.gap[o]=op[np.clip(np.round(z[o]).astype(int),0,len(op)-1)]
    return op,yb,P,no
def signals(f):   # nodes of the city file with a signal
    import struct; b=open(f,'rb').read(); ns=struct.unpack_from('<i',b,8)[0]; T={x[0]:x[1:] for x in(struct.unpack_from('<4sii',b,12+12*i) for i in range(ns))}; o=T[b'NODE'][0]; n,=struct.unpack_from('<i',b,o); return {i for i in range(n) if b[o+4+9*i+8]&4}
