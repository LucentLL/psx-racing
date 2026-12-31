# new6.py : the six side streets that version 4 adds to the University City lap (GROUND's uc_set6: 25582 to 25588), as two-way profiles. Left lines of the through lanes, both directions, read on the straightened photo: rd10/new6.json {piece: {'A': [[metre, metres to the left]..] first direction, 'B': .. the other one, 'w': lane width in feet, 'mph': ..}} (readings are not in the repo)
import json,os,numpy as np,profile as PF,roadline as RL,twoway as TW
from scipy.interpolate import PchipInterpolator as PC
PARTS={13222:(13222,25618,25612,25600)}   # a street that new crossings cut into pieces (GROUND, 12-30): the readings count through
def parts(c,i): return [j for j in PARTS.get(int(i),(int(i),)) if j<len(c.P)]
def way(c,i):   # the points of the whole street
    X=np.concatenate([np.array(c.P[j],float)[:,:2] for j in parts(c,i)]); return X[np.r_[True,np.hypot(*np.diff(X,axis=0).T)>.02]]
def spread(rd,c):   # the rows of the lane readings of a cut street onto its pieces
    for i,ids in PARTS.items():
        if i not in rd.R or len(parts(c,i))<2: continue
        R=rd.R.pop(i); a=0.
        for j in parts(c,i): b=a+c.L[j]; rd.R[j]=[(max(u-a,0.),min(v-a,b-a),x,g) for u,v,x,g in R if u<b and v>a]; a=b
    rd.memo.clear(); return rd
def fit(R,m,n):   # a street of 144.995 m has 145 stations one way and 144 the other way: the shorter tables go on by their last value
    if m==n: return
    f=lambda v: ([*v]+[v[-1]]*(n-m))[:n] if isinstance(v,list) and len(v)==m else np.r_[v,[v[-1]]*max(0,n-m)][:n] if isinstance(v,np.ndarray) and v.ndim==1 and len(v)==m else {k:f(x) for k,x in v.items()} if isinstance(v,dict) and R.own is not v else v
    for k,v in list(R.__dict__.items()): R.__dict__[k]=f(v)
