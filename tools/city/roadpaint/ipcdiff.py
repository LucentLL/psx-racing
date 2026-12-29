# ipcdiff.py A B : island area of A that B no longer covers, per street, with the largest places
import json,sys,collections,numpy as np
from shapely.geometry import Polygon; from shapely.strtree import STRtree; from shapely.ops import unary_union
rd=lambda n:json.load(open('C:/Users/mcgee/PSXWork/medians145/cs/out/ipc%s.bytes.json'%n)); A,B=rd(sys.argv[1]),rd(sys.argv[2])
pg=lambda J:[Polygon(r['ring']).buffer(0) for r in J]; a,b=pg(A),pg(B); t=STRtree(b); o=[]; ta=0
for r,p in zip(A,a):
    if p.is_empty: continue
    ta+=p.area; z=[b[k] for k in t.query(p)]; q=p.difference(unary_union(z)) if z else p
    if q.area>.5*p.area and q.area>8:
        x,y,X,Y=q.bounds; o.append(((r.get('roads') or ['?'])[0],round(q.area),round(max(X-x,Y-y)),tuple(np.round(q.representative_point().coords[0]).astype(int).tolist()),r['kind'],r['source']))
print('area A',round(ta),'B',round(sum(p.area for p in b)),'; rings of A more than half gone',len(o),'length',sum(z[2] for z in o)); C=collections.Counter(); N=collections.Counter()
for z in o: C[z[0]]+=z[2]; N[z[0]]+=1
print([(k,N[k],v) for k,v in C.most_common(25)]); print(collections.Counter((z[4],z[5]) for z in o))
f=open(sys.argv[3],"w",encoding="utf-8",newline="\n"); f.write("street\tarea_m2\tlength_m\tx\tz\tkind\tsource\n"); [f.write("%s\t%d\t%d\t%d\t%d\t%s\t%s\n"%(z[0],z[1],z[2],z[3][0],z[3][1],z[4],z[5])) for z in sorted(o,key=lambda z:-z[2])]; f.close()
