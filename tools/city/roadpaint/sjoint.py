# sjoint.py CITY PLAN MIN PIECE.. : where a street runs on over a node: the race line (map line + S) and each piece's S at the joint; steps over MIN m
import sys; CT,PL,MN,*I=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *
c=City(CT); l=Lanes(PL); I=set(map(int,I)); NB={}
for i,e in enumerate(c.E): NB.setdefault(e['a'],[]).append((i,0)); NB.setdefault(e['b'],[]).append((i,1))
def end(i,e):
    Q=c.P[i]; L=cum(Q)[-1]; k=l.get(i,L); S=k[-1 if e else 0,3]; S=0 if S!=S else S; s=L if e else 0; t=tan(Q,s); return at(Q,[s])[0]+S*np.array([-t[1],t[0]]),(t if e else -t),S
done=set()
for i in sorted(I):
    for e,n in ((0,c.E[i]['a']),(1,c.E[i]['b'])):
        p,t,S=end(i,e); best=None
        for j,f in NB[n]:
            if j==i: continue
            q,u,R=end(j,f); g=-(u@t)
            if g>.8 and (best is None or g+(.3 if c.E[j]['name']==c.E[i]['name'] else 0)>best[0]): best=(g+(.3 if c.E[j]['name']==c.E[i]['name'] else 0),j,q,u,R)
        if not best or (best[1],i) in done: continue
        _,j,q,u,R=best; done.add((i,j)); st=(q-p)@np.array([-t[1],t[0]])
        if abs(st)>float(MN): print('node %d  %d (S %+.2f) -> %d (S %+.2f) %s  step %.2f m'%(n,i,S,j,R,c.E[i]['name'],st))