class Duo(TW.Two):   # both directions on one base line, each with its own left line: a median, a painted island or a turn lane lies between them
    keep=True        # the pavement's edges stay GROUND's
    def from_piece(s,c,ids,q):   # 'pv': read with tmp/pieceview.py, in the frame a one-way road along the piece has: every place goes through the world into this street's own frame
        import eyeroads; q={**q,'base':1}; Pr=[np.array(p,float)[:,:2] for p in c.P]; V=list(eyeroads.build(c,Pr,type('R',(),{'piece':lambda s_,i:([(0,1,0)],[None])})(),table={'v':dict(ids=ids,J=[],slots=[['T',0,0,0,9999,9999,'R']],line=[[0,0],[3,0],[6,0],[9999,0]])})[0].values())[0]
        def g(z): k=int(np.clip(round(z[0]),0,len(V.g)-1)); a,b=s.A.sy(V.B.M[k]+V.B.T[k]*(float(z[0])-k)+V.B.N[k]*float(z[1])); return [round(a,2),round(b,3)]
        up=lambda L: [z for k,z in enumerate(L) if k==0 or z[0]>L[k-1][0]+.05]
        for k in('A','B','yelA','yelB','rgtA','rgtB'):
            if q.get(k): q[k]=up([g(z) for z in q[k]])
        for k in('extraA','extraB'):
            if q.get(k): q[k]=[[up([g(z) for z in pt]),cl,ds] for pt,cl,ds in q[k]]
        return q
    def __init__(s,c,i,P,rd,name,q):
        X=way(c,i); KX=RL.cum(X); ids=parts(c,i); ch=[(j,True) for j in ids]; w=q.get('w',11)*PF.FT; base=[tuple(p) for p in X[::4]]
        s.name=name; s.A=A=PF.Road(c,ch,P,rd,[],q.get('mph',30.),name+' >',wl=60.,trace=base,w=w); s.B=B=PF.Road(c,[(j,False) for j in ids[::-1]],P,rd,[],q.get('mph',30.),name+' <',wl=60.,trace=base[::-1],w=w); nb=len(B.g); A.B.L_=A.L; TW.mirror(B,A); n=s.n=len(A.g); fit(B,nb,n); s.g=A.g; s.L=A.L; s.w=w; s.ch=ch; s.c=c; s.mph=q.get('mph',30.); s.mid=[None]*n; s.room=np.zeros(n); s.outer=((),()); q=s.from_piece(c,ids,q) if q.get('pv') else q
        A.two=B.two=s; s.gaps=q.get('gaps',())
        for R in(A,B): R.lk=[]; R.edge=False; R.side=[('R',0.,0) for _ in R.chg]
        f=lambda z:(lambda x,y:PC(x,y)(np.clip(s.g,x[0],x[-1])))(*map(np.array,zip(*z))); ya,yb=f(q['A']),f(q['B']); off=np.array([float((np.array(RL.at(X,KX,np.array([min(g,KX[-1])])))[0]-A.B.M[j])@A.B.N[j]) for j,g in enumerate(s.g)])*(0 if q.get('base') else 1)   # 'base': read in the road's own frame (tmp/pieceview.py); else the readings count from the map's line
        for R,k_ in((A,'A'),(B,'B')):   # openings and yellow lines read on the photo, in metres of the piece: the other direction counts from the far end
            m_=(lambda v:float(v)) if k_=='A' else (lambda v:float(A.L-v)); yo=lambda s_,v:(1 if k_=='A' else -1)*float(v+off[int(np.clip(round(s_),0,n-1))])
            if q.get('open'+k_): PF.Road.own.setdefault(R.name,{})['open']=[[kd,m_(at),m_(u),m_(v)] for kd,at,u,v in q['open'+k_]]
            for kk in('yel','rgt'):
                if q.get(kk+k_): setattr(R,kk,[sorted((m_(s_),yo(s_,v)) for s_,v in q[kk+k_])])
            if q.get('cut'+k_): PF.Road.own.setdefault(R.name,{})['cut']=[sorted((m_(u),m_(v))) for u,v in q['cut'+k_]]
            if ('arrows'+k_) in q: R.photo_arrows=[(m_(u),cd) for u,cd in q['arrows'+k_]]; R.only=[m_(u) for u in q.get('only'+k_,())]
            if q.get('noline'+k_): PF.Road.own.setdefault(R.name,{})['noline']=[sorted((m_(u),m_(v))) for u,v in q['noline'+k_]]
            if q.get('extra'+k_): PF.Road.own.setdefault(R.name,{})['extra']=[[sorted([m_(s_),yo(s_,v)] for s_,v in pt),cl,ds] for pt,cl,ds in q['extra'+k_]]
        A.r0=ya+off; B.r0=-(yb+off)[::-1]; [R.finish() for R in(A,B)]
        O=[]   # slanted yellow bars of the hatched strips: q['bars'] = [[[metre, 'A' | 'B' | metres to the left], [the same]], ..], 'A' | 'B' = on the yellow line of that direction, so that every bar runs whole from line to line
        for e in q.get('bars',()):
            o=[]
            for u,v in e:
                j=int(np.clip(round(u),0,n-1)); Z=A.xy(A.hi-.05)[j] if v=='A' else B.xy(B.hi-.05)[n-1-j] if v=='B' else A.xy(np.full(n,float(v)+off[j]))[j]; o.append([float(Z[0]),float(Z[1])])
            O.append(o)
        if O: PF.Road.ybars[A.name]=O
SHOP=bool(os.environ.get('SHOP'))   # Shopping Center Drive east of North Tryon Street (13220, 15334, 13222): after version 4.1, own switch until it is accepted
def table_():
    Q=json.load(open('rd10/new6.json')); Q.update(json.load(open('rd10/shop.json')) if SHOP else {}); Q.update({**json.load(open('rd10/legs.json')),**json.load(open('rd10/side7.json'))} if os.environ.get('ENDS','1')=='1' else {}); Q.update(json.load(open('rd10/ho2.json')) if os.environ.get('HO')=='1' else {}); return Q   # legs.json: the legs GROUND added on 12-30 (25622, 25623, 25625)
def streets(c):
    rd=spread(PF.Read(c,['rd10/ext_new.txt','rd10/ext_legs.txt','rd10/ext_side.txt']+(['rd10/ext_shop.txt'] if SHOP else [])+(['rd10/ext_ho.txt'] if os.environ.get('HO')=='1' else [])),c); CH,P=RL.chains(c); return {q['name']:Duo(c,int(i),P,rd,q['name'],q) for i,q in table_().items() if not q.get('one') and int(i)<len(c.P)}
