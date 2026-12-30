# unpress.py <in> <out> <before,after> [...] : corners of land that the first landover.py pressed down come back to where they lay (pairs of files before and after that step; a corner is found by its place and its pressed height)
import sys,json,numpy as np,safejson; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); X=[];Y=[]
for q in sys.argv[3:]:
    a,b=[json.load(open(x)) for x in q.split(',')]
    for p,r in zip(a['parts'],b['parts']):
        if p['m'] not in('verge','floor','median'): continue
        A=np.array(p['v'],float).reshape(-1,3); B=np.array(r['v'],float).reshape(-1,3); assert p['m']==r['m'] and len(A)==len(B); m=A[:,1]-B[:,1]>.004; X.append(B[m]); Y.append(A[m,1])
X=np.concatenate(X); Y=np.concatenate(Y); K=cKDTree(X); n=0
for p in d['parts']:
    if p['m'] not in('verge','floor','median'): continue
    V=np.array(p['v'],float).reshape(-1,3); r,i=K.query(V,distance_upper_bound=.002); m=np.isfinite(r); V[m,1]=np.maximum(V[m,1],Y[i[m]]); n+=int(m.sum()); p['v']=[round(float(x),4) for x in V.ravel()]
safejson.save(d,sys.argv[2]); print(len(X),'pressed corners,',n,'brought back')
