import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']; import numpy as np,lapview as V,math,collections
g=V.tiles(); T=g['tris']; x,z,h=map(float,A[1:4]); D=collections.defaultdict(list); print('COL 92',g['COL'].get(92) if isinstance(g['COL'],dict) else None)
for m,s,t,u in T(math.floor(x/256),math.floor(z/256)):
    c=t.mean(1); ok=(abs(c[:,0]-x)<h)&(abs(c[:,2]-z)<h)
    for a in t[ok]: D[m,s].append((round(float(a[:,1].min()),2),round(float(a[:,1].max()),2),[tuple([float(v) for v in np.round(p[[0,2]],2)]) for p in a]))
for k,v in sorted(D.items()): print(k,len(v),'heights',min(q[0] for q in v),max(q[1] for q in v))
for q in sorted(D.get((1,12),[]),key=lambda q:min(p[0] for p in q[2]))[:30]: print('  ',q)
