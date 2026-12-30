# new6.py : the six side streets that version 4 adds to the University City lap (GROUND's uc_set6: 25582 to 25588), as two-way profiles. Left lines of the through lanes, both directions, read on the straightened photo: rd10/new6.json {piece: {'A': [[metre, metres to the left]..] first direction, 'B': .. the other one, 'w': lane width in feet, 'mph': ..}} (readings are not in the repo)
import json,os,numpy as np,profile as PF,roadline as RL,twoway as TW
from scipy.interpolate import PchipInterpolator as PC
class Duo(TW.Two):   # both directions on one base line, each with its own left line: a median, a painted island or a turn lane lies between them
    keep=True        # the pavement's edges stay GROUND's
    def __init__(s,c,i,P,rd,name,q):
        ch=[(i,True)]; w=q.get('w',11)*PF.FT; base=[tuple(p) for p in np.array(c.P[i],float)[::4,:2]]
        s.name=name; s.A=A=PF.Road(c,ch,P,rd,[],q.get('mph',30.),name+' >',wl=60.,trace=base,w=w); s.B=B=PF.Road(c,[(i,False)],P,rd,[],q.get('mph',30.),name+' <',wl=60.,trace=base[::-1],w=w); A.B.L_=A.L; TW.mirror(B,A); n=s.n=len(A.g); s.g=A.g; s.L=A.L; s.w=w; s.ch=ch; s.c=c; s.mph=q.get('mph',30.); s.mid=[None]*n; s.room=np.zeros(n); s.outer=((),())
        A.two=B.two=s; s.gaps=q.get('gaps',())
        for R in(A,B): R.lk=[]; R.edge=False; R.side=[('R',0.,0) for _ in R.chg]
        f=lambda z:(lambda x,y:PC(x,y)(np.clip(s.g,x[0],x[-1])))(*map(np.array,zip(*z))); ya,yb=f(q['A']),f(q['B']); off=np.array([float((np.array(RL.at(np.array(c.P[i],float)[:,:2],RL.cum(np.array(c.P[i],float)[:,:2]),np.array([g])))[0]-A.B.M[j])@A.B.N[j]) for j,g in enumerate(s.g)])   # the readings count from the map's line
        for R,k_ in((A,'A'),(B,'B')):   # openings and yellow lines read on the photo, in metres of the piece: the other direction counts from the far end
            m_=(lambda v:float(v)) if k_=='A' else (lambda v:float(A.L-v)); yo=lambda s_,v:(1 if k_=='A' else -1)*float(v+off[int(np.clip(round(s_),0,n-1))])
            if q.get('open'+k_): PF.Road.own.setdefault(R.name,{})['open']=[[kd,m_(at),m_(u),m_(v)] for kd,at,u,v in q['open'+k_]]
            for kk in('yel','rgt'):
                if q.get(kk+k_): setattr(R,kk,[sorted((m_(s_),yo(s_,v)) for s_,v in q[kk+k_])])
            if q.get('cut'+k_): PF.Road.own.setdefault(R.name,{})['cut']=[sorted((m_(u),m_(v))) for u,v in q['cut'+k_]]
            if ('arrows'+k_) in q: R.photo_arrows=[(m_(u),cd) for u,cd in q['arrows'+k_]]
            if q.get('noline'+k_): PF.Road.own.setdefault(R.name,{})['noline']=[sorted((m_(u),m_(v))) for u,v in q['noline'+k_]]
            if q.get('extra'+k_): PF.Road.own.setdefault(R.name,{})['extra']=[[sorted([m_(s_),yo(s_,v)] for s_,v in pt),cl,ds] for pt,cl,ds in q['extra'+k_]]
        A.r0=ya+off; B.r0=-(yb+off)[::-1]; [R.finish() for R in(A,B)]
        O=[]   # slanted yellow bars of the hatched strips: q['bars'] = [[[metre, 'A' | 'B' | metres to the left], [the same]], ..], 'A' | 'B' = on the yellow line of that direction, so that every bar runs whole from line to line
        for e in q.get('bars',()):
            o=[]
            for u,v in e:
                j=int(np.clip(round(u),0,n-1)); X=A.xy(A.hi-.05)[j] if v=='A' else B.xy(B.hi-.05)[n-1-j] if v=='B' else A.xy(np.full(n,float(v)+off[j]))[j]; o.append([float(X[0]),float(X[1])])
            O.append(o)
        if O: PF.Road.ybars[A.name]=O
SHOP=bool(os.environ.get('SHOP'))   # Shopping Center Drive east of North Tryon Street (13220, 15334, 13222): after version 4.1, own switch until it is accepted
def table_():
    Q=json.load(open('rd10/new6.json')); Q.update(json.load(open('rd10/shop.json')) if SHOP else {}); return Q
def streets(c):
    rd=PF.Read(c,['rd10/ext_new.txt']+(['rd10/ext_shop.txt'] if SHOP else [])); CH,P=RL.chains(c); return {q['name']:Duo(c,int(i),P,rd,q['name'],q) for i,q in table_().items() if not q.get('one')}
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
            X_=np.array(t.c.P[i],float)[:,:2]; K_=RL.cum(X_); s_,l_,r_=np.array(E_,float).T; g=np.arange(s_[0],s_[-1]+.01,.5); f_=lambda v:RL.at(X_,K_,np.clip(v,0,K_[-1])); M_=f_(g); D_=f_(g+.7)-f_(g-.7); D_/=np.hypot(*D_.T)[:,None]; N_=np.c_[-D_[:,1],D_[:,0]]; l,r=(M_+N_*np.interp(g,s_,v)[:,None] for v in(l_,r_))
            pg=Polygon(np.r_[r,l[::-1]]).buffer(-.35).buffer(.35); O.append((t.name,kind,float(np.median(np.hypot(*(l-r).T))),np.array(pg.exterior.coords)))
        for a,b,kind in Q[str(i)].get('med',()):
            A,B=t.A,t.B; g=np.arange(a,b+.1,1.); X=A.xy(A.EL); Y=B.xy(B.EL)[::-1]; k=np.clip(g.astype(int),1,len(A.g)-2); l,r=Y[k],X[k]; ok=np.isfinite(l).all(1)&np.isfinite(r).all(1); l,r=l[ok],r[ok]; w=np.hypot(*(l-r).T)
            pg=Polygon(np.r_[r,l[::-1]]).buffer(0).buffer(-.3); m=max(.15,float(np.median(w))/2-.35); pg=pg.buffer(-.9*m).buffer(.9*m); pg=max(pg.geoms,key=lambda q:q.area) if hasattr(pg,'geoms') else pg
            if pg.area>3: O.append((t.name,kind,float(np.median(w)),np.array(pg.exterior.coords)))
    return O
