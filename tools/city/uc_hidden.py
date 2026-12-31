# uc/hidden.py TILES tx,tz .. : flat triangles that lie under other flat triangles (5 cm to 1 m), per kind: what is drawn and never seen
import sys,os,collections,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
NM=seat.NM; D=sys.argv[1]; tot=collections.Counter(); hid=collections.Counter()
for t in sys.argv[2:]:
    M,sl=seat.tile(os.path.join(D,'t%s_%s.bin'%tuple(t.split(',')))); T=[];K=[]
    for mi in(0,1,3,5,10):
        if M[mi] is None: continue
        a,s=M[mi][:2]; T.append(a); K+=[('ground:'+('lawn' if sl[0][q]==0 else 'curb' if sl[0][q]==3 else 'walk' if sl[0][q]==96 else 'asphalt' if 12<=sl[0][q]<=95 else str(sl[0][q]))) if mi==0 else NM[mi] for q in s]
    T=np.concatenate(T); K=np.array(K); n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); ar=np.linalg.norm(n,axis=1)+1e-12; up=abs(n[:,1])>.7*ar; c=T.mean(1); lo=T[:,:,[0,2]].min(1); hi=T[:,:,[0,2]].max(1); G=collections.defaultdict(list); cell=2.
    for i in np.flatnonzero(up):
        if ((hi[i]-lo[i])>40).any(): pass
        for x in range(int(lo[i,0]//cell),int(hi[i,0]//cell)+1):
            for z in range(int(lo[i,1]//cell),int(hi[i,1]//cell)+1): G[x,z].append(i)
    G={k:np.array(v) for k,v in G.items()}; cov=np.zeros(len(T),int)
    for w in((1/3,1/3,1/3),(.8,.1,.1),(.1,.8,.1),(.1,.1,.8)):   # hidden = covered at the middle and near all three corners
        P=T[:,0]*w[0]+T[:,1]*w[1]+T[:,2]*w[2]
        for i in range(len(T)):
            g=G.get((int(P[i,0]//cell),int(P[i,2]//cell)))
            if g is None: continue
            A,B,C=T[g,0],T[g,1],T[g,2]; p=P[i]; d=(B[:,0]-A[:,0])*(C[:,2]-A[:,2])-(C[:,0]-A[:,0])*(B[:,2]-A[:,2]); d=np.where(abs(d)<1e-9,1e-9,d); u=((p[0]-A[:,0])*(C[:,2]-A[:,2])-(C[:,0]-A[:,0])*(p[2]-A[:,2]))/d; v=((B[:,0]-A[:,0])*(p[2]-A[:,2])-(p[0]-A[:,0])*(B[:,2]-A[:,2]))/d; k=(u>=-1e-3)&(v>=-1e-3)&(u+v<=1.001)&(g!=i); h=A[k,1]+u[k]*(B[k,1]-A[k,1])+v[k]*(C[k,1]-A[k,1])-p[1]
            if len(h) and ((h>.03)&(h<1.5)).any(): cov[i]+=1
    H=cov==4
    for k in set(K): tot[k]+=int((K==k).sum()); hid[k]+=int((H&(K==k)).sum())
    print(t,len(T),'triangles, never seen',int(H.sum()),' '.join('%s %d'%(k,int((H&(K==k)).sum())) for k in sorted(set(K),key=lambda k:-(H&(K==k)).sum())[:6]))
print('together',sum(tot.values()),'never seen',sum(hid.values()),' '.join('%s %d of %d'%(k,hid[k],tot[k]) for k in sorted(tot,key=lambda k:-hid[k])[:9]))
