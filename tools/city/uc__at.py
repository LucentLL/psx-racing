# uc/_at.py TILES t1,t2 s,y ... : everything flat over a point of the street (mesh, slot, height)
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow; N=["ground","roads","barriers","kerbs","water","banks","buildings","bcol","lampPosts","guardrails","structure","plants","noise","rail"]
TL={t:seat.tile(sys.argv[1]+'/'+t+'.bin') for t in sys.argv[2].split(',')}
for a in sys.argv[3:]:
    q=ow.xy(tuple(map(float,a.split(','))))[0]; print(a,q.round(2))
    for t,(M,sl) in TL.items():
        for i,m in enumerate(M):
            if m is None: continue
            T,S=m[0].astype(float),np.array(m[1]); P=T[:,:,[0,2]]; c=lambda a,b:(b[:,0]-a[:,0])*(q[1]-a[:,1])-(b[:,1]-a[:,1])*(q[0]-a[:,0]); u,v,w=c(P[:,0],P[:,1]),c(P[:,1],P[:,2]),c(P[:,2],P[:,0]); k=((u>=0)&(v>=0)&(w>=0))|((u<=0)&(v<=0)&(w<=0)); k&=abs(u+v+w)>1e-6
            for j in np.flatnonzero(k):
                U=1-(u[j]+w[j])/(u[j]+v[j]+w[j]); s=u[j]+v[j]+w[j]; y=(T[j,2,1]*u[j]+T[j,0,1]*v[j]+T[j,1,1]*w[j])/s; print('  ',t,N[i] if i<len(N) else i,'slot',sl[i][S[j]] if i==1 else S[j],'y %.3f'%y)
