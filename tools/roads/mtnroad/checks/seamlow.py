# seamlow.py <name=file.json> ... : the laid ground right beside every paved edge (6 in out): how far it lies below (or over) the pavement. FAULT 12-29: 0.7 to 1.1 m low along the climb at 890 to 924 m, cars were caught there in the race tests; only the finished build's check saw it
import sys,json,numpy as np,shapely
for q in sys.argv[1:]:
    n,_,f=q.rpartition('='); d=json.load(open(f)); wp=None; T={0:[],1:[]}
    for p in d['parts']:
        if p['m'] in('white','yellow'): continue
        T[int(p['m'] in('verge','floor','median'))].append(np.array(p['v'],float).reshape(-1,3)[np.array(p['t']).reshape(-1,3)])
    H,L=np.concatenate(T[0]),np.concatenate(T[1]); K=np.round(H[:,:,[0,2]].reshape(-1,2)*100).astype(int); _,I=np.unique(K,axis=0,return_inverse=True); I=I.reshape(-1,3); E=np.concatenate([I[:,[0,1]],I[:,[1,2]],I[:,[2,0]]]); V=np.concatenate([H[:,[0,1]],H[:,[1,2]],H[:,[2,0]]]); C=np.concatenate([H.mean(1)]*3); s=np.sort(E,1); _,j,c=np.unique(s,axis=0,return_index=True,return_counts=True); j=j[c==1]; V,C=V[j],C[j]      # the outline of everything paved
    U=V[:,1]-V[:,0]; le=np.hypot(U[:,0],U[:,2]); k=le>.02; V,C,U,le=V[k],C[k],U[k],le[k]; m=V.mean(1); N=np.stack([U[:,2],-U[:,0]],1)/le[:,None]; N*=np.sign(((m-C)[:,[0,2]]*N).sum(1))[:,None]; X=m[:,[0,2]]+N*.15
    tr=shapely.STRtree(shapely.polygons(L[:,:,[0,2]])); a,b=tr.query(shapely.points(X),predicate='intersects'); A,B,G=(L[b,z] for z in range(3)); D=(B[:,2]-G[:,2])*(A[:,0]-G[:,0])+(G[:,0]-B[:,0])*(A[:,2]-G[:,2]); D=np.where(np.abs(D)<1e-9,1e-9,D); u=((B[:,2]-G[:,2])*(X[a,0]-G[:,0])+(G[:,0]-B[:,0])*(X[a,1]-G[:,2]))/D; w=((G[:,2]-A[:,2])*(X[a,0]-G[:,0])+(A[:,0]-G[:,0])*(X[a,1]-G[:,2]))/D; y=u*A[:,1]+w*B[:,1]+(1-u-w)*G[:,1]
    top=np.full(len(X),-1e9); np.maximum.at(top,a,y); g=np.isfinite(top)&(top>-1e8); low=m[:,1]-top; bad=g&(low>.18); hi=g&(low<-.25); W=np.load('wp/%s.npy'%n) if n and __import__('os').path.exists('wp/%s.npy'%n) else None
    st=lambda P: [int(z) for z in np.unique(np.hypot(P[:,None,0]-W[None,:,0],P[:,None,1]-W[None,:,2]).argmin(1)*4//20*20)] if W is not None and len(P) else ''
    print('%s %s: %.0f m of %.0f m of paved edge with the ground more than 7 in below it, most %.0f in, at %s%s'%('FAIL' if le[bad].sum()>2 else 'ok  ',n or f,le[bad].sum(),le[g].sum(),max(low[g].max(),0)*39.4 if g.any() else 0,st(X[bad]),'; %.0f m over 10 in above it at %s'%(le[hi].sum(),st(X[hi])) if le[hi].sum()>2 else ''))
