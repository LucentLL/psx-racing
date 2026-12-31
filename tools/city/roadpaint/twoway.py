# twoway.py : A TWO-WAY STREET AS ONE PROFILE. Two roadways (profile.Road), one a direction, on one common base line. Both hang on one smooth curve Y, the middle of the street:
#   the left side of the through lanes of the one lies at Y - fA, of the other at Y + fB; fA + fB = the room between them: nothing, a middle lane, a turn lane or a painted strip. Where that room begins or ends, each side moves
#   over once, over lane width x speed squared / 60 (45 mph and more: x speed); which side moves (the one, the other or both by half) is the answer that lets one calm curve run through all lines read on the photo.
import itertools,numpy as np,profile as PF,roadline as RL
def fit(R,m,n):   # a street of 144.995 m has 145 stations one way and 144 the other way: the shorter tables go on by their last value (from new6.py, 12-31)
    if m==n: return
    f=lambda v: ([*v]+[v[-1]]*(n-m))[:n] if isinstance(v,list) and len(v)==m else np.r_[v,[v[-1]]*max(0,n-m)][:n].astype(v.dtype) if isinstance(v,np.ndarray) and v.ndim==1 and len(v)==m else {k:f(x) for k,x in v.items()} if isinstance(v,dict) and R.own is not v else v
    for k,v in list(R.__dict__.items()): R.__dict__[k]=f(v)
class Mid:   # middle lane of a piece, metre by metre, in its own direction: 'C' a middle lane for both, 'Y' a painted strip, None
    def __init__(s,rd): s.rd=rd
    def piece(s,i):
        L=s.rd.c.L[i]; n=max(1,int(np.ceil(L))); M=[None]*n; K=[False]*n
        for a,b,x,g in s.rd.R.get(i,()):
            t=x.split(); v='C' if 'C' in t else 'Y' if 'Y' in t else None
            for m in range(max(0,int(round(a))),min(n,int(round(b)) if b<L-1.5 else n)):
                if not K[m]: K[m]=True; M[m]=v
        return M
def mirror(R,A):   # R gets A's base line, run through the other way
    B=R.B; B.M=A.B.M[::-1].copy(); B.T=-A.B.T[::-1]; B.N=-A.B.N[::-1]; B.g=A.B.L_-A.B.g[::-1]; R.g=B.g
