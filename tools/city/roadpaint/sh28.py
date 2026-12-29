import sys,collections; W,PL=sys.argv[1:3]; sys.argv=['x']
from street import *; import isl
l=Lanes(PL); c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); G=collections.defaultdict(list)
for t,k,_,P in isl.ways(W):
    if t=='L': G[k[0]].append(cum(P)[-1])
C=collections.Counter()
for r in rules(l)[0]:
    if r[3]!=28: continue
    i=r[0]; L=cum(c.P[i])[-1]; rec=l.r[i]; ok=any(q<L-min(8,.5*(r[5]-r[4])) for q in G[i]); C[ok]+=1; pr=rec[1] if rec[1]!=255 else rec[0]
    print(ok,i,c.E[i]['name'][:12],'L%.0f'%L,'row',r[1:4],round(r[4]),round(r[5]),'from',rec[0],'to',rec[1],'flags',rec[2],'city prof',c.E[i]['prof'],'lanes',len(G[i]),[round(q) for q in G[i]][:6])
print(C)