def ways(c):   # one-way halves of such a street, read line by line in metres of the piece: 'line' = left line of the through lanes, 'yel' | 'rgt' = left line and right edge of the outermost lanes -> {name: (Road, piece)}
    rd=PF.Read(c,['rd10/ext_shop.txt']); O={}
    if not SHOP: return O
    CH,P=RL.chains(c)
    for i,q in table_().items():
        if not q.get('one'): continue
        i=int(i); X=np.array(c.P[i],float)[:,:2]; K=RL.cum(X); nm=q['name']; own=PF.Road.own.setdefault(nm,{}); [own.__setitem__(k,q[k]) for k in('noline','solid') if k in q]
        r=PF.Road(c,[(i,True)],P,rd,[],q.get('mph',30.),nm,wl=60.,trace=[tuple(p) for p in X[::4]],w=q.get('w',11)*PF.FT); r.lk=[]; r.edge=False; r.side=[('R',0.,0) for _ in r.chg]
        off=np.array([float((RL.at(X,K,np.array([min(g,K[-1])]))[0]-r.B.M[j])@r.B.N[j]) for j,g in enumerate(r.g)]); at=lambda s_:off[int(np.clip(round(s_),0,len(off)-1))]
        x,y=map(np.array,zip(*q['line'])); r.r0=PC(x,y)(np.clip(r.g,x[0],x[-1]))+off
        for k in('yel','rgt'):
            if k in q: setattr(r,k,[[(float(s_),float(v+at(s_))) for s_,v in q[k]]])
        if 'solid_line' in q: a,b,v=q['solid_line']; own['noline']=[[0,r.L+1]]; own['extra']=[[[[float(a),float(v+at(a))],[float(b),float(v+at(b))]],'w',0]]
        if q.get('extra'): own['extra']=[[[[float(u),float(v+at(u))] for u,v in pt],cl,ds] for pt,cl,ds in q['extra']]
        if q.get('arrows'): r.photo_arrows=[(float(u),cd) for u,cd in q['arrows']]
        if q.get('ybars'): w_=lambda s_,v:[float(z) for z in r.wpt(i,s_,v)]; PF.Road.ybars[nm]=[[w_(*u),w_(*v)] for u,v in q['ybars']]
        r.finish(); O[nm]=(r,i)
    return O

def medians(T):   # the raised medians of these streets: between the two left edges, a foot inside, round ends
    from shapely.geometry import Polygon
    Q=table_(); O=[]
    for t in T.values():
        i=t.ch[0][0]
        for kind,E_ in Q[str(i)].get('isl',()):   # an island whose curbs were read on the photo, because painted strokes lie beside it: [metre, left curb, right curb]
            X_=way(t.c,i); K_=RL.cum(X_); s_,l_,r_=np.array(E_,float).T; g=np.arange(s_[0],s_[-1]+.01,.5); f_=lambda v:RL.at(X_,K_,np.clip(v,0,K_[-1])); M_=f_(g); D_=f_(g+.7)-f_(g-.7); D_/=np.hypot(*D_.T)[:,None]; N_=np.c_[-D_[:,1],D_[:,0]]; l,r=(M_+N_*np.interp(g,s_,v)[:,None] for v in(l_,r_))
            pg=Polygon(np.r_[r,l[::-1]]).buffer(-.35).buffer(.35); O.append((t.name,kind,float(np.median(np.hypot(*(l-r).T))),np.array(pg.exterior.coords)))
        for a,b,kind in Q[str(i)].get('med',()):
            A,B=t.A,t.B; g=np.arange(a,b+.1,1.); X=A.xy(A.EL); Y=B.xy(B.EL)[::-1]; k=np.clip(g.astype(int),1,len(A.g)-2); l,r=Y[k],X[k]; ok=np.isfinite(l).all(1)&np.isfinite(r).all(1); l,r=l[ok],r[ok]; w=np.hypot(*(l-r).T)
            pg=Polygon(np.r_[r,l[::-1]]).buffer(0).buffer(-.3); m=max(.15,float(np.median(w))/2-.35); pg=pg.buffer(-.9*m).buffer(.9*m); pg=max(pg.geoms,key=lambda q:q.area) if hasattr(pg,'geoms') else pg
            if pg.area>3: O.append((t.name,kind,float(np.median(w)),np.array(pg.exterior.coords)))
    return O