class Two:
    own={}   # {street: {'share':{station: part of the room the first direction gives}, 'mid':[(from,to,'C'|'Y'|None)], 'at':[(station,y of the middle)]}}
    def __init__(s,c,ch,P,rd,LN,mph,name,outer=((),()),edge=True):
        s.name=name; s.A=A=PF.Road(c,ch,P,rd,LN,mph,name+' >'); s.B=B=PF.Road(c,[(i,not f) for i,f in ch[::-1]],P,rd,LN,mph,name+' <'); A.B.L_=A.L; assert abs(len(A.g)-len(B.g))<=3,(len(A.g),len(B.g)); fit(B,len(B.g),len(A.g))
        mirror(B,A); B.smp=B.samples(LN,c); s.w=s.own.get(name,{}).get('w') or (round((A.w+B.w)/2/PF.FT*2)/2*PF.FT if A.wm and B.wm else A.w if A.wm else B.w if B.wm else 12*PF.FT); n=s.n=len(A.g); rv=lambda v:np.asarray(v)[::-1]; s.g=A.g; s.L=A.L; A.w=B.w=A.wt=B.wt=s.w; A.two=B.two=s; A.edge=B.edge=edge; s.outer=outer; s.LN=LN; s.ch=ch; s.c=c; s.mph=mph or 35.
        for R in(A,B): R.lk=[q for q in R.lk if 5<q[0]<R.L-5]   # at the ends of the street the others belong to the crossing or circle there
        for R in(A,B): R.chg_=R.chg; R.side=[('R',0.,0) for _ in R.chg]   # a through lane that begins or ends does so at the outside, never in the middle
        M=Mid(rd); s.mid=[None]*n
        for (i,f),a,b in zip(ch,A.s0,A.s0[1:]):
            v=M.piece(i); v=v if f else v[::-1]
            for q in range(int(np.ceil(a)),min(n,int(np.ceil(b)))): s.mid[q]=v[min(len(v)-1,max(0,int(q-a)))]
        o=s.own.get(name,{}); [s.mid.__setitem__(slice(a,b),[v]*(b-a)) for a,b,v in o.get('mid',())]
        kn=A.known|rv(B.known); J=A.iJ|rv(B.iJ); yf=s.yfr=o.get('yfr'); r=np.maximum(np.maximum(A.nX['L'],rv(B.nX['L'])),[1 if m else 0 for m in s.mid] if yf is None else [1. if m=='C' else float(yf[min(q,len(yf)-1)]) if m=='Y' else 0. for q,m in enumerate(s.mid)]); r=r.astype(int) if yf is None else r; r=[(int(x) if yf is None else float(x)) if k and not j else None for x,k,j in zip(r,kn,J)]   # own['yfr'] = how wide a painted strip in the middle is, in lanes, per metre (12-31: the strip at (5445,2010) is 4 ft, not 12)
        
        last=next((x for x in r if x is not None),0); v=[]
        for x in r: last=last if x is None else x; v.append(last)
        # over a crossing the room before it goes on to its far side; short gaps are none
        s.room=PF.merge(v,25); s.J=J; s.steps=[(b,x,z) for (a,b,x),(a2,b2,z) in zip(PF.runs(s.room),PF.runs(s.room)[1:])]; s.fitY(); s.done()
    def ramps(s,sh):   # fA, fB for shares sh (part of each step that the first direction takes)
        fA=np.zeros(s.n); fB=np.zeros(s.n); w0=s.room[0]*s.w; a0=sh[-1] if len(sh)>len(s.steps) else .5; fA+=w0*a0; fB+=w0*(1-a0); m=s.mph; Js=s.A.J
        for (b,x,z),q in zip(s.steps,sh):
            d=(z-x)*s.w; big=abs(d)*max(q,1-q); T=max(30.,big*(m if m>=45 else m*m/60)); jb=[(p,e) for p,e in Js if p-2<=b<=e+2]
            if d>0: hi=b+4*s.w if not jb else jb[0][0]; lo=hi-T     # the room is there when the turn lane has opened
            else: lo=b if not jb else jb[0][1]; hi=lo+T
            lo=max(0.,lo) if d>0 else lo; hi=max(hi,lo+20.); e=PF.ease((s.g-lo)/(hi-lo)) if hi>0 else 1.; fA+=d*q*e; fB+=d*(1-q)*e
        return fA,fB
    def fitY(s):
        A,B,n,w=s.A,s.B,s.n,s.w; rv=n-1; S=[]   # (station, place, weight, 0 = first direction's left side, 1 = the other's, 2 = the yellow line)
        for R,k in((A,0),(B,1)):
            for st,y,rs,q in R.smp:
                nL=rs[0]; e=[y[j]+(j+1-nL)*w for j in range(len(y)) if nL-1<=j<=nL+rs[1]-1]
                if e: S.append((st,float(np.median(e)),q,k) if k==0 else (R.L-st,-float(np.median(e)),q,k))
        po={i:(a,f) for (i,f),a in zip(s.ch,A.s0)}; seen=set()
        for r in s.LN:
            i=int(r['edge'])
            if i not in po or r['yellow_m'].strip() in('','-') or (i,r['s_from_a_m']) in seen: continue
            seen.add((i,r['s_from_a_m'])); a,f=po[i]; x=float(r['s_from_a_m']); P=np.array(s.c.P[i],float)[:,:2]; cu=RL.cum(P); p=RL.at(P,cu,np.array([x]))[0]; p2=RL.at(P,cu,np.array([max(0,x-1),min(cu[-1],x+1)])); t=p2[1]-p2[0]; t/=np.hypot(*t); y=[float(v) for v in r['yellow_m'].split()]; st=a+(x if f else s.c.L[i]-x); q=min(n-1,max(0,int(st)))
            if s.J[q]: continue
            z=A.B.off(np.array([p+np.array([-t[1],t[0]])*float(np.mean(y))]),[st])[0]; S.append((st,float(z),1.,2)) if s.room[q]==0 else None
        for P,k in zip(s.outer,(0,1)):   # curbs, light: where no right-turn lane stands and the number does not change
            R=(A,B)[k]
            for z in np.asarray(P,float).reshape(-1,2):
                j=int(np.hypot(*(R.B.M-z).T).argmin())
                if R.iJ[j] or not 2<j<n-3 or R.nX['R'][max(0,j-40):j+40].any() or R.nT[max(0,j-10)]!=R.nT[min(n-1,j+10)]: continue
                y=float((z-R.B.M[j])@R.B.N[j])+R.nT[j]*w+max(R.shR,getattr(R,'shm',None) or 0); S.append((j,y,.1,0) if k==0 else (rv-j,-y,.1,1))
        o=s.own.get(s.name,{}); S+=[(float(a),float(y),3.,2) for a,y in o.get('at',())]; S=[q for q in S if not any(a<=q[0]<=b for a,b in o.get('drop',()))]; S.sort(); s.S=S
        if len(S)<2: s.Y=np.zeros(n); s.sh=[.5]*(len(s.steps)+1); s.fA,s.fB=s.ramps(s.sh); s.res=np.array([9.]); return
        st=np.array([q[0] for q in S]); y=np.array([q[1] for q in S]); W=np.array([q[2] for q in S]); K=np.array([q[3] for q in S]); ix=np.clip(np.round(st).astype(int),0,n-1)
        def to(sh): fA,fB=s.ramps(sh); return y+np.where(K==0,fA[ix],np.where(K==1,-fB[ix],0.))
        def calm(sh):
            q=to(sh); g2=np.arange(0,s.L+20,20.); k=np.clip(np.round(st/20.).astype(int),0,len(g2)-1); rb=np.ones(len(q))
            for _ in range(5):
                Wg=np.full(len(g2),1e-4); Yg=1e-4*np.interp(g2,st,q); np.add.at(Wg,k,W*rb); np.add.at(Yg,k,W*rb*q); R=RL.smooth(Yg/Wg,20.,240.,w=Wg); e=q-R[k]; rb=1/np.maximum(.3,np.abs(e))
            return float((W*np.minimum(np.abs(e),2.)).sum())+40.*float(np.abs(np.diff(R,2)).sum())
        fs=o.get('share',{}); opt=[[next(v for k,v in fs.items() if abs(k-b)<15)] if any(abs(k-b)<15 for k in fs) else [.5,0.,1.] for b,_,_ in s.steps]+[[.5,0.,1.] if s.room[0] else [.5]]; cur=[v[0] for v in opt]
        for _ in range(2):
            for a in range(0,len(opt),3):
                I=range(a,min(len(opt),a+5)); best=None
                for cb in itertools.product(*[opt[q] for q in I]):
                    v=list(cur); [v.__setitem__(q,m) for q,m in zip(I,cb)]; t=calm(v)
                    if best is None or t<best[0]-1e-6: best=(t,v)
                cur=best[1]
        s.sh=cur; q=to(cur); s.fA,s.fB=s.ramps(cur); rb=np.ones(len(q)); pr=np.interp(s.g,st,np.array([np.median(q[max(0,i-3):i+4]) for i in range(len(q))]))
        for it in range(12):
            Wg=np.full(n,2e-3); Yg=pr*2e-3; np.add.at(Wg,ix,W*rb); np.add.at(Yg,ix,W*rb*q); R=RL.smooth(Yg/Wg,1.,300.*np.mean(Wg)**(1/6.),w=Wg); e=q-R[ix]; rb=np.where(np.abs(e)<1.2,(1-(e/1.2)**2)**2,0.) if it>1 else 1/np.maximum(.3,np.abs(e))
        s.Y=R; s.res=e
    def done(s):
        s.A.r0=s.Y-s.fA; s.B.r0=-(s.Y+s.fB)[::-1]; [R.finish() for R in(s.A,s.B)]
    def shoulders(s):   # paved shoulder on each side from the curb points, then the edges beside right-turn lanes
        for R,P in((s.A,s.outer[0]),(s.B,s.outer[1])): R.shoulder(P); R.width_by_curbs(P,[]); 
    def yellow(s):   # what is painted in the middle: (road, y per station in that road's frame, from, to, 0 solid 1 broken)
        O=[]; A,B=s.A,s.B; n=s.n; J=np.zeros(n,bool)
        for R in(A,B):
            for a,b in R.J: k=slice(int(a),int(b)+1); (J if R is A else J[::-1])[k]=True
        for a,b in getattr(s,'gaps',()): J[int(a):int(b)+1]=True   # an opening the photo shows and the map has no street for
        hB=-B.hi[::-1]; gap=hB-A.hi; mid=np.array([m=='C' for m in s.mid])&(gap>.8*s.w)
        # Where both directions run side by side without anything between them the two yellow lines keep their sides and one spacing (8 in), also where the readings of the two lines cross each other by a foot: Ken Hoffman 82 to 121 m, Harris link 241 to 286 m (12-30)
        from scipy.ndimage import gaussian_filter1d as GF
        g=hB-A.hi; k0=np.isfinite(g); st_=GF(np.where(k0&(g<.3),-np.nan_to_num(g),0.),4.); st_=np.where(k0&(g+st_<0),-np.nan_to_num(g),st_); mv={A:-st_/2,B:-st_[::-1]/2}   # half of the difference to each side, run in and out over some 25 ft
        for R in(A,B):
            y=R.hi-.1+mv[R]; k=np.isfinite(y)&~(J if R is A else J[::-1]); [O.append((R,y,a,b,0)) for a,b,x in PF.runs(list(k)) if x and b-a>1]
            y=R.hi+.1; k=np.isfinite(y)&(mid if R is A else mid[::-1])&~(J if R is A else J[::-1]); [O.append((R,y,a,b,1)) for a,b,x in PF.runs(list(k)) if x and b-a>4]
        return O
    def report(s):
        e=np.abs(s.res); return '%s: %.0f m two-way, lanes %.1f ft, %d places used, from the fitted middle %.2f m in the middle, %.2f m at 9 of 10; through %s | %s; room in the middle (lanes) %s, moves %s; turn lanes > %s < %s; shoulders %.2f %.2f'%(s.name,s.L,s.w/PF.FT,len(s.S),np.median(e),np.percentile(e,90),[(a,b,x) for a,b,x in PF.runs(s.A.nT)],[(a,b,x) for a,b,x in PF.runs(s.B.nT)],[(a,b,x) for a,b,x in PF.runs(s.room)],[(b,x,z,q) for (b,x,z),q in zip(s.steps,s.sh)],[z for z in s.A.slots if z.kind!='T' or z.o1>z.o0 or z.c1>z.c0],[z for z in s.B.slots if z.kind!='T' or z.o1>z.o0 or z.c1>z.c0],s.A.shR,s.B.shR)
