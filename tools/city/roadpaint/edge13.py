import sys,numpy as np; sys.path.insert(0,'.'); sys.path.insert(0,'C:/Users/mcgee/PSXWork/medians145/cs'); import isl
import tb
B='C:/Users/mcgee/PSXWork/medians145/bake/b1'; x0,z0=-2300.,4840.; C=.05; n=int(110/C)
HT=np.full((n,n),np.nan,'f4'); K=np.full((n,n),-1)
for tx in range(int(x0//256),int((x0+110)//256)+1):
    for tz in range(int(z0//256),int((z0+110)//256)+1):
        h,k=tb.grid(tb.tris(B,tx,tz),x0,z0,n,C); u=np.where(np.isnan(h),-1e9,h)>np.where(np.isnan(HT),-1e9,HT); HT[u]=h[u]; K[u]=k[u]
road=(K//1000)==1
for t in ('cg_t12b','cg_t13b'):
    for a,k,ln,P in isl.ways('C:/Users/mcgee/PSXWork/lanes145/sim/%s/ways.txt'%t):
        if a!='L' or k[0]!=13622: continue
        s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=np.arange(0,s[-1],2.); X=np.c_[np.interp(q,s,P[:,0]),np.interp(q,s,P[:,1])]; T=np.gradient(X,axis=0); T/=np.hypot(*T.T)[:,None]; r=[]
        for p,d in zip(X,T):
            i,j=((p-[x0,z0])/C).astype(int)
            if not(40<i<n-40 and 40<j<n-40): r.append('  .  '); continue
            o=[]
            for sd in (1,-1):
                m=np.arange(0,4,.05); w=p+np.outer(m,[d[1]*sd,-d[0]*sd]); ii=((w-[x0,z0])/C).astype(int).clip(0,n-1); g=~road[ii[:,1],ii[:,0]]; o.append(m[g.argmax()] if g.any() else 9.)
            r.append('%.2f'%min(o))
        print(t,k,ln,' '.join(r))
