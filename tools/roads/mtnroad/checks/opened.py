# opened.py <wide.json> <dump> [from to] : the open edges, by what the edge is and by what lies beside it; the longest runs with a place across the road
import sys; sys.argv=[sys.argv[0],sys.argv[1],sys.argv[2],'waypoints.npy']+sys.argv[3:]
src=open('mtncheck.py').read(); exec(src[:src.index("# 3 the stage through the piece")])
KP=np.array([x for x in K]) if len(K)==len(T) else None
tri=[at[e][0] for e,n in cnt.items() if n==1]; kind=[];
for i,a in E:
    A,B=T[i,a][[0,2]],T[i,(a+1)%3][[0,2]]; L=np.hypot(*(B-A))
    if L<.02: continue
    kind+= [K[i]]*max(1,int(L/.5))
kind=np.array(kind); sel=op|hole; keys=[k for k in OTH]; own=np.concatenate([[k[0]+'/'+k[1]]*int(soup.up(G[k]).sum()) for k in OTH]); yo_,jo=OO.at(P+O*.03)
import re,collections
C=collections.defaultdict(lambda:[0,0.])
for x in np.nonzero(sel)[0]:
    b='nothing' if yo[x]<-1e8 else ('laid' if own3[x] and yo[x]==y3[x]+.20 else re.sub(r'[\d\-_]+','#',own[jo[x]].split('/')[0])); q=C[(str(kind[x]),b)]; q[0]+=LN[x]; q[1]=max(q[1],gap[x] if yo[x]>-1e8 else 9.9)
for k,(a,b) in sorted(C.items(),key=lambda q:-q[1][0]): print('%-28s %6.1f m  most %.0f in'%(k,a,b*39.4))
# by distance from the race pavement and by gap
wpx=wp[:,[0,2]]; from scipy.spatial import cKDTree
D,I=cKDTree(wpx).query(P[sel]); g=np.where(hole[sel],9.9,gap[sel]); print('gap 2-4 in %.0f m, 4-12 in %.0f, 1-3 ft %.0f, over 3 ft %.0f'%tuple(LN[sel][(g>a)&(g<=b)].sum() for a,b in((.05,.1),(.1,.3),(.3,.9),(.9,99)))); print('within 10 m of the lap %.0f, 10-16 %.0f, 16-25 %.0f, over 25 %.0f'%tuple(LN[sel][(D>a)&(D<=b)].sum() for a,b in((0,10),(10,16),(16,25),(25,999))))
s=I*4; big=defaultdict(list)
for q in range(len(s)): big[s[q]//20*20].append((LN[sel][q],g[q],D[q],kind[sel][q]))
for k,v in sorted(big.items()): 
    if sum(x[0] for x in v)>3: print(k,'%.0f m, middle %.0f in, most %.0f, off the lap %.0f..%.0f m'%(sum(x[0] for x in v),np.median([x[1] for x in v])*39.4,max(x[1] for x in v)*39.4,min(x[2] for x in v),max(x[2] for x in v)),dict(collections.Counter(str(x[3]) for x in v)))
