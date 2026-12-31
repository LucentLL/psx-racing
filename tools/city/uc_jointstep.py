# uc/jointstep.py DATA PROFILE [LIM m] : at every joint of two profile pieces (one road, no crossing between): how far the lane plan's outer edge jumps from the last record of one to the first of the next, left and right (m)
import sys,csv,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
k=F.Kit(sys.argv[1]); LIM=float(sys.argv[3]) if len(sys.argv)>3 else .25; PF=list(csv.DictReader(open(sys.argv[2]),delimiter='\t')); S=[]
for r in PF:
    q=(r['road'],int(r['piece']))
    if not S or S[-1]!=q: S.append(q)
def rec(e):
    b=bytes(k.lane['laneplan_read'][0][e]); fl=b[2]; p=3+(5 if fl&8 else 0)+(2 if fl&32 else 0)
    if not fl&1: return None
    n,s0=struct.unpack_from('<Hf',b,p); return np.frombuffer(b,'<i2',3*(n+2),p+6).reshape(-1,3)*.01
def end(e,node):
    "outer edges at that end of the piece, seen in the direction that leaves the node: left, right, unit vector, point"
    r=rec(e); P=np.asarray(k.P[e],float)
    if r is None: return None
    if k.E[e][0]==node: u=np.subtract(F.at(P,min(4,F.cum(P)[-1])),P[0]); return r[0][0],r[0][1],u/np.hypot(*u),P[0]
    L=F.cum(P)[-1]; u=np.subtract(F.at(P,max(L-4,0)),P[-1]); return r[-1][1],r[-1][0],u/np.hypot(*u),P[-1]
if __name__=='__main__':
    at_={}
    for e,r in enumerate(k.E):
        for q in r[:2]: at_.setdefault(q,[]).append(e)
    PR={e for _,e in S}; out=[]
    for q,E in at_.items():
        E=[e for e in E if e in PR and rec(e) is not None]
        for i,a in enumerate(E):
            for b in E[i+1:]:
                x,y=end(a,q),end(b,q); c=float(np.dot(x[2],y[2]))
                if c>-.94: continue                          # the same road goes on
                for nm,d,f in(('left of the first',x[0],y[1]),('right of the first',x[1],y[0])):
                    n=np.array([-x[2][1],x[2][0]])*(1 if nm[0]=='l' else -1); out.append((abs(d-f),a,b,nm,round(float(d),2),round(float(f),2),q,len(at_[q]),*np.round(x[3]+n*d,0)))
    out.sort(reverse=True); print(len(out),'edges at joints; over',LIM,'m:',sum(o[0]>LIM for o in out)); [print('%.2f'%o[0],*o[1:]) for o in out if o[0]>LIM]
