# uc/islover.py DATA [LIST] : islands of the island plan that lie over each other (two beds at one height flicker), by whole pieces of one island id
import sys,struct,collections,numpy as np,shapely; sys.dont_write_bytecode=True
from shapely.geometry import Polygon
b=open(sys.argv[1]+'/CityPlan/charlotte_islandplan.bytes','rb').read(); v,nz,n,ns=struct.unpack_from('<iiii',b,4); p=20+20*nz; T=None
if len(sys.argv)>2: T={tuple(map(int,l.split(','))) for l in open('t/'+sys.argv[2]) if ',' in l}
I=collections.defaultdict(list); K={}
for _ in range(n):
    h=struct.unpack_from('<ihhBBBH',b,p); p+=13; q=[]
    for j in range(h[6]): g=b[p]; q.append(struct.unpack_from('<2f',b,p+1)); p+=10+(20 if g&2 else 12)
    if len(q)>2 and (T is None or (h[1],h[2]) in T): I[h[0]].append(shapely.make_valid(Polygon(q)).buffer(0)); K[h[0]]=h[3]
ids=list(I); G=[shapely.union_all(I[i]) for i in ids]; t=shapely.STRtree(G); a,c=t.query(G,predicate='intersects'); m=0
for i,j in zip(a,c):
    if i<j:
        A=G[i].intersection(G[j]).area
        if A>1: m+=1; o=G[i].intersection(G[j]).centroid; print('islands %d (kind %d) and %d (kind %d) lie over each other on %.0f m2 at (%.0f,%.0f)'%(ids[i],K[ids[i]],ids[j],K[ids[j]],A,o.x,o.y))
print(len(ids),'islands,',m,'pairs over each other')
