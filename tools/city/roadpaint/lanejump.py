# lanejump.py WAYS CITY LIM PIECE.. : at every joint of a street with itself: how far beside the end of a lane the nearest lane of the next piece begins (m). LIM at a plain joint (two pieces), 3 x LIM across a junction
import sys; WY,CT,LM,*I=sys.argv[1:]; LM=float(LM); I=set(map(int,I)); sys.path.insert(0,'.'); sys.argv=['x']
from street import *; import isl
c=City(CT); ND={}; LN={}
for i,e in enumerate(c.E): ND.setdefault(e['a'],[]).append((i,0)); ND.setdefault(e['b'],[]).append((i,1))
for t,k,_,P in isl.ways(WY):
    if t=='L': LN.setdefault((k[0],k[1]),[]).append((k,P if k[1]>0 else P))
for n,E in ND.items():
    if not any(i in I for i,_ in E): continue
    pl=len(E)==2
    for i,x in E:
        for j,y in E:
            if i==j or c.E[i]['name']!=c.E[j]['name'] and not pl: continue
            for (p,sg),L in LN.items():
                if p!=i or (sg>0)!=(x==1): continue      # lanes that arrive at n on piece i
                M=LN.get((j,1 if y==0 else -1))
                if not M: continue
                o=[]
                for k,P in L:
                    if min(np.hypot(*(P[-1]-c.N[n])),np.hypot(*(P[0]-c.N[n])))>12: continue
                    P=P if np.hypot(*(P[-1]-c.P[i][-1 if x else 0]))<np.hypot(*(P[0]-c.P[i][-1 if x else 0])) else P[::-1]; a=P[-1]; t=P[-1]-P[-3 if len(P)>2 else 0]; t=t/np.hypot(*t); b=[]
                    for _,Q in M:
                        if min(np.hypot(*(Q[-1]-c.N[n])),np.hypot(*(Q[0]-c.N[n])))>12: continue
                        Q=Q if np.hypot(*(Q[0]-c.P[j][-1 if y else 0]))<np.hypot(*(Q[-1]-c.P[j][-1 if y else 0])) else Q[::-1]; d=Q[0]-a; b.append(d[1]*t[0]-d[0]*t[1])
                    if not b: continue
                    o.append((k[2] if len(k)>2 else 0,round(float(min(b,key=abs)),2)))
                w=[q for q in o if abs(q[1])>(LM if pl else 3*LM)]
                if w: print('plain' if pl else 'junction','node',n,c.E[i]['name'],i,'->',j,'lanes',len(L),'->',len(M),'beside',o)
