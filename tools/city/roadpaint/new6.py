# new6.py : the six side streets that version 4 adds to the University City lap (GROUND's uc_set6: 25582 to 25588), as two-way profiles. Left lines of the through lanes, both directions, read on the straightened photo: rd10/new6.json {piece: {'A': [[metre, metres to the left]..] first direction, 'B': .. the other one, 'w': lane width in feet, 'mph': ..}} (readings are not in the repo)
import json,numpy as np,profile as PF,roadline as RL,twoway as TW
from scipy.interpolate import PchipInterpolator as PC
class Duo(TW.Two):   # both directions on one base line, each with its own left line: a median, a painted island or a turn lane lies between them
    keep=True        # the pavement's edges stay GROUND's
    def __init__(s,c,i,P,rd,name,q):
        ch=[(i,True)]; w=q.get('w',11)*PF.FT; base=[tuple(p) for p in np.array(c.P[i],float)[::4,:2]]
        s.name=name; s.A=A=PF.Road(c,ch,P,rd,[],q.get('mph',30.),name+' >',wl=60.,trace=base,w=w); s.B=B=PF.Road(c,[(i,False)],P,rd,[],q.get('mph',30.),name+' <',wl=60.,trace=base[::-1],w=w); A.B.L_=A.L; TW.mirror(B,A); n=s.n=len(A.g); s.g=A.g; s.L=A.L; s.w=w; s.ch=ch; s.c=c; s.mph=q.get('mph',30.); s.mid=[None]*n; s.room=np.zeros(n); s.outer=((),())
        A.two=B.two=s; s.gaps=q.get('gaps',())
        for R in(A,B): R.lk=[]; R.edge=False; R.side=[('R',0.,0) for _ in R.chg]
        f=lambda z:(lambda x,y:PC(x,y)(np.clip(s.g,x[0],x[-1])))(*map(np.array,zip(*z))); ya,yb=f(q['A']),f(q['B']); off=np.array([float((np.array(RL.at(np.array(c.P[i],float)[:,:2],RL.cum(np.array(c.P[i],float)[:,:2]),np.array([g])))[0]-A.B.M[j])@A.B.N[j]) for j,g in enumerate(s.g)])   # the readings count from the map's line
        A.r0=ya+off; B.r0=-(yb+off)[::-1]; [R.finish() for R in(A,B)]
def streets(c):
    rd=PF.Read(c,['rd10/ext_new.txt']); Q=json.load(open('rd10/new6.json')); CH,P=RL.chains(c); return {q['name']:Duo(c,int(i),P,rd,q['name'],q) for i,q in Q.items()}

def medians(T):   # the raised medians of these streets: between the two left edges, a foot inside, round ends
    from shapely.geometry import Polygon
    Q=json.load(open('rd10/new6.json')); O=[]
    for t in T.values():
        i=t.ch[0][0]
        for a,b,kind in Q[str(i)].get('med',()):
            A,B=t.A,t.B; g=np.arange(a,b+.1,1.); X=A.xy(A.EL); Y=B.xy(B.EL)[::-1]; k=np.clip(g.astype(int),1,len(A.g)-2); l,r=Y[k],X[k]; ok=np.isfinite(l).all(1)&np.isfinite(r).all(1); l,r=l[ok],r[ok]; w=np.hypot(*(l-r).T)
            pg=Polygon(np.r_[r,l[::-1]]).buffer(0).buffer(-.3); m=max(.15,float(np.median(w))/2-.35); pg=pg.buffer(-.9*m).buffer(.9*m); pg=max(pg.geoms,key=lambda q:q.area) if hasattr(pg,'geoms') else pg
            if pg.area>3: O.append((t.name,kind,float(np.median(w)),np.array(pg.exterior.coords)))
    return O
